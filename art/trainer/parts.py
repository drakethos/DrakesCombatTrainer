"""The Trainer's parts: build() -> [(object, weight rule)]. The shapes are ours; every surface is wrapped onto Valheim's own materials."""
from lib import *
H, HS = J['Head'], HEAD; S = {-1: 'Left', 1: 'Right'}
h = lambda x, y, z: H + HS * V(x, y, z)                             # a point on the head, in human-sized metres from the joint
def seg(p, a, b): return cone(p, a, b, 0., 0.)
def side(s, n): return J[S[s] + n]
def unit(v): return v / np.linalg.norm(v)

# ---- head: the player's face texture projected onto ours (skin_uv.npz: made by skin_uv.py) -------------------------------------
SCAR = [(h(.050, .168, .075), h(.040, .115, .110)), (h(.040, .072, .105), h(.052, .028, .085)), (h(-.058, .062, .088), h(-.030, .040, .108))]
def head_sdf(p):
    q = (p - H) / HS; m = np.stack([np.abs(q[..., 0]), q[..., 1], q[..., 2]], -1)
    d = su(ell(q, V(0, .128, -.006), (.080, .092, .100)), ell(q, V(0, .062, .030), (.063, .085, .068)), .03)
    d = su(d, ell(q, V(0, .008, .044), (.056, .040, .050)), .03); d = su(d, cone(q, V(0, -.09, -.028), V(0, .04, -.004), .066, .058), .03)
    d = su(d, ell(m, V(.047, .068, .066), (.024, .017, .024)), .016); d = ss(d, ell(m, V(.034, .090, .104), (.023, .0135, .022)), .010)       # cheekbones, sockets
    d = su(d, cone(m, V(.008, .108, .101), V(.052, .113, .080), .0125, .0095), .010); d = su(d, cone(q, V(0, .110, .096), V(.004, .066, .118), .0095, .0165), .010)   # heavy brow, broken nose
    d = su(d, ell(m, V(.0145, .062, .105), (.0115, .0105, .013)), .007); d = su(d, cone(m, V(.016, .0935, .0950), V(.050, .0950, .0835), .0068, .0050), .004); d = su(d, cone(m, V(.018, .0800, .0945), V(.050, .0795, .0830), .0050, .0045), .006)
    e = su(ell(m, V(.083, .080, -.008), (.011, .032, .021)), ell(m, V(.080, .052, .004), (.010, .013, .011)), .01); e = ss(e, ell(m, V(.095, .084, -.002), (.008, .020, .012)), .005); d = np.minimum(d, e) * HS
    for a, b in SCAR: d = ss(d, seg(p, a, b) - .0026, .003)
    return d
def face_uv(o):
    """Head UVs on the player's face texture. DCT_PLAYER=<json dump of the player mesh> recomputes them; else the saved ones are used."""
    f = os.path.join(HERE, 'face_uv.npz'); src = os.environ.get('DCT_PLAYER')
    if not src: return set_uv(o, [np.load(f)['uv']])
    m = json.load(open(src))['renderers'][0]; to = np.array(m['toRoot']).reshape(4, 4); m = m['mesh']; P = np.array(m['pos']).reshape(-1, 3) @ to[:3, :3] + to[3, :3]; U = np.array(m['uv']).reshape(-1, 2); T = np.array(m['subs'][0]).reshape(-1, 3); P = P - np.array(REST['Head']['pos'])
    isl = np.arange(len(P))                                                                          # uv islands = connected triangles
    for _ in range(60): k = isl[T].min(1); new = isl.copy(); [np.minimum.at(new, T[:, i], k) for i in range(3)]; done = (new == isl).all(); isl = new; ks = isl
    c = P[T].mean(1); T = T[(c[:, 1] > -.12) & (np.abs(c[:, 0]) < .13)]; ids, cnt = np.unique(isl[T[:, 0]], return_counts=True); T = T[np.isin(isl[T[:, 0]], ids[cnt > 50])]
    b = np.array([(i, j, 7 - i - j) for i in range(8) for j in range(8 - i)]) / 7.; SP = np.einsum('bk,tkd->tbd', b, P[T]).reshape(-1, 3); SU = np.einsum('bk,tkd->tbd', b, U[T]).reshape(-1, 2); SI = np.repeat(isl[T[:, 0]], len(b))
    p, fi, c, n = corners(o); q, cq = (p - H) / HS, (c - H) / HS; near = lambda x, mask: np.concatenate([np.where(mask, ((x[i:i + 200, None] - SP[None]) ** 2).sum(-1), 9).argmin(1) for i in range(0, len(x), 200)]); face = SI[near(cq, np.ones(len(SP), bool))]; uv = np.zeros((len(q), 2), np.float32)
    for k in np.unique(face): s = face[fi] == k; uv[s] = SU[near(q[s], SI == k)]
    set_uv(o, [uv]); np.savez_compressed(f, uv=uv)
