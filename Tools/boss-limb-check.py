# 보스 궤적 검사 (2026-12-11, motion-make).
# 쓰는 법: python -I Tools/boss-limb-check.py Game/Logs/BossAct1CaptureOnMap/strips/limbs-doc4o.csv
# limbs-*.csv는 찍기 도구에 BOSS_LIMB_LOG=1을 주면 나온다(docs/tools/동작-도구.md 2절).
# 한 줄이 찾은 것 하나다: 종류, 구간, 정점(사진 번호는 BOSS_STRIP_EVERY=2일 때), 내용, 그때의 공격·단계·동작.
# 기준: 튐은 한 틱(0.02초)에 15도 또는 0.6m(칼끝 1.2m) 넘고 앞뒤의 2.5~3배, 파고듦은 마디 굵기(겉모양 70%째) 합보다 0.6m 넘게 가까움,
# 발은 땅 0.6m 안에서 8도 넘게 기욺, 몸 돌기는 0.5초 안에 골반 60도 넘게. 무릎 방향은 먼지에 가려 사진으로 확인하기 어렵다(수치로만).
# 패턴 궤적 검사: strips/limbs-<이름>.csv (보스 기준 오른쪽 x, 위 y, 앞 z, m; 0.02초마다)를 읽어
# 튐, 무릎·팔꿈치 거꾸로 꺾임, 무릎과 발끝 방향 어긋남, 비틀림, 몸·칼 파고듦, 발 기울기·파묻힘·끌림, 다리 엇갈림, 떨림을 찾는다.
import sys, csv, math, collections, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')
import numpy as np

path = sys.argv[1]
rows = list(csv.reader(open(path, encoding='utf-8-sig')))
head = rows[0]
radius_row = rows[1]
data = rows[2:]
col = {h: i for i, h in enumerate(head)}
R70, R95 = {}, {}
for item in radius_row[1:]:
    k, v = item.split('=')
    a, b, _ = v.split('/')
    R70[k] = float(a); R95[k] = float(b)

T = len(data)
t = np.array([float(r[0]) for r in data])
step = [r[1] for r in data]; attack = [r[2] for r in data]; beat = [r[3] for r in data]; shown = [r[4] for r in data]

def P(b):
    return np.array([[float(r[col[b + '.x']]), float(r[col[b + '.y']]), float(r[col[b + '.z']])] for r in data])
def Q(b):  # x,y,z,w
    return np.array([[float(r[col[b + '.' + c]]) for c in ('qx', 'qy', 'qz', 'qw')] for r in data])
def F(name):
    return np.array([float(r[col[name]]) if r[col[name]] != '' else np.nan for r in data])

bones = [h[:-2] for h in head if h.endswith('.x') and h[:-2] + '.qx' in col]
pos = {b: P(b) for b in bones}
rot = {b: Q(b) for b in bones}
hilt = P('hilt'); tip = P('tip')
cannon = P('cannon'); cannonF = np.array([[float(r[col['cannonF.' + c]]) for c in 'xyz'] for r in data])

def qmul(a, b):
    ax, ay, az, aw = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    bx, by, bz, bw = b[..., 0], b[..., 1], b[..., 2], b[..., 3]
    return np.stack([aw * bx + ax * bw + ay * bz - az * by,
                     aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw,
                     aw * bw - ax * bx - ay * by - az * bz], -1)
def qinv(a):
    return a * np.array([-1, -1, -1, 1])
def qrot(q, v):
    qv = np.concatenate([v, np.zeros(v.shape[:-1] + (1,))], -1)
    return qmul(qmul(q, qv), qinv(q))[..., :3]
def qangle(a, b):
    d = np.abs(np.sum(a * b, -1)).clip(0, 1)
    return np.degrees(2 * np.arccos(d))

def unit(v):
    n = np.linalg.norm(v, axis=-1, keepdims=True)
    return v / np.maximum(n, 1e-9)
def ang(u, v):
    return np.degrees(np.arccos(np.clip(np.sum(unit(u) * unit(v), -1), -1, 1)))

def label(i):
    s = shown[i]
    return f"{attack[i]} {beat[i]}째 {step[i]} [{s}]"

