"""Analyse the combat animation probe: pops, hip dips, foot slide, latency, contact timing.
Usage: python analyse.py frames.csv"""
import csv, math, sys
from collections import defaultdict

path = sys.argv[1]
rows = list(csv.DictReader(open(path, encoding="utf-8")))
BONES = ["Hips", "Chest", "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot", "LeftLowerArm", "RightLowerArm"]


def f(r, k):
    v = r.get(k, "")
    return float(v) if v not in ("", None) else 0.0


def p(r, b):
    return (f(r, b + "_x"), f(r, b + "_y"), f(r, b + "_z"))


def dist(a, b):
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))


def world(r, local):
    yaw = math.radians(f(r, "yaw"))
    x, y, z = local
    wx = x * math.cos(yaw) + z * math.sin(yaw)
    wz = -x * math.sin(yaw) + z * math.cos(yaw)
    return (f(r, "rx") + wx, f(r, "ry") + y, f(r, "rz") + wz)


def layers(r):
    out = []
    for i in range(4):
        s = r[f"L{i}s"]
        n = r[f"L{i}n"]
        w = r[f"L{i}w"]
        out.append(f"L{i}:{s}{'>' + n if n else ''}@{float(r[f'L{i}t'] or 0):.2f}" + (f" w{w}" if i and w not in ('1', '') else ""))
    return " ".join(out)


n = len(rows)
print(f"frames {n}, time {f(rows[0], 't'):.1f}-{f(rows[-1], 't'):.1f}, mean dt {sum(f(r, 'dt') for r in rows) / n * 1000:.1f} ms")

# Per-bone speeds in root space (m/s).
speed = {b: [0.0] * n for b in BONES}
step = {b: [0.0] * n for b in BONES}
for i in range(1, n):
    dt = max(1e-4, f(rows[i], "t") - f(rows[i - 1], "t"))
    for b in BONES:
        d = dist(p(rows[i], b), p(rows[i - 1], b))
        step[b][i] = d
        speed[b][i] = d / dt

# 1. Pops: a frame whose step is far bigger than both neighbours' (a jump in the pose, not a fast but smooth strike).
print("\n== POPS (one frame steps >= 2.5x both neighbours and >= 4 cm; bones counted per event)")
events = defaultdict(list)
for i in range(2, n - 2):
    if f(rows[i], "dt") > 0.1 or f(rows[i + 1], "dt") > 0.1:
        continue  # a hitch in the Editor, not the animation
    hit = []
    for b in BONES:
        s = step[b][i]
        nb = max(step[b][i - 1], step[b][i + 1], 0.004)
        if s >= 0.04 and s >= 2.5 * nb:
            hit.append(f"{b}:{s * 100:.0f}cm")
    if hit:
        events[rows[i]["label"]].append((i, hit))
for label, evs in events.items():
    for i, hit in evs[:6]:
        r = rows[i]
        print(f"  {label:28s} f{r['frame']} t{f(r, 't'):.2f} {' '.join(hit)} | {layers(rows[i - 1])} || {layers(r)} | atk{r['atk']} wind{r['wind']} tth{r['tth']} as{r['aspeed']} {r['kind']}")
    if len(evs) > 6:
        print(f"  {label:28s} ... {len(evs) - 6} more")