def head():
    o = whole(sculpt('head', head_sdf, H + V(-.135, -.14, -.16), H + V(.135, .31, .19), .0032, 1000), 'skin'); c = h(-.034, .0885, .0835); r = .0150 * HS
    face_uv(o); t = np.radians([0, 80, 128, 150, 167, 180]); e = tube(c + np.stack([t * 0, t * 0, -np.cos(t) * r], 1), np.sin(t) * r + 1e-4, np.sin(t) * r + 1e-4, V(0, 1, 0), 8); return [(o, 'Head*neck'), (whole(join('eye', [e], eye_uv), 'skin'), 'Head')]
PX = lambda x, y: (x / 256, 1 - y / 256)
def eye_uv(n, q, l): t = q[:, 0].mean(); return np.tile(PX(71.5, 59.8) if t > .82 else PX(124, 22.5) if t > .62 else PX(127, 16), (len(q), 1))        # pupil, iris, white: pixels of the player's own eye
PC = h(.035, .090, .093); PN = unit(V(.42, .02, .90)); SN = unit(np.cross(h(.035, .10, .09) - h(-.085, .165, -.01), h(.035, .10, .09) - h(.03, .13, -.105)))
def patch():
    def f(p):
        q = p - PC; z = q @ PN; r = np.linalg.norm(q - z[..., None] * PN, axis=-1); disc = np.maximum(np.abs(z - (.012 - r * r * 9)) - .0042, r - .0360); strap = np.maximum(np.abs(head_sdf(p) - .006) - .0034, np.abs((p - h(.035, .10, .09)) @ SN) - .0085); return np.minimum(disc, np.maximum(np.maximum(strap, .026 - r), H[2] - .075 - p[..., 2]))
    o = wrap(sculpt('patch', f, H + V(-.125, .02, -.16), H + V(.125, .29, .18), .0028, 300), 'leather', dens=220); u = unit(np.cross(PN, V(0, 1, 0))); w = np.cross(PN, u); a = np.arange(12) / 12 * 2 * np.pi; e = u * np.cos(a)[:, None] + w * np.sin(a)[:, None]
    rim = tube(PC + e * .0360 + PN * .0005, [.0052] * 12, [.0052] * 12, PN, 5, closed=True); T = [rim]
    for k in range(5): b = k * 2 * math.pi / 5 + .3; c = PC + (u * math.cos(b) + w * math.sin(b)) * .0225 + PN * .010; T.append(tube([c - PN * .003, c + PN * .003, c + PN * .005], [.0052, .0045, .0015], [.0052, .0045, .0015], u, 5))
    return [(o, 'Head'), (wrap(join('rim', T, lambda n, q, l: q), 'steel', dens=220), 'Head')]

# ---- hair and beard: chunky locks, player-hair texture run along each one ------------------------------------------------------
def strands(off=0):
    def uv(n, q, ln): o = ((n + off) * .618) % 1; k = q[:, 1] / (2 * np.pi); k = np.where(k > 1, 2 - k, k); return np.stack([.03 + .33 * o + .15 * np.abs(1 - 2 * k), o * 3.1 - q[:, 0] * ln * 2.6], 1)
    return uv