events = []  # (kind, start, end, peak, peak_i, text)
def group(mask, values, kind, fmt, gap=3, minlen=1, take_max=True):
    idx = np.where(mask)[0]
    if len(idx) == 0: return
    runs = []; s = idx[0]; p = idx[0]
    for i in idx[1:]:
        if i - p > gap:
            runs.append((s, p)); s = i
        p = i
    runs.append((s, p))
    for a, b in runs:
        if b - a + 1 < minlen: continue
        seg = values[a:b + 1]
        k = a + (int(np.nanargmax(seg)) if take_max else int(np.nanargmin(seg)))
        events.append((kind, a, b, values[k], k, fmt(values[k], k)))

# 0. 마디 굵기
print('# 굵기(70%/95%, m):', ', '.join(f"{k} {R70[k]:.1f}/{R95[k]:.1f}" for k in R70))
print(f'# {T} 틱 ({t[-1]:.2f}초)')

# 1. 뼈 방향 튐: 보스 기준 방향이 한 틱(0.02초)에 바뀐 각. 부모 기준(관절이 실제로 꺾인 각)도 본다.
parent = {'Spine': 'Hips', 'Chest': 'Spine', 'UpperChest': 'Chest', 'Neck': 'UpperChest', 'Head': 'Neck',
          'LeftShoulder': 'UpperChest', 'LeftUpperArm': 'LeftShoulder', 'LeftLowerArm': 'LeftUpperArm', 'LeftHand': 'LeftLowerArm',
          'RightShoulder': 'UpperChest', 'RightUpperArm': 'RightShoulder', 'RightLowerArm': 'RightUpperArm', 'RightHand': 'RightLowerArm',
          'LeftUpperLeg': 'Hips', 'LeftLowerLeg': 'LeftUpperLeg', 'LeftFoot': 'LeftLowerLeg', 'LeftToes': 'LeftFoot',
          'RightUpperLeg': 'Hips', 'RightLowerLeg': 'RightUpperLeg', 'RightFoot': 'RightLowerLeg', 'RightToes': 'RightFoot'}
local = {}
for b in bones:
    if b in parent and parent[b] in rot:
        local[b] = qmul(qinv(rot[parent[b]]), rot[b])
for b, q in local.items():
    if b == 'Hips': continue
    d = np.zeros(T); d[1:] = qangle(q[1:], q[:-1])
    # 앞뒤 틱보다 훨씬 크게 바뀐 곳(홱 튐): 한 틱에 15도 넘고, 앞뒤 3틱 가운데값의 2.5배 넘게.
    med = np.array([np.median(np.r_[d[max(0, i - 3):i], d[i + 1:i + 4]]) if T > 1 else 0 for i in range(T)])
    mask = (d > 15) & (d > 2.5 * med + 4)
    group(mask, d, '튐(관절)', lambda v, k, b=b: f"{b} 한 틱 {v:.0f}° (앞뒤 {med[k]:.0f}°)", gap=2)

# 1b. 위치 튐: 손·팔꿈치·무릎·발·칼끝의 속도가 앞뒤 틱보다 갑자기 커진 곳
pts = {'RightHand': pos['RightHand'], 'RightLowerArm': pos['RightLowerArm'], 'LeftHand': pos['LeftHand'], 'LeftLowerArm': pos['LeftLowerArm'],
       'LeftLowerLeg': pos['LeftLowerLeg'], 'RightLowerLeg': pos['RightLowerLeg'], 'LeftFoot': pos['LeftFoot'], 'RightFoot': pos['RightFoot'],
       'Hips': pos['Hips'], '칼끝': tip, '포': cannon}
for name, p in pts.items():
    v = np.zeros(T); v[1:] = np.linalg.norm(p[1:] - p[:-1], axis=1)
    med = np.array([np.median(np.r_[v[max(0, i - 4):i], v[i + 1:i + 5]]) for i in range(T)])
    lim = 1.2 if name in ('칼끝',) else 0.6
    mask = (v > lim) & (v > 3 * med + 0.2)
    group(mask, v, '튐(자리)', lambda val, k, name=name: f"{name} 한 틱 {val:.2f}m (앞뒤 {med[k]:.2f}m, {val / 0.02:.0f}m/s)", gap=2)

