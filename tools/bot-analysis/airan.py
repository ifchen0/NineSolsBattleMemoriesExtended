"""What Yi does while the bot player is up in the air: Yi's starts (swings, jumps, charges) by the player's height."""
import re, sys
from collections import Counter
ts = re.compile(r'\] (\[HubYi\]|\[Bot\]) (\d+\.\d+) (.*)')
ev = []
style = '-'
for ln in open(sys.argv[1], encoding='utf-8', errors='replace'):
    ms = re.search(r'\[Bot\] ===== style (\w+) for', ln)
    if ms: style = ms.group(1)
    m = ts.search(ln)
    if m: ev.append((float(m.group(2)), m.group(1), m.group(3).strip(), style))
# player height: from bot act lines (dy) — the latest one, if within 0.35 s
last = None
starts = Counter(); outcome = Counter(); thinks = Counter()
pending = []
for i, (t, who, s, sty) in enumerate(ev):
    if who == '[Bot]':
        m = re.match(r'act \S+ p=\S+( air)? dx=(-?\d+) dy=(-?\d+)', s)
        if m: last = (t, bool(m.group(1)), int(m.group(3)), int(m.group(2)))
        continue
    if not last or t - last[0] > 0.35 or t < last[0]:
        continue
    air = last[1] and last[2] > 30
    if not air: continue
    m = re.match(r'(\w+)(?::\S+)? -> (\w+)', s)
    if m and m.group(2) in ('Attack', 'Air', 'ChargeUp', 'Approach', 'Move', 'Parry', 'Foo', 'Space'):
        starts[m.group(2)] += 1
        if m.group(2) == 'Attack':
            # did that swing hit within 0.6 s
            hit = any(e[1] == '[HubYi]' and e[2].startswith('HIT player') and e[0] - t < 0.6 and e[0] >= t for e in ev[i+1:i+40])
            outcome['swing hit' if hit else 'swing miss'] += 1
    if s.startswith('think: '):
        thinks[re.sub(r'[-\d.]+', '#', s[7:])[:60]] += 1
print('Yi mode starts while player in air (dy>30):', dict(starts.most_common()))
print('ground swings then:', dict(outcome))
for k, v in thinks.most_common(25): print(f'  {v:3} {k}')