full = lambda t: np.clip(t * 5 + .45, 0, 1) * (1 - t ** 2.6) ** .75
def hair():
    r = np.random.RandomState(4); L = []; A = lambda P, w, th, out, rings, segs, prof=None, tw=0.: L.append(lock(P, w, th, out, rings, segs, prof, tw))
    crown = lambda t: np.clip(t * 9 + .35, 0, 1) * (1 - t ** 3) ** .6
    for a in np.linspace(-1.42, 1.42, 15):                                                            # swept straight back from a receding hairline
        s, c = math.sin(a), math.cos(a); A([h(.074 * s, .128 + .083 * c, .040 - .03 * abs(s)), h(.092 * s, .135 + .118 * c, -.03), h(.092 * s, .10 + .085 * c, -.135), h(.072 * s, .02, -.135), h(.085 * s + r.uniform(-.01, .01), -.125 - r.uniform(0, .05), -.105)], .021 * HS, .012 * HS, V(s, c * .6 + .1, -.55), 6, 4, crown)
    for i in range(7): x = (i - 3) / 3; A([h(.070 * x, .11, -.092), h(.085 * x, .02, -.150), h(.085 * x, -.07, -.135), h(.095 * x, -.17 - r.uniform(0, .05), -.115)], .024 * HS, .012 * HS, V(x * .8, 0, -1), 4, 4)
    for s in (-1, 1):
        for k in range(3): A([h(s * .078, .135 - .012 * k, .032 - .03 * k), h(s * .097, .10, .02 - .035 * k), h(s * .093, .02, -.01 - .035 * k), h(s * .098, -.10 - .03 * k, .012 - .04 * k)], .013 * HS, .009 * HS, V(s, 0, .2), 5, 4)
    def cap(p): q = (p - H) / HS; d = ell(q, V(0, .126, -.010), (.0855, .0965, .1035)); return np.maximum(np.maximum(d, q[..., 2] - (.040 + .012 * np.cos(q[..., 0] * 60) - .5 * np.maximum(.150 - q[..., 1], 0))), .012 - q[..., 1]) * HS
    o = whole(sculpt('cap', cap, H + V(-.13, -.01, -.16), H + V(.13, .30, .10), .0042, 160), 'hair'); p, fi, c, n = corners(o); q = (p - H) / HS; set_uv(o, [np.stack([.27 + q[:, 0] * 2.4, q[:, 2] * 2.5], 1)]); gr = [x for i, x in enumerate(L) if i in (0, 1, 13, 14, 22, 25)]; red = [x for i, x in enumerate(L) if i not in (0, 1, 13, 14, 22, 25)]
    return [(whole(join('hair', red, strands()), 'hair'), 'Head*hairback'), (whole(join('temples', gr, strands(3)), 'grey'), 'Head*hairback'), (o, 'Head')]