# 1c. 떨림: 짧은 구간에서 방향이 앞뒤로 되돌기를 되풀이(0.3초 안에 3번 넘게 되돌고 폭이 0.3m 넘음)
for name, p in pts.items():
    v = p[1:] - p[:-1]
    rev = np.zeros(T)
    for i in range(1, len(v)):
        a, b = v[i - 1], v[i]
        if np.linalg.norm(a) > 0.08 and np.linalg.norm(b) > 0.08 and np.dot(a, b) < -0.3 * np.linalg.norm(a) * np.linalg.norm(b):
            rev[i] = 1
    cnt = np.convolve(rev, np.ones(15), 'same')
    mask = cnt >= 3
    group(mask, cnt, '떨림', lambda val, k, name=name: f"{name} 0.3초 안에 {val:.0f}번 되돎", gap=5)

# 2. 팔꿈치·무릎: 굽은 각, 거꾸로 꺾임(굽는 축이 평소와 반대), 무릎이 발끝과 다른 쪽을 봄
def hinge(upper, lower, end, kind):
    a, b, c = pos[upper], pos[lower], pos[end]
    bend = ang(b - a, c - b)  # 0 = 쭉 폄
    axis = np.cross(unit(b - a), unit(c - b))
    axis_local = qrot(qinv(rot[upper]), axis)
    big = bend > 15
    if big.sum() > 5:
        dom = unit(np.median(unit(axis_local[big]), 0))
        dots = np.sum(unit(axis_local) * dom, -1)
        mask = big & (dots < -0.2)
        group(mask, bend, '거꾸로 꺾임', lambda v, k: f"{kind} {v:.0f}° 굽음, 굽는 축이 평소와 반대(내적 {dots[k]:.2f})", gap=3)
    return bend
elbowR = hinge('RightUpperArm', 'RightLowerArm', 'RightHand', '오른 팔꿈치')
elbowL = hinge('LeftUpperArm', 'LeftLowerArm', 'LeftHand', '왼 팔꿈치')
kneeL = hinge('LeftUpperLeg', 'LeftLowerLeg', 'LeftFoot', '왼 무릎')
kneeR = hinge('RightUpperLeg', 'RightLowerLeg', 'RightFoot', '오른 무릎')

for side in ('Left', 'Right'):
    hip, knee, ank, toe = pos[side + 'UpperLeg'], pos[side + 'LowerLeg'], pos[side + 'Foot'], pos[side + 'Toes']
    # 무릎이 엉덩이-발목 선에서 벗어난 방향(수평)과 발끝 방향(수평)의 각
    line = ank - hip
    tt = np.sum((knee - hip) * line, 1) / np.maximum(np.sum(line * line, 1), 1e-9)
    off = knee - (hip + line * tt[:, None])
    off[:, 1] = 0
    fwd = toe - ank; fwd[:, 1] = 0
    a = ang(off, fwd)
    offn = np.linalg.norm(off, axis=1)
    mask = (offn > 1.0) & (a > 50)
    nm = '왼' if side == 'Left' else '오른'
    group(mask, a, '무릎 방향', lambda v, k, nm=nm: f"{nm} 무릎이 발끝과 {v:.0f}° 다른 쪽(벗어남 {offn[k]:.1f}m)", gap=3)
    bend = kneeL if side == 'Left' else kneeR
    flat = F('footL.flat' if side == 'Left' else 'footR.flat')
    mask = (bend < 4) & (flat > 0.5) & (pos['Hips'][:, 1] < np.percentile(pos['Hips'][:, 1], 60))
    group(mask, -bend, '무릎 쭉 폄', lambda v, k, nm=nm: f"{nm} 무릎 {-v:.0f}°로 쭉 편 채 디딤", gap=3, minlen=5)

# 3. 비틀림: 아래팔이 위팔에 대해, 손이 아래팔에 대해 뼈 축으로 돈 각(쉬는 자세 대비)
def twist_about(qloc, axis_local):
    # swing-twist: qloc의 축 성분
    v = qloc[:, :3]; w = qloc[:, 3]
    proj = np.sum(v * axis_local, 1)[:, None] * axis_local
    tw = np.concatenate([proj, w[:, None]], 1)
    tw = tw / np.maximum(np.linalg.norm(tw, axis=1, keepdims=True), 1e-9)
    sgn = np.sign(np.sum(tw[:, :3] * axis_local, 1))
    return np.degrees(2 * np.arctan2(np.linalg.norm(tw[:, :3], axis=1), np.abs(tw[:, 3]))) * sgn * np.sign(tw[:, 3] + 1e-9)