# 2. Hip dips: hips drop > 7 cm below the label's standing height while not dodging/knocked down.
print("\n== HIP DIPS (hips y below its idle by > 7 cm for a moment, then back) per label")
idle_hips = [p(r, "Hips")[1] for r in rows if r["label"].endswith(":equip") and r["atk"] == "0"]
base = sorted(idle_hips)[len(idle_hips) // 2] if idle_hips else 1.0
by_label = defaultdict(list)
for i, r in enumerate(rows):
    by_label[r["label"]].append(i)
for label, idx in by_label.items():
    if "dodge" in label or "knockdown" in label:
        continue
    low = min(idx, key=lambda i: p(rows[i], "Hips")[1])
    drop = base - p(rows[low], "Hips")[1]
    if drop > 0.07:
        r = rows[low]
        print(f"  {label:28s} drop {drop * 100:.0f} cm at t{f(r, 't'):.2f} | {layers(r)} | kind {r['kind']}")

# 3. Foot slide: a foot near the ground (world y within 4 cm of its lowest in that label) moving > 0.6 m/s while the body barely moves.
print("\n== FOOT SLIDE (planted foot moving while the body stands; sum of slide per label, cm)")
for label, idx in by_label.items():
    total = 0.0
    worst = (0.0, None)
    for foot in ("LeftFoot", "RightFoot"):
        ys = [world(rows[i], p(rows[i], foot))[1] for i in idx]
        floor = min(ys) if ys else 0
        for k in range(1, len(idx)):
            i, j = idx[k], idx[k - 1]
            a = world(rows[i], p(rows[i], foot)); b = world(rows[j], p(rows[j], foot))
            dt = max(1e-4, f(rows[i], "t") - f(rows[j], "t"))
            body = math.dist((f(rows[i], "rx"), f(rows[i], "rz")), (f(rows[j], "rx"), f(rows[j], "rz"))) / dt
            if a[1] - floor < 0.04 and b[1] - floor < 0.04 and body < 0.3:
                d = math.dist((a[0], a[2]), (b[0], b[2]))
                if d / dt > 0.6:
                    total += d
                    if d > worst[0]:
                        worst = (d, i)
    if total > 0.05:
        r = rows[worst[1]]
        print(f"  {label:28s} slide {total * 100:.0f} cm (worst step {worst[0] * 100:.1f} cm at t{f(r, 't'):.2f} {layers(r)})")

# 4. Latency: from the label's start (the press) to the right hand moving clearly (> 1.2 m/s in root space).
print("\n== PRESS TO MOTION (ms from press to right/left hand > 1.2 m/s) and CONTACT (hand speed at the blow vs the swing's peak)")
for label, idx in by_label.items():
    kind = label.split(":")[1]
    if kind not in ("single", "heavy", "charged", "chain", "guardcounter"):
        continue
    t0 = f(rows[idx[0]], "t")
    lat = None
    for i in idx:
        if max(speed["RightHand"][i], speed["LeftHand"][i]) > 1.2:
            lat = (f(rows[i], "t") - t0) * 1000
            break
    # contact moments: tth crossing from >0 to <=0 or windup 1->0 while attacking
    contacts = []
    for k in range(1, len(idx)):
        i, j = idx[k], idx[k - 1]
        if rows[j]["wind"] == "1" and rows[i]["wind"] == "0" and rows[i]["atk"] == "1":
            contacts.append(i)
    notes = []
    for c in contacts[:5]:
        # the peak of the faster hand over the 0.5 s around the contact
        win = [i for i in idx if abs(f(rows[i], "t") - f(rows[c], "t")) <= 0.25]
        hand = "RightHand" if max(speed["RightHand"][i] for i in win) >= max(speed["LeftHand"][i] for i in win) else "LeftHand"
        peak_i = max(win, key=lambda i: speed[hand][i])
        dt_ms = (f(rows[c], "t") - f(rows[peak_i], "t")) * 1000
        notes.append(f"{rows[c]['kind'] or '?'}: blow {dt_ms:+.0f} ms from peak ({speed[hand][c]:.1f}/{speed[hand][peak_i]:.1f} m/s)")
    print(f"  {label:28s} latency {lat if lat is None else round(lat)} ms | " + "; ".join(notes))

# 5. Swing not shown: attacking frames with every swing layer Empty and Base in a non-combat state.
print("\n== ATTACKING WITH NO SWING STATE SHOWING (frames)")
miss = defaultdict(int)
for r in rows:
    if r["atk"] == "1" and all(r[f"L{i}s"] == "Empty" and not r[f"L{i}n"] for i in (1, 2, 3)):
        miss[r["label"]] += 1
for k, v in miss.items():
    print(f"  {k:28s} {v} frames")

# 6. Long holds: right hand nearly still (< 0.05 m/s) for > 0.35 s while attacking and not charging (a frozen pose mid swing).
print("\n== FROZEN MID-SWING (both hands < 0.08 m/s for > 0.3 s while attacking)")
for label, idx in by_label.items():
    run = []
    for i in idx:
        still = rows[i]["atk"] == "1" and max(speed["RightHand"][i], speed["LeftHand"][i]) < 0.08
        if still:
            run.append(i)
        else:
            if len(run) > 1 and f(rows[run[-1]], "t") - f(rows[run[0]], "t") > 0.3:
                r = rows[run[0]]
                print(f"  {label:28s} {f(rows[run[-1]], 't') - f(r, 't'):.2f} s from t{f(r, 't'):.2f} | {layers(r)} | {r['kind']} tth{r['tth']} as{r['aspeed']}")
            run = []