def beard():
    r = np.random.RandomState(9); L = []
    for layer, (n, ylen, zt, w) in enumerate(((13, .420, .222, .038), (11, .335, .240, .036), (7, .225, .222, .036))):
        for i in range(n):
            u = (i - (n - 1) / 2) / ((n - 1) / 2); a = u * (1.45 - .22 * layer); s, c = math.sin(a), math.cos(a); st = h(.071 * s, .046 * s * s + .004 - .004 * layer, .020 + .062 * c + .004 * layer)
            e = V(H[0] + .125 * u * (1 - .35 * abs(u)) + r.uniform(-.008, .008), H[1] - ylen * (1 - .42 * u * u) + r.uniform(-.02, .02), zt - .035 * abs(u)); L.append(lock([st, st + V(.045 * s, -.035, .055 * c + .02), V(e[0] * 1.45, (st[1] + e[1]) / 2 - .02, e[2] + .030 - .03 * abs(u)), e], w, .017, V(s * .9, .15, c), 6, 4, full, r.uniform(-.4, .4)))
    for s in (-1, 1):                                                                                 # moustache, eyebrows
        L.append(lock([h(s * .003, .046, .114), h(s * .030, .050, .128), h(s * .060, .010, .112), h(s * .058, -.075, .105)], .0165 * HS, .0125 * HS, V(s * .35, .4, 1), 7, 5, full, s * .5)); L.append(lock([h(s * .010, .040, .112), h(s * .034, .032, .118), h(s * .046, -.01, .115), h(s * .034, -.070, .118)], .0135 * HS, .011 * HS, V(s * .2, .4, 1), 5, 4, full))
        for k in range(3 if s < 0 else 0): x = .011 + .014 * k; L.append(lock([h(s * x, .1115 + .0018 * k, .1135 - .0055 * k), h(s * (x + .012), .123, .120 - .006 * k), h(s * (x + .026), .1150 - .001 * k, .105 - .007 * k)], .0095 * HS, .0075 * HS, V(s * .2, .3, 1), 4, 4, full))
    plait = lambda t: (.62 + .42 * np.abs(np.sin(t * np.pi * 6.5))) * np.where(t > .88, 1.1 - (t - .88) * 5, 1); R = []
    for s in (-1, 1):
        P = [h(s * .050, -.030, .088), h(s * .078, -.095, .125), V(s * .115, H[1] - .23, .250), V(s * .100, H[1] - .365, .262)]; L.append(lock(P, .0205, .0185, V(s * .3, 0, 1), 20, 5, plait))
        for t in (.46, .86): c = bez(P, [t - .03, t - .025, t + .025, t + .03]); R.append(tube(c, [.017, .0235, .0235, .017], [.017, .0220, .0220, .017], V(s * .3, 0, 1), 8))
    gr = (0, 12, 25, 29)
    return [(whole(join('beard', [x for i, x in enumerate(L) if i not in gr], strands(5)), 'hair'), 'Head*beard'), (whole(join('streaks', [L[i] for i in gr], strands(2)), 'grey'), 'Head*beard'), (wrap(join('beardrings', R, lambda n, q, l: q), 'brass', dens=260), 'Head*beard')]

# ---- torso: iron scales over leather ---------------------------------------------------------------------------------------------
def body(p):
    d = su(ell(p, V(0, .815, .018), (.262, .200, .222)), ell(p, V(0, 1.015, -.018), (.262, .180, .182)), .09); d = su(d, ell(p, V(0, .665, -.008), (.240, .13, .195)), .07); m = np.stack([np.abs(p[..., 0]), p[..., 1], p[..., 2]], -1); return su(d, cone(m, V(.06, 1.165, -.048), V(.195, 1.150, -.050), .085, .080), .06)
def torso():
    f = lambda p: np.maximum(body(p) - .014 - .012 * smooth(p[..., 1], .72, .735) * smooth(1.073 - p[..., 1], 0, .012), .600 - p[..., 1]); up = V(0, 1, 0)
    o = sculpt('torso', f, (-.36, .59, -.29), (.36, 1.29, .30), .0065, 620, [(V(0, y, 0), up) for y in (.728, 1.070)]); wrap(o, lambda c, n: np.where((c[:, 1] > .728) & (c[:, 1] < 1.070), 'scales', 'strap'), (V(0, .737, 0), V(0, 1.7, 0)), dens=135); return [(o, 'torso')]
def collar():
    L = []; r = np.random.RandomState(3)
    for ring, (rx, rz, y, ln, n) in enumerate(((.215, .155, 1.205, .088, 24), (.185, .135, 1.238, .080, 20), (.150, .112, 1.262, .062, 14))):
        for i in range(n):
            a = (i + .5 * ring) / n * 2 * np.pi; s, c = math.sin(a), math.cos(a)
            if c > .80: continue                                                                       # open at the throat, under the beard
            st = V(rx * .74 * s, y + .022, -.045 + rz * .70 * c); e = V((rx + .055) * s, y - ln * r.uniform(.75, 1.2), -.045 + (rz + .055) * c); L.append(lock([st, st + V(.06 * s, .028, .06 * c), e + V(.012 * s, .03, .012 * c), e], .031, .012, V(s, .7, c), 3, 4, lambda t: (1 - t ** 2) ** .7 + .02))
    def uv(n, q, ln): o = (n * .618) % 1; k = np.abs(1 - q[:, 1] / np.pi); return np.stack([.035 + .17 * o + .06 * k, .69 - .16 * q[:, 0] - .02 * o], 1)
    core = lambda p: np.sqrt((np.sqrt((p[..., 0] / 1.30) ** 2 + (p[..., 2] + .045) ** 2) - .105) ** 2 + ((p[..., 1] - 1.205) * 1.05) ** 2) - .045; return [(whole(join('collar', L, uv), 'fur'), 'collar'), (wrap(sculpt('collarcore', core, (-.25, 1.13, -.23), (.25, 1.28, .14), .0065, 180), 'fur', dens=170), 'collar')]