for child, par, nm in (('RightLowerArm', 'RightUpperArm', '오른 아래팔'), ('RightHand', 'RightLowerArm', '오른 손목'),
                       ('LeftLowerArm', 'LeftUpperArm', '왼 아래팔'), ('LeftHand', 'LeftLowerArm', '왼 손목'),
                       ('LeftLowerLeg', 'LeftUpperLeg', '왼 정강이'), ('RightLowerLeg', 'RightUpperLeg', '오른 정강이'),
                       ('LeftFoot', 'LeftLowerLeg', '왼 발목'), ('RightFoot', 'RightLowerLeg', '오른 발목')):
    ql = qmul(qinv(rot[par]), rot[child])
    # 뼈 축: 부모 기준 자식 뼈가 놓인 방향(처음 틱)
    ax = qrot(qinv(rot[par][0:1]), (pos[child][0:1] - pos[par][0:1]))[0]
    ax = ax / np.linalg.norm(ax)
    q0 = ql[0:1].repeat(T, 0)
    rel = qmul(qinv(q0), ql)
    tw = twist_about(rel, ax)
    dt = np.zeros(T); dt[1:] = np.abs(((tw[1:] - tw[:-1]) + 180) % 360 - 180)
    mask = np.abs(tw) > 100
    group(mask, np.abs(tw), '비틀림 큼', lambda v, k, nm=nm: f"{nm} 처음보다 {v:.0f}° 비틀림", gap=3)
    mask = dt > 20
    group(mask, dt, '비틀림 튐', lambda v, k, nm=nm: f"{nm} 한 틱에 {v:.0f}° 비틀림", gap=2)

# 4. 파고듦: 마디(캡슐) 사이 거리 < 굵기 합. 이웃한 마디는 뺀다.
def seg_dist(p1, q1, p2, q2):
    d1 = q1 - p1; d2 = q2 - p2; r = p1 - p2
    a = np.sum(d1 * d1, 1); e = np.sum(d2 * d2, 1); f = np.sum(d2 * r, 1)
    c = np.sum(d1 * r, 1); b = np.sum(d1 * d2, 1)
    denom = a * e - b * b
    s = np.where(denom > 1e-9, np.clip((b * f - c * e) / np.maximum(denom, 1e-9), 0, 1), 0)
    tt = (b * s + f) / np.maximum(e, 1e-9)
    s = np.where(tt < 0, np.clip(-c / np.maximum(a, 1e-9), 0, 1), np.where(tt > 1, np.clip((b - c) / np.maximum(a, 1e-9), 0, 1), s))
    tt = np.clip(tt, 0, 1)
    c1 = p1 + d1 * s[:, None]; c2 = p2 + d2 * tt[:, None]
    return np.linalg.norm(c1 - c2, axis=1), c1, c2
