"""List every Yi charged release (ground and air) in bot logs with the player's actions around it and the outcome."""
import re
import sys
from collections import Counter

ts = re.compile(r'\] (\[HubYi\]|\[Bot\]) (\d+\.\d+) (.*)')
rows = []
for log in sys.argv[1:]:
    ev = []
    style = '-'
    for ln in open(log, encoding='utf-8', errors='replace'):
        ms = re.search(r'\[Bot\] ===== style (\w+) for', ln)
        if ms:
            style = ms.group(1)
        m = ts.search(ln)
        if m:
            ev.append((float(m.group(2)), m.group(1), m.group(3).strip(), style))
    # times restart per style section; keep order and index-based windows
    for i, (t, who, s, sty) in enumerate(ev):
        kind = None
        if who == '[HubYi]' and s == 'ChargeUp -> Attack':
            kind = 'ground'
        elif who == '[HubYi]' and s.startswith('think: air charged attack with the held charge'):
            kind = 'air'
        if not kind:
            continue
        why = '-'
        for j in range(i - 1, max(0, i - 40), -1):
            tj, wj, sj, _ = ev[j]
            if t - tj > 1.5:
                break
            mm = re.search(r'lets the held charge go \(([^)]*)\) at [\d.]+s from (-?\d+)', sj)
            if mm:
                why = f'{mm.group(1)} @{mm.group(2)}'
                break
            if 'air strike aimed' in sj:
                why = sj[7:80]
                break
        before = [e for e in ev[max(0, i - 15):i] if e[1] == '[Bot]' and e[2].startswith('act ') and t - e[0] <= 0.5 and t >= e[0]]
        outcome, after = 'miss', []
        for e in ev[i + 1:i + 80]:
            if e[0] < t or e[0] - t > 1.0:
                break
            if e[1] == '[Bot]' and e[2].startswith('act '):
                after.append(e)
            if e[1] == '[HubYi]' and e[2].startswith('HIT player') and ('AttackCharged' in e[2] or 'AirCharge' in e[2]):
                outcome = ('HIT' if 'taken=True' in e[2] else 'hit-not-taken') + f' +{e[0]-t:.2f} ' + re.search(r'pstate=(\S+)', e[2]).group(1)
                break
            if e[1] == '[HubYi]' and e[2].startswith('PARRIED') and ('AttackCharged' in e[2] or 'AirCharge' in e[2]):
                outcome = 'PARRIED ' + e[2][8:40]
                break
            if e[1] == '[HubYi]' and (e[2].startswith('HURT by')):
                outcome = 'yi hurt ' + e[2][8:30]
                break

        def short(e):
            m = re.match(r'act (\S+) p=(\S+)( air)? dx=(-?\d+) dy=(-?\d+)', e[2])
            return f'{e[0]-t:+.2f} {m.group(1)}[{m.group(2)}{"/air" if m.group(3) else ""} {m.group(4)},{m.group(5)}]' if m else e[2][:40]
        rows.append((log.split('/')[-1] + ':' + sty, t, kind, why, outcome, [short(e) for e in before], [short(e) for e in after[:3]]))

for r in rows:
    print(f'{r[0]} {r[1]:7.2f} {r[2]:6} {r[4]:28} why={r[3]:30} before={r[5]} after={r[6]}')
c = Counter((r[0].split(':')[-1], r[2], r[4].split(' ')[0]) for r in rows)
for k, v in sorted(c.items()):
    print(k, v)