# ---- belt, baldric, buckle, pouches ------------------------------------------------------------------------------------------------
BN = unit(V(.62, .74, .10)); BP = V(0, .93, .10)
def belt():
    b = lambda p: body(p) - .0245; band = lambda p: np.maximum(np.abs(b(p) - .004) - .0085, np.abs(p[..., 1] - .700) - .036); bal = lambda p: np.maximum(np.maximum(np.abs(b(p) - .002) - .0070, np.abs((p - BP) @ BN) - .028), .70 - p[..., 1]); out = []
    out.append((wrap(sculpt('belt', band, (-.36, .65, -.29), (.36, .75, .32), .0055, 260), 'strap', (V(0, .66, 0), V(0, 1, 0))), 'torso')); out.append((wrap(sculpt('baldric', bal, (-.36, .68, -.29), (.36, 1.29, .32), .0055, 260), 'leather', dens=120), 'torso'))
    z = float(np.linspace(.1, .4, 3000)[np.argmax(b(np.stack([np.zeros(3000), np.full(3000, .70), np.linspace(.1, .4, 3000)], 1).astype(np.float32)) > .012)]) + .004; cs = np.array([(-.052, -.043), (.052, -.043), (.052, .043), (-.052, .043)]); T = []
    for i in range(4): a, c = cs[i], cs[(i + 1) % 4]; d = (c - a) / np.linalg.norm(c - a) * .009; T.append(tube([V(*(a - d), z) + V(0, .70, 0), V(*(c + d), z) + V(0, .70, 0)], [.0125] * 2, [.0105] * 2, V(0, 0, 1), 4, phase=np.pi / 4))
    T.append(tube([V(-.006, .70, z + .006), V(.056, .70, z + .006)], [.006] * 2, [.006] * 2, V(0, 0, 1), 4)); out.append((wrap(join('buckle', T, lambda n, q, l: q), 'brass', dens=150), 'torso'))
    def pouch(p): return np.min([np.minimum(box(p, c, (.040 * s, .043 * s, .030 * s), .012), box(p, c + V(0, .020, .006), (.043 * s, .026 * s, .032 * s), .010)) for c, s in ((V(-.205, .650, .150), 1.), (V(.222, .650, .120), .85))], 0)
    out.append((wrap(sculpt('pouches', pouch, (-.27, .58, .06), (.28, .72, .21), .0055, 220), 'leather', dens=150), 'torso')); return out

# ---- skirt of the coat -----------------------------------------------------------------------------------------------------------------
def skirt():
    def f(p):
        t = smooth(.72 - p[..., 1], 0, .40); rx, rz = .244 + .085 * t, .204 + .080 * t; k = np.linalg.norm(np.stack([p[..., 0] / rx, (p[..., 2] + .004) / rz], -1), axis=-1); a = np.arctan2(p[..., 0], p[..., 2]); d = np.abs((k - 1) * np.minimum(rx, rz) + .009 * np.sin(a * 9) * t) - .0115
        d = np.maximum(d, np.maximum(.335 + .012 * np.sin(a * 7 + 1) - p[..., 1], p[..., 1] - .705)); sl = np.abs(p[..., 0]) - (.012 + .16 * np.maximum(.66 - p[..., 1], 0)); sb = np.abs(p[..., 0]) - (.004 + .06 * np.maximum(.52 - p[..., 1], 0)); return np.maximum(d, np.where(p[..., 2] > 0, -sl, -sb))
    o = sculpt('skirt', f, (-.38, .30, -.34), (.38, .73, .34), .0070, 620, [(V(0, .388, 0), V(0, 1, 0))] + [(V(s * .045, .66, 0), unit(V(s, .16, 0))) for s in (-1, 1)])
    return [(wrap(o, lambda c, n: np.where((c[:, 1] < .388) | ((np.abs(c[:, 0]) < .045 + .16 * (.66 - c[:, 1])) & (c[:, 2] > 0)), 'leather', 'cloth'), (V(0, .30, 0), V(0, 1, 0)), dens=110), 'skirt')]