def lerp(a, b, f): return a + (b - a) * f
segs = {
    '몸통아래': (pos['Hips'], pos['Chest'], R70['Hips']),
    '몸통위': (pos['Chest'], pos['Neck'], max(R70['Chest'], R70['UpperChest'])),
    '머리': (pos['Head'], pos['Head'] + np.array([0, 3.0, 0]), R70['Head']),
    '오른위팔': (lerp(pos['RightUpperArm'], pos['RightLowerArm'], 0.35), pos['RightLowerArm'], R70['RightUpperArm']),
    '오른아래팔': (pos['RightLowerArm'], pos['RightHand'], R70['RightLowerArm']),
    '오른손': (pos['RightHand'], pos['RightHand'], R70['RightHand']),
    '왼위팔': (lerp(pos['LeftUpperArm'], pos['LeftLowerArm'], 0.35), pos['LeftLowerArm'], R70['LeftUpperArm']),
    '왼아래팔': (pos['LeftLowerArm'], pos['LeftHand'], R70['LeftLowerArm']),
    '왼손': (pos['LeftHand'], pos['LeftHand'], R70['LeftHand']),
    '포': (cannon - cannonF * 5.5, cannon + cannonF * 5.5, 1.5),
    '대검': (lerp(hilt, tip, 0.12), tip, 0.8),
    '왼허벅지': (lerp(pos['LeftUpperLeg'], pos['LeftLowerLeg'], 0.3), pos['LeftLowerLeg'], R70['LeftUpperLeg']),
    '왼정강이': (pos['LeftLowerLeg'], pos['LeftFoot'], R70['LeftLowerLeg']),
    '왼발': (pos['LeftFoot'], pos['LeftToes'], R70['LeftFoot']),
    '오른허벅지': (lerp(pos['RightUpperLeg'], pos['RightLowerLeg'], 0.3), pos['RightLowerLeg'], R70['RightUpperLeg']),
    '오른정강이': (pos['RightLowerLeg'], pos['RightFoot'], R70['RightLowerLeg']),
    '오른발': (pos['RightFoot'], pos['RightToes'], R70['RightFoot']),
}
pairs = [('오른아래팔', '몸통아래'), ('오른아래팔', '몸통위'), ('오른손', '몸통아래'), ('오른손', '몸통위'), ('오른손', '머리'), ('오른아래팔', '머리'),
         ('왼아래팔', '몸통아래'), ('왼아래팔', '몸통위'), ('왼손', '몸통아래'), ('왼손', '몸통위'), ('포', '몸통아래'), ('포', '몸통위'), ('포', '머리'),
         ('대검', '몸통아래'), ('대검', '몸통위'), ('대검', '머리'), ('대검', '왼허벅지'), ('대검', '왼정강이'), ('대검', '오른허벅지'), ('대검', '오른정강이'),
         ('대검', '왼발'), ('대검', '오른발'), ('대검', '왼위팔'), ('대검', '왼아래팔'), ('대검', '포'),
         ('오른아래팔', '왼아래팔'), ('오른아래팔', '포'), ('오른손', '포'), ('오른위팔', '왼위팔'),
         ('오른아래팔', '오른허벅지'), ('오른아래팔', '왼허벅지'), ('왼아래팔', '왼허벅지'), ('왼아래팔', '오른허벅지'), ('포', '왼허벅지'), ('포', '오른허벅지'),
         ('왼허벅지', '오른허벅지'), ('왼정강이', '오른정강이'), ('왼발', '오른발'), ('왼정강이', '오른발'), ('오른정강이', '왼발'),
         ('오른위팔', '몸통아래')]
for a, b in pairs:
    pa, qa, ra = segs[a]; pb, qb, rb = segs[b]
    d, ca, cb = seg_dist(pa, qa, pb, qb)
    depth = ra + rb - d
    mask = depth > 0.6
    group(mask, depth, '파고듦', lambda v, k, a=a, b=b: f"{a} ↔ {b} {v:.1f}m 겹침(거리 {ra + rb - v:.1f}m, 굵기 합 {ra + rb:.1f}m) @({ca[k][0]:.0f},{ca[k][1]:.0f},{ca[k][2]:.0f})", gap=3)

# 5. 발: 디딘 채 기울어짐, 땅 아래, 디딘 채 미끄러짐, 발가락 땅 아래
for side, nm in (('L', '왼'), ('R', '오른')):
    flat = F(f'foot{side}.flat'); tilt = F(f'foot{side}.tilt'); up = F(f'foot{side}.up'); planted = F(f'foot{side}.planted')
    foot = pos['LeftFoot' if side == 'L' else 'RightFoot']; toes = pos['LeftToes' if side == 'L' else 'RightToes']
    low = up < 0.6  # 땅 가까이
    mask = low & (tilt > 8)
    group(mask, tilt, '발바닥 기울어짐', lambda v, k, nm=nm: f"{nm}발이 땅 가까이(+{up[k]:.1f}m)에서 {v:.0f}° 기울어짐", gap=3, minlen=3)
    mask = up < -0.4
    group(mask, -up, '발 파묻힘', lambda v, k, nm=nm: f"{nm} 발목이 서 있을 때보다 {v:.1f}m 낮음", gap=3)
    toey = toes[:, 1] - (foot[:, 1] - up)  # 발가락 높이(서 있을 때 발목 높이 기준)
    ok = (flat > 0.5)
    toe0 = np.median(toey[ok]) if ok.sum() > 0 else np.median(toey)
    mask = toey < toe0 - 0.6
    group(mask, toe0 - toey, '발끝 파묻힘', lambda v, k, nm=nm: f"{nm} 발끝이 서 있을 때보다 {v:.1f}m 낮음", gap=3)
    mv = np.zeros(T); mv[1:] = np.linalg.norm((foot[1:] - foot[:-1])[:, [0, 2]], axis=1)
    both = np.zeros(T, bool); both[1:] = (up[1:] < 0.3) & (up[:-1] < 0.3)
    mask = both & (mv > 0.06)
    group(mask, mv, '발 끌림', lambda v, k, nm=nm: f"{nm}발이 땅에 닿은 채 한 틱 {v:.2f}m 움직임", gap=4, minlen=3)

