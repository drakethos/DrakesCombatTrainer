"""Bone weights from the joints themselves: each rule blends along a bone chain across the joint planes."""
from lib import *
def chain(p, joints, bones, w):
    """bones[0] before joints[0], bones[1] after it...; w = half blend width at each joint."""
    W = {b: np.zeros(len(p), np.float32) for b in bones}; cur = np.ones(len(p), np.float32)
    for i, j in enumerate(joints):
        c = J[j]; nx = J[joints[i + 1]] if i + 1 < len(joints) else c + (c - J[joints[i - 1]] if i else V(0, 1, 0)); pv = J[joints[i - 1]] if i else c - (nx - c)
        d = (nx - c) / np.linalg.norm(nx - c) + (c - pv) / np.linalg.norm(c - pv); d /= np.linalg.norm(d); s = smooth((p - c) @ d, -w[i], w[i]) * cur; W[bones[i]] += cur - s; cur = s
    W[bones[-1]] += cur; return W
def blend(a, b, t): return {k: a.get(k, 0) * (1 - t) + b.get(k, 0) * t for k in set(a) | set(b)}
def one(p, b): return {b: np.ones(len(p), np.float32)}
SPINE = (['Spine', 'Spine1', 'Spine2'], ['Hips', 'Spine', 'Spine1', 'Spine2'], [.07, .08, .06])
def torso(p): return chain(p, *SPINE)
def arm(p, S, shoulder=.055): return chain(p, [S + 'Arm', S + 'ForeArm', S + 'Hand'], [S + 'Shoulder', S + 'Arm', S + 'ForeArm', S + 'Hand'], [shoulder, .04, .02])
def rule(name, p):
    S = 'Right' if '+1' in name else 'Left'
    if name == 'Head': return one(p, 'Head')
    if name == 'Head*neck': return blend(one(p, 'Head'), blend(one(p, 'Neck'), one(p, 'Spine2'), smooth(J['Neck'][1] - p[:, 1], -.02, .05)), smooth(J['Head'][1] - p[:, 1], -.03, .05) * smooth(.045 - p[:, 2], 0, .03))
    if name == 'Head*hairback': return blend(one(p, 'Head'), one(p, 'Spine2'), .65 * smooth(J['Head'][1] + .02 - p[:, 1], 0, .20))
    if name == 'Head*beard': return blend(one(p, 'Head'), one(p, 'Spine2'), .72 * smooth(J['Head'][1] - .05 - p[:, 1], 0, .30))
    if name == 'collar':
        up = one(p, 'Spine2'); 
        for s, X in ((-1, 'Left'), (1, 'Right')): up = blend(up, one(p, X + 'Shoulder'), .6 * smooth(p[:, 0] * s, .07, .16))
        return up
    if name == 'torso':
        t = torso(p)
        for s, X in ((-1, 'Left'), (1, 'Right')): t = blend(t, arm(p, X), smooth(p[:, 0] * s, .13, .23) * smooth(p[:, 1], 1.04, 1.12) * .85)
        return t
    if name == 'skirt':
        t = torso(p); d = .85 * smooth(.66 - p[:, 1], 0, .24); r = smooth(p[:, 0], -.10, .10); lg = {'RightUpLeg': r, 'LeftUpLeg': 1 - r}; return blend(t, lg, d)
    if name.startswith('sleeve') or name.startswith('arm'): return arm(p, S, .05)
    if name.startswith('pauldron'): return blend(one(p, S + 'Shoulder'), one(p, S + 'Arm'), .35 + .55 * smooth(J[S + 'Arm'][1] + .05 - p[:, 1], -.03, .11))
    if name.startswith('leg'): return chain(p, [S + 'UpLeg', S + 'Leg', S + 'Foot', S + 'ToeBase'], ['Hips', S + 'UpLeg', S + 'Leg', S + 'Foot', S + 'ToeBase'], [.06, .045, .025, .025])
    if name.startswith('hand'):
        from parts import FING, tips
        s = 1 if S == 'Right' else -1; E, H_ = J[S + 'ForeArm'], J[S + 'Hand']; ax = (H_ - E) / np.linalg.norm(H_ - E); base = blend(one(p, S + 'ForeArm'), one(p, S + 'Hand'), smooth((p - H_) @ ax, -.006, .018))
        D = []; seg_ = []
        for f in FING:
            q = tips(s, f)
            for k in range(3): ab = q[k + 1] - q[k]; t = np.clip(((p - q[k]) @ ab) / (ab @ ab), 0, 1); D.append(np.linalg.norm(p - (q[k] + t[:, None] * ab), axis=1)); seg_.append((f, k))
        D = np.stack(D, 1); w = np.exp(-(D / .0085) ** 2 + (D.min(1, keepdims=True) / .0085) ** 2); fi = D.reshape(len(p), 5, 3).min(2).argmin(1); w *= np.repeat(np.eye(5)[fi], 3, 1); w /= w.sum(1, keepdims=True)      # never two fingers at once
        F = {S + 'Hand%s%d' % (f, k + 1): w[:, i].astype(np.float32) for i, (f, k) in enumerate(seg_)}
        a = np.stack([tips(s, f)[0] for f in FING])[fi]; b = np.stack([tips(s, f)[1] for f in FING])[fi]; d = (b - a) / np.linalg.norm(b - a, axis=1, keepdims=True); return blend(base, F, smooth(((p - a) * d).sum(1), -.012, .010))
    if name == 'sword': return one(p, 'Sword')
    raise KeyError(name)
def top4(W, bones):
    M = np.stack([np.broadcast_to(W.get(b, 0.), (len(next(iter(W.values()))),)) for b in bones], 1); i = np.argsort(-M, 1)[:, :4]; w = np.take_along_axis(M, i, 1); w = np.where(w < .02, 0, w); return i, w / w.sum(1, keepdims=True)