# ---- arms --------------------------------------------------------------------------------------------------------------------------------
FING = ('Index', 'Middle', 'Ring', 'Pinky', 'Thumb')
def tips(s, f): a, b, c = (side(s, 'Hand%s%d' % (f, k)) for k in (1, 2, 3)); return [a, b, c, c + (c - b) * 1.0]
def arm(s):
    A, E, W = side(s, 'Arm'), side(s, 'ForeArm'), side(s, 'Hand'); ax = unit(W - E); bx = lambda P, m: (np.min(P, 0) - m, np.max(P, 0) + m); out = []
    def sl(p): t = along(p, A, E); return su(cone(p, A + (A - E) * .05, E, .098, .078), cone(p, E, E + (W - E) * .45, .078, .060), .02) - np.where(t < 1, .0085 * np.abs(np.sin(np.clip(t, -.3, 1) * np.pi * 3.5)), 0)
    out.append((wrap(sculpt('sleeve%+d' % s, sl, *bx([A, E, W], .125), .0055, 330), 'cloth', (A, E), dens=110), 'arm%+d' % s))
    lame = lambda p: np.maximum(cone(p, E, W, .094, .052) - .003 - .0075 * (1 - ((along(p, E, W) * 4.2) % 1)), np.maximum(.24 - along(p, E, W), along(p, E, W) - .98) * .24)
    out.append((wrap(sculpt('bracer%+d' % s, lame, *bx([E, W], .115), .0050, 300), 'steel', (E, W), dens=120), 'arm%+d' % s))
    def hand(p):
        d = cone(p, W - ax * .02, W + ax * .02, .040, .040)
        for f_ in FING[:4]: d = su(d, cone(p, W + ax * .012, side(s, 'Hand%s1' % f_), .026, .0205), .010)
        for f_ in FING: q = tips(s, f_); d = su(d, np.minimum(np.minimum(cone(p, q[0], q[1], .0185, .0170), cone(p, q[1], q[2], .0170, .0160)), cone(p, q[2], q[3], .0160, .0125)), .005 if f_ != 'Thumb' else .012)
        return su(d, cone(p, W, side(s, 'HandThumb1'), .026, .021), .012)
    out.append((wrap(sculpt('glove%+d' % s, hand, *bx([W] + [x for f_ in FING for x in tips(s, f_)], .055), .0040, 620), 'leather', dens=170), 'hand%+d' % s)); return out