# 6. 다리 엇갈림: 골반 방향 기준으로 왼발이 오른발보다 오른쪽
hipsF = qrot(rot['Hips'], np.tile([0, 0, 1.0], (T, 1)))
hipR = pos['RightUpperLeg'] - pos['LeftUpperLeg']; hipR[:, 1] = 0; hipR = unit(hipR)
lr = np.sum((pos['LeftFoot'] - pos['RightFoot']) * hipR, 1)
mask = lr > 0.5
group(mask, lr, '다리 엇갈림', lambda v, k: f"왼발이 오른발보다 {v:.1f}m 오른쪽(골반 기준)", gap=3)
kr = np.sum((pos['LeftLowerLeg'] - pos['RightLowerLeg']) * hipR, 1)
mask = kr > 0.3
group(mask, kr, '무릎 엇갈림', lambda v, k: f"왼무릎이 오른무릎보다 {v:.1f}m 오른쪽(골반 기준)", gap=3)

# 7. 어깨: 위팔이 몸통 뒤로 너무 젖혀짐(가슴 기준 뒤쪽 성분), 등 뒤로 넘어감
chestF = qrot(rot['Chest'], np.tile([0, 0, 1.0], (T, 1)))
chestU = unit(pos['Neck'] - pos['Chest'])
for side, nm in (('Right', '오른'), ('Left', '왼')):
    up_dir = unit(pos[side + 'LowerArm'] - pos[side + 'UpperArm'])
    back = -np.sum(up_dir * unit(chestF - chestU * np.sum(chestF * chestU, 1)[:, None]), 1)
    behind = np.degrees(np.arcsin(np.clip(back, -1, 1)))
    mask = behind > 50
    group(mask, behind, '어깨 젖힘', lambda v, k, nm=nm: f"{nm} 위팔이 가슴 뒤로 {v:.0f}° 젖혀짐", gap=3)

# 7b. 몸 돌기: 골반(두 엉덩이 관절을 잇는 선)의 방향이 0.5초 안에 60도 넘게 돌고, 두 발이 함께 뜸
def yaw_of(a, b):
    d = pos[b] - pos[a]
    return np.degrees(np.arctan2(-d[:, 2], d[:, 0]))
pyaw = np.unwrap(np.radians(yaw_of('LeftUpperLeg', 'RightUpperLeg')))
pyaw = np.degrees(pyaw)
turn = np.array([np.max(pyaw[i:i + 25]) - np.min(pyaw[i:i + 25]) for i in range(T)])
mask = turn > 60
group(mask, turn, '몸 돌기', lambda v, k: f"골반이 0.5초 안에 {v:.0f}° 돎 (이때 골반 {pyaw[k]:.0f}°, 정면 0°)", gap=5)
upL = F('footL.up'); upR = F('footR.up')
mask = (upL > 1.0) & (upR > 1.0)
group(mask, np.minimum(upL, upR), '두 발 뜸', lambda v, k: f"두 발이 함께 {v:.1f}m 넘게 뜸(왼 {upL[k]:.1f}, 오른 {upR[k]:.1f})", gap=3)

# 8. 골반 높이 튐
hy = pos['Hips'][:, 1]
dh = np.zeros(T); dh[1:] = np.abs(hy[1:] - hy[:-1])
mask = dh > 0.25
group(mask, dh, '골반 튐', lambda v, k: f"골반 높이가 한 틱에 {v:.2f}m 바뀜", gap=2)

# 정리
order = ['몸 돌기', '두 발 뜸', '튐(관절)', '튐(자리)', '비틀림 튐', '거꾸로 꺾임', '파고듦', '무릎 방향', '다리 엇갈림', '무릎 엇갈림', '발 파묻힘', '발끝 파묻힘',
         '발바닥 기울어짐', '발 끌림', '무릎 쭉 폄', '비틀림 큼', '어깨 젖힘', '떨림', '골반 튐']
events.sort(key=lambda e: (order.index(e[0]) if e[0] in order else 99, e[1]))
for kind, a, b, peak, k, text in events:
    print(f"{kind}\t{t[a]:.2f}~{t[b]:.2f}s\t정점 {t[k]:.2f}s(사진 {k // 2:03d})\t{text}\t{label(k)}")

