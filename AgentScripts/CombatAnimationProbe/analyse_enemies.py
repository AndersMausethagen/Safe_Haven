import csv, math, statistics as st
from collections import defaultdict
rows = list(csv.DictReader(open('monsters.csv')))
print("frames", len(rows))
by = defaultdict(list)
for i, r in enumerate(rows): by[r['label'].split(':')[0]].append(i)
for mon, idx in by.items():
    print(f"\n#### {mon}")
    # state timeline summary
    seq = []; 
    for i in idx:
        s = rows[i]['state']
        if not seq or seq[-1][0] != s: seq.append([s, float(rows[i]['t']), rows[i]['ai'], rows[i]['label'].split(':')[1]])
    print("  states:", " > ".join(f"{s}({a[:4]})" for s, t, a, l in seq[:40]))
    # pops: speed ratio spike, step >= 6 cm, skip long frames, skip death
    pops = []
    for k in range(2, len(idx)-2):
        i = idx[k]; r = rows[i]
        if 'death' in r['label'] or float(r['dt']) > 0.06: continue
        def sp(j): return float(rows[j]['maxstep']) / max(1e-4, float(rows[j]['dt']))
        s, a, b = sp(i), sp(idx[k-1]), sp(idx[k+1])
        if float(r['maxstep']) >= 0.06 and s > 2.5 * max(a, b, 0.2):
            pops.append(f"t{float(r['t']):.2f} {float(r['maxstep'])*100:.0f}cm {r['bone']} [{rows[idx[k-1]]['state']}>{rows[idx[k-1]]['next']} | {r['state']}>{r['next']}@{float(r['nt']):.2f}] ai {r['ai']} as{r['aspeed']} spd{r['animspeed']}")
    print(f"  pops {len(pops)}"); [print("   ", p) for p in pops[:8]]
    # glide: humanoid feet both moving with root while foot is planted? measure foot world speed when root moves > 1 m/s
    if rows[idx[0]]['lfx']:
        glide = []
        for k in range(1, len(idx)):
            i, j = idx[k], idx[k-1]
            dt = max(1e-4, float(rows[i]['dt']))
            rs = float(rows[i]['rootspeed'])
            if rs < 1.0 or rows[i]['ai'] == 'Dead': continue
            fs = []
            for f in ('l', 'r'):
                a = (float(rows[i][f+'fx']), float(rows[i][f+'fz'])); b = (float(rows[j][f+'fx']), float(rows[j][f+'fz']))
                fs.append(math.dist(a, b) / dt)
            # the slower foot should be near 0 (planted) in a real gait: ratio of slower-foot speed to root speed
            glide.append((min(fs) / rs, rs, rows[i]['state']))
        if glide:
            ratios = [g[0] for g in glide]
            states = defaultdict(list)
            for g in glide: states[g[2]].append(g[0])
            print(f"  moving frames {len(glide)}: planted-foot speed / body speed median {st.median(ratios):.2f} (0 = feet hold, 1 = glides)")
            for s, v in sorted(states.items(), key=lambda kv: -len(kv[1]))[:5]:
                print(f"     {s:28s} n{len(v):4d} median {st.median(v):.2f}  body {st.median([g[1] for g in glide if g[2]==s]):.1f} m/s")
    hy = [float(rows[i]['hipy']) for i in idx if rows[i]['hipy'] and rows[i]['ai'] not in ('Dead',)]
    if hy: print(f"  hips local y: median {st.median(hy):.2f} min {min(hy):.2f} max {max(hy):.2f}")
    # speed of animator (holds)
    slow = [i for i in idx if float(rows[i]['animspeed']) < 0.5]
    if slow: print(f"  animator.speed < 0.5 for {len(slow)} frames ({sum(float(rows[i]['dt']) for i in slow):.1f} s), states {set(rows[i]['state'] for i in slow)}")