def pauldron(s):
    A = side(s, 'Arm'); C = A + V(s * .012, .010, 0); ax = unit(side(s, 'ForeArm') - A); up = V(s * .60, .80, 0); n_ = 4 if s < 0 else 3; big = 1.08 if s < 0 else .98; T = []
    L = [(C + ax * (.034 * k), V(.128, .122, .135) * (big - .055 * k), .040 + .004 * k) for k in range(n_)]
    u = unit(up - ax * (up @ ax)); V_, F_, U_ = [], [], []
    def ring(c, r, e, a):                                                                               # where the plate's ellipsoid meets the plane at e along the arm
        D = u * np.cos(a)[:, None] + V(0, 0, 1) * np.sin(a)[:, None]; o_ = ax * e; qa = ((D / r) ** 2).sum(1); qb = 2 * ((D / r) * (o_ / r)).sum(1); qc = ((o_ / r) ** 2).sum() - 1; k = (-qb + np.sqrt(np.maximum(qb * qb - 4 * qa * qc, 0))) / (2 * qa); return c + o_ + D * k[:, None]
    for i, (c, r, e) in enumerate(L):                                                                   # forged plates: a dome on top, lames below it, a brass edge on each
        a = np.linspace(-1.62, 1.62, 11); hs = [-.100, -.085, -.055, -.015, e] if i == 0 else [.0, e]; g = np.stack([ring(c, r, x, a) for x in hs]); nr = unit(up) * .0; inn = c + (g - c) * .955; b = len(V_) and sum(map(len, V_)); n, m = len(hs), 11
        V_ += [g.reshape(-1, 3), inn.reshape(-1, 3)]; at = lambda y, x, k: b + k * n * m + y * m + x
        for y in range(n - 1):
            for x in range(m - 1): F_ += [(at(y, x, 0), at(y, x + 1, 0), at(y + 1, x + 1, 0), at(y + 1, x, 0)), (at(y, x, 1), at(y + 1, x, 1), at(y + 1, x + 1, 1), at(y, x + 1, 1))]
        if i == 0: F_ += [tuple(at(0, x, 0) for x in reversed(range(m)))]
        T.append(tube(g[-1], [.0085] * m, [.0085] * m, ax, 5))
    v = np.concatenate(V_); q = F_[0]; flip = np.cross(v[q[1]] - v[q[0]], v[q[2]] - v[q[0]]) @ (v[q[0]] - C) < 0; pl = make('pauldron%+d' % s, v, [tuple(reversed(x)) if flip else x for x in F_]); shade(pl)
    return [(wrap(pl, 'steel', dens=125), 'pauldron%+d' % s), (wrap(join('edges%+d' % s, T, lambda n, q, l: q), 'brass', dens=150), 'pauldron%+d' % s)]

# ---- legs -----------------------------------------------------------------------------------------------------------------------------------
def leg(s):
    U, K, F, T = side(s, 'UpLeg'), side(s, 'Leg'), side(s, 'Foot'), side(s, 'ToeBase'); bt = K + (F - K) * .22; c0 = K + (F - K) * .20; out = []; R = 'leg%+d' % s; lo = np.minimum(np.minimum(U, K), T) - V(.145, .012, .145); hi = np.maximum(np.maximum(U, K), T) + V(.145, .125, .15); lo[1] = -.012; mid = V(0, bt[1] + .03, 0)
    out.append((wrap(sculpt('trouser%+d' % s, lambda p: su(cone(p, U, K, .122, .098), cone(p, K, bt, .098, .090), .02), lo + V(0, .20, 0), hi, .0075, 170), 'linen', (K, U), dens=110), R)); shaft = lambda p: cone(p, bt, F + V(0, .02, 0), .098, .076)
    def boot(p): d = su(shaft(p), cone(p, F + V(0, -.024, -.018), T + V(0, .048, -.005), .068, .060), .03); d = su(d, cone(p, T + V(0, .043, -.01), T + V(0, .037, .055), .056, .045), .02); return np.maximum(np.maximum(np.minimum(d, np.maximum(d - .008, p[..., 1] - .020)), -p[..., 1]), p[..., 1] - bt[1] - .02)
    out.append((wrap(sculpt('boot%+d' % s, boot, lo, np.minimum(hi, mid + V(9, 0, 9)), .0060, 380, [(V(0, 0, T[2] + .014), V(0, 0, 1)), (V(0, .021, 0), V(0, 1, 0))]), lambda c, n: np.where((c[:, 2] > T[2] + .014) & (c[:, 1] > .021), 'steel', 'leather'), dens=120), R))
    out.append((wrap(sculpt('straps%+d' % s, lambda p: np.min([np.maximum(np.abs(shaft(p) - .005) - .006, np.abs(p[..., 1] - y) - .011) for y in (.13, .19, .25)], 0), lo, np.minimum(hi, mid + V(9, 0, 9)), .0060, 200), 'strap', (F, K), dens=120), R))
    out.append((wrap(sculpt('cuff%+d' % s, lambda p: np.sqrt((np.linalg.norm((p - c0)[..., [0, 2]], axis=-1) - .088) ** 2 + ((p - c0)[..., 1] * .72) ** 2) - .027 + .014 * (noise(p, (60, 35, 60), 5) - .5), c0 - .14, c0 + .14, .0060, 220), 'fur', (F, K), dens=190), R)); return out