# 첫머리(2026-12-11 선우: 패턴 초반에 칼을 현란하게 휘두르는 것을 살짝 줄인다): 시작 자세(첫 일격 전 서 있는 동안의 시작 자세 동작)와
# 첫 일격 들기·버티기 동안 칼이 돈 각의 합과 칼끝의 가장 빠른 때, 첫 일격을 칠 때와 견준다. 찍기를 시작한 첫 0.06초는 뺀다(앞 장면의 자세가 섞인다).
bladev = unit(tip - hilt)
def opening(mask, name):
    mask = mask & (t >= 0.06)
    idx = np.where(mask)[0]
    if len(idx) < 2:
        print(f'# 첫머리 {name}: 없음'); return 0.0
    a, b = idx[0], idx[-1]
    turn = np.degrees(np.arccos(np.clip(np.sum(bladev[a + 1:b + 1] * bladev[a:b], 1), -1, 1)))
    speed = np.linalg.norm(tip[a + 1:b + 1] - tip[a:b], axis=1) / 0.02
    print(f'# 첫머리 {name}: {t[a]:.2f}~{t[b]:.2f}초 칼이 돈 각 {turn.sum():.0f}°, 칼끝 가장 빠름 {speed.max():.0f}m/s')
    return turn.sum()
stance_clip = np.array([s.split('#')[0] in ('MS_stance_low', 'AC_stance_high', 'GS_blocking_1') for s in shown])
steps = np.array(step); beats = np.array(beat)
total = opening((steps == 'Idle') & (beats == '0') & stance_clip, '시작 자세')
total += opening((beats == '1') & np.isin(steps, ['Rise', 'Hold']), '첫 일격 들기·버티기')
print(f'# 첫머리 준비 동작 합: 칼이 돈 각 {total:.0f}°')
opening((beats == '1') & (steps == 'Strike'), '첫 일격 치기')

# 회전(2026-12-11 선우: 돌 때 발이 안 움직이고 빙글빙글 돈다): 골반이 3초 안에 한쪽으로 200도 넘게 도는 구간마다
# 도는 각과 시간, 발마다 걸음 수(발목이 1m 넘게 들린 횟수)와 땅에 닿아 있던 몫, 땅에 닿은 채 미끄러진 거리, 끝난 뒤 1.5초 안에 거꾸로 되돌아 돈 각.
def spins():
    found, i = [], 0
    while i < T - 1:
        j_best = None
        for j in range(i + 1, T):
            if t[j] - t[i] > 3.0: break
            if abs(pyaw[j] - pyaw[i]) >= 200: j_best = j
        if j_best is None: i += 1; continue
        sgn = np.sign(pyaw[j_best] - pyaw[i]); a, b = i, j_best
        while b + 1 < T and (pyaw[b + 1] - pyaw[b]) * sgn > 0.2: b += 1
        while a > 0 and (pyaw[a] - pyaw[a - 1]) * sgn > 0.2: a -= 1
        found.append((a, b, sgn)); i = b + 1
    return found
for a, b, sgn in spins():
    after = np.where(t <= t[b] + 1.5)[0][-1]
    back = max(0.0, float(np.max((pyaw[b] - pyaw[b:after + 1]) * sgn)))
    parts = []
    for side, nm in (('L', '왼'), ('R', '오른')):
        up = F(f'foot{side}.up')[a:b + 1]
        foot = pos['LeftFoot' if side == 'L' else 'RightFoot'][a:b + 1]
        lifts = int(np.sum((up[1:] > 1.0) & (up[:-1] <= 1.0)))
        ground = up < 0.3
        mv = np.linalg.norm((foot[1:] - foot[:-1])[:, [0, 2]], axis=1)
        slide = mv[ground[1:] & ground[:-1]]
        parts.append(f"{nm}발 걸음 {lifts}번, 땅에 {100 * ground.mean():.0f}%, 닿은 채 미끄러짐 {slide.sum():.1f}m(한 틱 최대 {slide.max() if len(slide) else 0:.2f}m), 가장 높이 {up.max():.1f}m")
    print(f"# 회전 {t[a]:.2f}~{t[b]:.2f}초 {abs(pyaw[b] - pyaw[a]):.0f}° ({abs(pyaw[b] - pyaw[a]) / max(0.02, t[b] - t[a]):.0f}°/초) [{label(a)} → {label(b)}]: "
          + " / ".join(parts) + f" / 끝난 뒤 1.5초 안에 거꾸로 {back:.0f}°")
