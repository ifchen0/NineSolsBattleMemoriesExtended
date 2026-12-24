"""Summarise a bot test log: per style, bot actions, Yi's answers, hits both ways, stuck/exception lines."""
import re
import sys
from collections import Counter, defaultdict

log = sys.argv[1]
lines = open(log, encoding='utf-8', errors='replace').read().splitlines()

ts = re.compile(r'\] (?:\[HubYi\]|\[Bot\]) (\d+\.\d+) (.*)')
sections = []
cur = None
for ln in lines:
    m = re.search(r'\[Bot\] ===== style (\w+) for', ln)
    if m:
        cur = {'style': m.group(1), 'ev': []}
        sections.append(cur)
        continue
    if cur is None:
        continue
    if '[Bot] ===== style' in ln and 'done' in ln:
        cur['done'] = ln
        cur = None
        continue
    if 'Exception' in ln or ('[Error' in ln):
        cur['ev'].append((-1.0, 'EXC', ln.strip()[:200]))
        continue
    m = ts.search(ln)
    if not m:
        continue
    t = float(m.group(1)); rest = m.group(2)
    if '[Bot]' in ln:
        if rest.startswith('act '):
            cur['ev'].append((t, 'act', rest))
        elif 'STUCK' in rest:
            cur['ev'].append((t, 'stuck', rest))
    else:
        if rest.startswith('think: '):
            cur['ev'].append((t, 'think', rest[7:]))
        elif rest.startswith('HIT player'):
            cur['ev'].append((t, 'hit', rest))
        elif rest.startswith('HURT by'):
            cur['ev'].append((t, 'hurt', rest))
        elif ' -> ' in rest and len(rest) < 80:
            cur['ev'].append((t, 'mode', rest))

def think_kind(s):
    for k, pat in [('blitz', r'^blitz starts'), ('blitz finisher', r'^blitz finisher'), ('hold start', r'presses attack to hold'),
                   ('charge go', r'lets the held charge go'), ('air strike', r'air charged attack with|air strike aimed'),
                   ('parry', r'parry'), ('roll', r'roll (through|away|out)|dodge'), ('jump', r'jump|JumpOver|Jump'),
                   ('palm', r'palm'), ('rhythm', r'rhythm'), ('pursue', r'pursu|chase|punish'), ('space', r'^space|step in'),
                   ('ease', r'at ease'), ('heal', r'heal|drink')]:
        if re.search(pat, s):
            return k
    return 'other:' + s.split(' ')[0]

for sec in sections:
    ev = sec['ev']
    acts = [e for e in ev if e[1] == 'act']
    print(f"\n===== {sec['style']}: {len(acts)} actions, {sec.get('done', '(no done line)')[-40:]}")
    ac = Counter(re.match(r'act (\S+)', a[2]).group(1) for a in acts)
    print('actions:', ', '.join(f'{k} {v}' for k, v in ac.most_common()))
    hits = [e for e in ev if e[1] == 'hit']
    taken = [h for h in hits if 'taken=True' in h[2]]
    hurts = [e for e in ev if e[1] == 'hurt']
    print(f'Yi hits on player: {len(taken)} taken, {len(hits) - len(taken)} not taken; Yi hurt by player: {len(hurts)}')
    by = Counter(re.search(r' in (\S+)', h[2]).group(1).split(':')[0] if re.search(r' in (\S+)', h[2]) else '?' for h in taken)
    print('  Yi hits by Yi mode:', dict(by.most_common()))
    hurt_in = Counter(re.search(r' in (\S+)', h[2]).group(1).split(':')[0] if re.search(r' in (\S+)', h[2]) else '?' for h in hurts)
    print('  Yi hurt while in:', dict(hurt_in.most_common()))
    # The bot action before each hurt of Yi / hit on the player
    def last_act(t):
        prev = [a for a in acts if a[0] <= t]
        return re.match(r'act (\S+)', prev[-1][2]).group(1) if prev else '-'
    print('  player action before Yi got hurt:', dict(Counter(last_act(h[0]) for h in hurts).most_common(10)))
    print('  player action when Yi hit it:', dict(Counter(last_act(h[0]) for h in taken).most_common(10)))
    tk = Counter(think_kind(e[2]) for e in ev if e[1] == 'think')
    print('Yi thinks:', ', '.join(f'{k} {v}' for k, v in tk.most_common(18)))
    # Yi's first answer within 0.6 s of each bot action kind
    resp = defaultdict(Counter)
    for i, a in enumerate(acts):
        name = re.match(r'act (\S+)', a[2]).group(1)
        nxt = acts[i + 1][0] if i + 1 < len(acts) else a[0] + 0.6
        win = [e for e in ev if a[0] < e[0] <= min(a[0] + 0.6, nxt + 0.3) and e[1] in ('think', 'mode')]
        first = next((e for e in win if e[1] == 'think'), None) or next((e for e in win if e[1] == 'mode' and '-> Idle' not in e[2]), None)
        r = think_kind(first[2]) if first and first[1] == 'think' else (first[2].split('-> ')[-1] if first else 'none')
        resp[name][r] += 1
    print("Yi's first answer per player action (0.6 s):")
    for name, c in sorted(resp.items(), key=lambda kv: -sum(kv[1].values())):
        print(f'  {name:9s} ' + ', '.join(f'{k} {v}' for k, v in c.most_common(6)))
    for e in ev:
        if e[1] in ('stuck', 'EXC'):
            print('  !!', e[0], e[2][:180])
    modes = Counter(e[2].split('-> ')[-1].split(':')[0] for e in ev if e[1] == 'mode')
    print('Yi mode entries:', dict(modes.most_common()))

# Extra tallies over the whole log: the new release gate, the hold through dodges, trades, chains
import collections
txt = '\n'.join(lines)
for label, pat in [('charge waits', r'think: charge waits: (the \w+ hits first|the roll is still|the player passes|player at|for the)'),
                   ('held on into', r'charge held on into the (\w+)'),
                   ('parry keeping', r'think: parry the (\w+) keeping the charge'),
                   ('tank palm', r'palm through the (\w+) on 無懼玉'),
                   ('trade palm (fallback)', r'-> Palm \(trade'),
                   ('hold start (keeps away)', r'player keeps away at'),
                   ('close: drops the charge', r'charge dropped \((close[^)]*|punish the \w+ up close)'),
                   ('rolls back out to range', r'rolls back out to range'),
                   ('close blitz', r'close blitz starts'),
                   ('blitz finisher', r'blitz finisher (palm, then the charged attack|charged attack|palm|swings)'),
                   ('chain ends', r'chain ends at (\w+[+-]?)'),
                   ('chains run', r'\[Bot\] [\d.]+ chain (.+)')]:
    c = collections.Counter(re.findall(pat, txt))
    print(f'{label}: {sum(c.values())}', dict(c.most_common(12)))