# ---- the sword (hand at the origin, blade along +z, edge along x: how the game holds a two-hander) ----------------------------------------------
def sword():
    Z = [.17, .33, .44, .455, .62, .635, .82, .94, .955, 1.12, 1.135, 1.28, 1.38, 1.44, 1.475]; nick = {.455: (.009, 0), .635: (0, .011), .955: (0, .008), 1.135: (.010, 0)}; v, f = [], []                      # a wide old blade, nicked
    for z in Z:
        w = .046 - .012 * (z - .2) / 1.1 if z < 1.30 else .033 * math.sqrt(max((1.48 - z) / .18, 0)); a, b = nick.get(z, (0, 0)); g = .0045 if z < 1.0 else 0; v += [(w - a, 0, z), (w * .55, .0085, z), (0, .0085 - g, z), (-w * .55, .0085, z), (-w + b, 0, z), (-w * .55, -.0085, z), (0, -.0085 + g, z), (w * .55, -.0085, z)]
    for i in range(len(Z) - 1): f += [(i * 8 + k, i * 8 + (k + 1) % 8, (i + 1) * 8 + (k + 1) % 8, (i + 1) * 8 + k) for k in range(8)]
    n = (len(Z) - 1) * 8; f += [tuple(n + k for k in range(8)), tuple(reversed(range(8)))]; v = np.array(v, np.float32); bl = make('blade', v, f); p, fi, c, nn = corners(bl); set_uv(bl, [np.stack([.14 + p[:, 0] * 2.3, .02 + .96 * fold((p[:, 2] - .17) * 1.05)], 1)]); whole(bl, 'krom'); bl.data.polygons.foreach_set('use_smooth', [False] * len(bl.data.polygons))
    x = np.linspace(-.128, .128, 7); g = tube(np.stack([x, 0 * x, .165 + .035 * (np.abs(x) / .125) ** 2], 1), .010 + .006 * (1 - np.abs(x) / .128), .012 + .008 * (1 - np.abs(x) / .128), V(0, 1, 0), 6); gd = wrap(join('guard', [g], lambda n, q, l: q), 'dark', dens=60); a = np.arange(10) / 10 * 2 * np.pi
    kn = lambda c: tube([V(*c) + V(d, 0, 0) for d in (-.018, -.010, .010, .018)], [.006, .017, .017, .006], [.006, .017, .017, .006], V(0, 1, 0), 6)
    br = wrap(join('fittings', [kn((-.134, 0, .203)), kn((.134, 0, .203)), tube(np.stack([np.cos(a) * .029, a * 0, -.302 + np.sin(a) * .029], 1), [.0135] * 10, [.0125] * 10, V(0, 1, 0), 6, closed=True), tube([V(0, 0, -.274), V(0, 0, -.248)], [.022] * 2, [.022] * 2, V(0, 1, 0), 6)], lambda n, q, l: q), 'brass', dens=110)
    z = np.linspace(-.25, .155, 9); r = np.where(np.arange(9) % 2, .0205, .0180); gr = whole(join('grip', [tube(np.stack([0 * z, 0 * z, z], 1), r, r * .88, V(0, 1, 0), 7)], lambda n, q, l: np.stack([.41 + .20 * fold(q[:, 1] / np.pi), .02 + .31 * fold(q[:, 0] * 2.0)], 1)), 'krom'); return [(o, 'sword') for o in (bl, gd, br, gr)]
def build(): return head() + patch() + hair() + beard() + torso() + collar() + belt() + skirt() + arm(-1) + arm(1) + pauldron(-1) + pauldron(1) + leg(-1) + leg(1) + sword()
