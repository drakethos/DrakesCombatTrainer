"""Small sculpting kit: signed-distance shapes on a numpy grid, lofted tubes (hair, sword), and UV wrapping onto Valheim's textures.
All shapes are in the game's axes (x = his right, y up, z forward, metres); meshes go to Blender as (x, z, y)."""
import bpy, numpy as np, json, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
V = lambda *a: np.array(a, np.float32)

# ---- his skeleton: the player's joints, resized. Parts are sculpted on AUTHOR (short and wide) and refitted to FIT, what he is in the game ---
REST = json.load(open(os.path.join(HERE, 'player_rest_joints.json')))
AUTHOR = dict(leg=.69, torso=.87, arm=.92, head=1.24, neck=.85, hip_w=1.18, sh_w=1.12)
FIT = dict(leg=.84, torso=.89, arm=.94, head=1.05, neck=1., hip_w=1.06, sh_w=1.02)        # about a head shorter than a player; leg, torso, head also in TrainerModel.cs
def joints(k):
    leg, torso, arm, head = k['leg'], k['torso'], k['arm'], k['head']
    def scale(n):
        if n in ('LeftUpLeg', 'RightUpLeg'): return V(k['hip_w'], torso, 1)
        if 'ToeBase' in n: return V(1, leg, 1)
        if n.endswith(('Leg', 'Foot')): return V(leg, leg, leg)
        if n == 'Head': return V(1, k['neck'], 1)
        if n in ('Jaw', 'Helmet_attach'): return V(head, head, head)
        if n in ('LeftArm', 'RightArm'): return V(k['sh_w'], arm, arm)
        if 'Shoulder' in n or 'Arm' in n or 'Hand' in n: return V(arm, arm, arm)
        return V(torso, torso, torso)
    j = {}
    def pos(n):
        if n in j: return j[n]
        r = REST[n]; p = V(*r['pos'])
        if r['parent'] not in REST:
            up = REST['LeftUpLeg']['pos'][1]; j[n] = V(p[0], up * leg - (up - p[1]) * torso, p[2])          # legs decide how high the hips stand
        else: j[n] = pos(r['parent']) + (p - V(*REST[r['parent']]['pos'])) * scale(n)
        return j[n]
    for n in REST: pos(n)
    return j
J, JF, HEAD = joints(AUTHOR), joints(FIT), AUTHOR['head']
GIRTH = dict(torso=.82, leg=.90, arm=.88)                         # thickness, AUTHOR to FIT: a touch heavier than a player
OFF = V(.004, .010, .056)                                         # the player's head sits this far forward of the joint, next to the shape the hair was made on
NEXT = {'Spine': 'Spine1', 'Spine1': 'Spine2', 'Spine2': 'Neck', **{s + a: s + b for s in ('Left', 'Right') for a, b in (('Shoulder', 'Arm'), ('Arm', 'ForeArm'), ('ForeArm', 'Hand'), ('UpLeg', 'Leg'), ('Leg', 'Foot'))}}
def refit(p, bone):
    """Points that belong to `bone`, from the AUTHOR body to the FIT body: joints land on joints, thickness scales by GIRTH."""
    q = p - J[bone]
    if bone in ('Head', 'Jaw'): q = p - J['Head']; return JF['Head'] + FIT['head'] * (q / HEAD + OFF)
    if 'Foot' in bone or 'Toe' in bone: return JF[bone] + q * V(.95, FIT['leg'] / AUTHOR['leg'], 1)
    if 'Hand' in bone: return JF[bone] + q * (FIT['arm'] / AUTHOR['arm'])
    g = GIRTH['leg' if 'Leg' in bone else 'arm' if 'Arm' in bone or 'Shoulder' in bone else 'torso']
    if bone not in NEXT: return JF[bone] + q * V(g, FIT['torso'] / AUTHOR['torso'], g)
    d = J[NEXT[bone]] - J[bone]; t = (q @ d) / (d @ d); return JF[bone] + (q - t[:, None] * d) * g + t[:, None] * (JF[NEXT[bone]] - JF[bone])

# ---- the player's own head: drawn by the game itself (TrainerModel.cs), only measured here so hair, beard and patch fit it ---
from mathutils.bvhtree import BVHTree
_m = json.load(open(os.environ['DCT_PLAYER']))['renderers'][0]; _to = np.array(_m['toRoot']).reshape(4, 4); PB = [b.split('/')[-1] for b in _m['bones']]; _m = _m['mesh']
PP = (np.array(_m['pos']).reshape(-1, 3) @ _to[:3, :3] + _to[3, :3]).astype(np.float32); PU = np.array(_m['uv'], np.float32).reshape(-1, 2); PT = [np.array(list(x)).reshape(-1, 3) for x in _m['subs']]; PJ = np.array(_m['joints']).reshape(-1, 4); PW = np.array(_m['weights'], np.float32).reshape(-1, 4)
RH = V(*REST['Head']['pos']); _t = PT[0]; _t = _t[(PP[_t].mean(1)[:, 1] > RH[1] - .12) & (np.abs(PP[_t].mean(1)[:, 0]) < .15)]
if (np.cross(PP[_t[:, 1]] - PP[_t[:, 0]], PP[_t[:, 2]] - PP[_t[:, 0]]) * (PP[_t].mean(1) - RH - V(0, .08, .05))).sum() < 0: _t = _t[:, ::-1]
BVH = BVHTree.FromPolygons((PP - RH).tolist(), _t.tolist())
def real(q):
    """Signed distance to the player's head and the way out of it; q in metres from the head joint."""
    s = np.asarray(q, np.float32).reshape(-1, 3); d = np.empty(len(s), np.float32); n = np.empty_like(s)
    for i, x in enumerate(s.tolist()): c, nn, _, r = BVH.find_nearest(x); v = V(*x) - V(*c); sg = 1 if v @ V(*nn) >= 0 else -1; d[i] = r * sg; n[i] = v / r * sg if r > 1e-5 else V(*nn)
    return d.reshape(np.shape(q)[:-1]), n.reshape(np.shape(q))
def onhead(p, gap):
    """Moves points of head parts (AUTHOR space) out of the player's head, at least `gap` metres off it."""
    q = (p - J['Head']) / HEAD + OFF
    for _ in range(3): d, n = real(q); q = q + n * np.clip(gap - d, 0, .05)[..., None]
    return J['Head'] + HEAD * (q - OFF)

# ---- noise -----------------------------------------------------------------------------------------------------------
def _hash(i, seed):
    n = (i[..., 0] * 374761393 + i[..., 1] * 668265263 + i[..., 2] * 2147483647 + seed * 1274126177) & 0xffffffff
    n = ((n ^ (n >> 13)) * 1274126177) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffff).astype(np.float32) / 65535.
def noise(p, freq, seed=0):
    q = np.asarray(p, np.float32) * np.asarray(freq, np.float32); i = np.floor(q).astype(np.int64); f = q - i; f = f * f * (3 - 2 * f)
    r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2])
                r = r + w * _hash(i + np.array([dx, dy, dz]), seed)
    return r

# ---- distance shapes ---------------------------------------------------------------------------------------------------
def ell(p, c, r):
    r = V(*r); q = (p - c); k0 = np.linalg.norm(q / r, axis=-1); k1 = np.linalg.norm(q / (r * r), axis=-1)
    return k0 * (k0 - 1) / np.maximum(k1, 1e-6)
def along(p, a, b):
    ab = b - a; return ((p - a) @ ab) / (ab @ ab)
def cone(p, a, b, ra, rb):
    a, b = np.asarray(a, np.float32), np.asarray(b, np.float32)
    t = np.clip(along(p, a, b), 0, 1); return np.linalg.norm(p - (a + t[..., None] * (b - a)), axis=-1) - (ra + (rb - ra) * t)
def box(p, c, h, r=.004, axes=None):
    q = p - c
    if axes is not None: q = q @ np.asarray(axes, np.float32).T
    q = np.abs(q) - (V(*h) - r); return np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0) - r
def su(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b + (a - b) * h - k * h * (1 - h)
def ss(a, b, k): return -su(-a, b, k)                               # a minus b, smooth
def smooth(x, a, b): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ---- meshes ------------------------------------------------------------------------------------------------------------
def B(v): return np.stack([v[:, 0], v[:, 2], v[:, 1]], 1)
def G(v): return B(v)
def make(name, v, faces):
    me = bpy.data.meshes.new(name); me.from_pydata(B(np.asarray(v)).tolist(), [], [tuple(reversed([int(i) for i in f])) for f in faces]); me.update()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); return o
def coords(o):
    a = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('co', a); return G(a.reshape(-1, 3))
def sculpt(name, sdf, lo, hi, vox, tris, cuts=()):
    """sdf(p) on a grid -> mesh of about `tris` triangles, cut along planes (point, normal) so materials change on clean lines."""
    import openvdb as vdb
    lo, hi = V(*lo), V(*hi); n = np.ceil((hi - lo) / vox).astype(int) + 1
    g = np.stack(np.meshgrid(*[lo[i] + np.arange(n[i], dtype=np.float32) * vox for i in range(3)], indexing='ij'), -1)
    d = np.concatenate([sdf(g[i:i + 24]) for i in range(0, n[0], 24)], 0).astype(np.float32)
    grid = vdb.FloatGrid(float(vox * 4)); grid.copyFromArray(np.clip(d, -vox * 4, vox * 4))
    pts, quads = grid.convertToQuads(0.0)
    v = lo + np.asarray(pts, np.float32) * vox
    q = np.asarray(quads)
    # face the triangles outwards (gradient of the field)
    a, b, c = v[q[:, 0]], v[q[:, 1]], v[q[:, 2]]; fn = np.cross(b - a, c - a); e = vox
    m = v[q].mean(1); s = slice(0, len(m), max(1, len(m) // 400)); mm = m[s]
    grad = np.stack([sdf((mm + V(*(e * (k == i) for k in range(3))))[None])[0] - sdf((mm - V(*(e * (k == i) for k in range(3))))[None])[0] for i in range(3)], 1)
    if ((grad * fn[s]).sum(1)).mean() < 0: q = q[:, ::-1]
    o = make(name, v, q.tolist()); m = o.modifiers.new('d', 'DECIMATE'); m.ratio = min(1, tris / (2 * len(q))); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); o.modifiers.clear(); o.data = me
    if cuts:
        import bmesh
        bm = bmesh.new(); bm.from_mesh(me)
        for c, nn in cuts: bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=.0015, plane_co=(c[0], c[2], c[1]), plane_no=(nn[0], nn[2], nn[1]))
        bm.to_mesh(me); bm.free()
    shade(o); return o
def shade(o): o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons)); o.data.update()
# ---- lofted locks (hair, beard, fur) -------------------------------------------------------------------------------------
def bez(P, t):
    P = np.asarray(P, np.float32); n = len(P) - 1; t = np.asarray(t, np.float32)[:, None]
    return sum(math.comb(n, i) * (1 - t) ** (n - i) * t ** i * P[i] for i in range(n + 1))
def lock(P, w, th, out, rings, segs, prof=None, twist=0.):
    """One lock along bezier P: width w, thickness th, flat side facing `out`. Returns verts, faces, (t, angle), length."""
    t = np.linspace(0, 1, rings); c = bez(P, t); return tube(c, [w * x for x in (prof or LOCK)(t)], [th * x for x in (prof or LOCK)(t)], out, segs, twist)
LOCK = lambda t: np.sin(np.clip(t * .82 + .18, 0, 1) * np.pi) ** .6 * (1 - t ** 4 * .6)
def tube(c, wa, wb, out, segs, twist=0., phase=0., closed=False):
    c = np.asarray(c, np.float32); rings = len(c); tg = (np.roll(c, -1, 0) - np.roll(c, 1, 0)) if closed else np.gradient(c, axis=0); tg /= np.linalg.norm(tg, axis=1, keepdims=True) + 1e-9
    out = np.broadcast_to(np.asarray(out, np.float32), c.shape); side = np.cross(tg, out); side /= np.linalg.norm(side, axis=1, keepdims=True) + 1e-9; nrm = np.cross(side, tg); a = np.arange(segs) / segs * 2 * np.pi + phase; t = np.linspace(0, 1, rings); vs, info, f = [], [], []
    for i in range(rings): aa = a + twist * t[i]; vs.append(c[i] + (np.cos(aa) * wa[i])[:, None] * side[i] + (np.sin(aa) * wb[i])[:, None] * nrm[i]); info.append(np.stack([np.full(segs, t[i]), a - phase], 1))
    v = np.concatenate(vs); info = np.concatenate(info)
    for i in range(rings if closed else rings - 1):
        n = (i + 1) % rings
        for k in range(segs): q = (k + 1) % segs; f.append((i * segs + k, i * segs + q, n * segs + q, n * segs + k))
    if not closed: v = np.concatenate([v, c[:1], c[-1:]]); info = np.concatenate([info, [[0, 0], [1, 0]]]); e = rings * segs; f += [x for k in range(segs) for x in ((e, (k + 1) % segs, k), (e + 1, (rings - 1) * segs + k, (rings - 1) * segs + (k + 1) % segs))]
    A = np.array([x[:3] for x in f]); tri = v[A] - v.mean(0); vol = np.einsum('ij,ij->i', tri[:, 0], np.cross(tri[:, 1], tri[:, 2])).sum()
    if vol < 0: f = [tuple(reversed(x)) for x in f]
    return v, f, info, float(np.linalg.norm(np.diff(c, axis=0), axis=1).sum())
def join(name, tubes, uv):
    """Tubes (or one grid) into one object; uv(n, face info (corners x (t, angle)), length) -> corner uvs."""
    V_, F_, U_, off = [], [], [], 0
    for n, (v, f, info, ln) in enumerate(tubes):
        for x in f:
            q = info[list(x)].copy()
            if q[:, 1].max() - q[:, 1].min() > np.pi: q[q[:, 1] < np.pi / 2, 1] += 2 * np.pi
            if len(x) == 3: k = [i for i, y in enumerate(x) if y >= len(v) - 2]; q[k, 1] = np.delete(q[:, 1], k).mean()
            U_.append(uv(n, q, ln)); F_.append(tuple(i + off for i in x))
        V_.append(v); off += len(v)
    o = make(name, np.concatenate(V_), F_); set_uv(o, [u[::-1] for u in U_]); shade(o); return o
def set_uv(o, per_face): l = o.data.uv_layers.new(name='UV') if not o.data.uv_layers else o.data.uv_layers[0]; l.data.foreach_set('uv', np.concatenate(per_face).astype(np.float32).ravel())

# ---- wrapping faces onto patches of the game's own textures ------------------------------------------------------------------
# material -> (texture for previews, tint, metal); patch -> (material, u0, v0, u1, v1, texture pixels)
MATS = dict(skin=('Player.PlayerMaterial_MainTex', (.86, .70, .60)), hair=('Player.PlayerHair_MainTex', (.74, .20, .06)), grey=('Player.PlayerHair_MainTex', (.62, .44, .33)), steel=('ArmorPaddedCuirass.Padded_mat_MainTex', (.52, .52, .54)), padded=('ArmorPaddedCuirass.Padded_mat_MainTex', (1, 1, 1)), iron=('ArmorIronChest.IronArmorChest_mat_MainTex', (.46, .44, .43)), jute=('JuteRed.jutered_mat_MainTex', (.80, .72, .70)), fur=('ArmorWolfChest.SilverArmourChest_mat_MainTex', (.80, .74, .68)), krom=('THSwordKrom.Krom_mat_MainTex', (1, 1, 1)))
PATCH = dict(steel=('steel', .59, .47, .98, .98, 128), leather=('padded', .02, .22, .53, .60, 128), linen=('padded', .59, .03, .98, .41, 128), scales=('iron', .035, .49, .87, .735, 128), strap=('iron', .08, .08, .72, .36, 128), cloth=('jute', .07, .02, .93, .98, 128), fur=('fur', .03, .50, .27, .70, 256), brass=('krom', .72, .73, .97, .96, 64), blade=('krom', .02, .02, .26, .98, 64), dark=('krom', .46, .47, .70, .66, 64), grip=('krom', .41, .02, .61, .33, 64))
def fold(x): x = np.mod(x, 2.); return np.where(x > 1, 2 - x, x)                          # back and forth inside a patch: never leaves it, never a hard seam
def corners(o):
    me = o.data; n = len(me.loops); vi = np.empty(n, np.int32); me.loops.foreach_get('vertex_index', vi); ls = np.empty(len(me.polygons), np.int32); me.polygons.foreach_get('loop_start', ls); lt = np.empty(len(me.polygons), np.int32); me.polygons.foreach_get('loop_total', lt); fi = np.repeat(np.arange(len(ls)), lt); p = coords(o)[vi]; c = np.stack([np.bincount(fi, p[:, k]) for k in range(3)], 1) / lt[:, None]; fn = np.empty(len(ls) * 3, np.float32); me.polygons.foreach_get('normal', fn); return p, fi, c.astype(np.float32), G(fn.reshape(-1, 3))
def wrap(o, pick, frame=None, dens=95):
    """pick(face centres, normals) -> patch name per face. frame=(a, b): wound round that axis; None: box-projected. dens = texture pixels per metre."""
    p, fi, c, n = corners(o); names = np.asarray(pick(c, n) if callable(pick) else [pick] * len(c)); UV = np.zeros((len(p), 2), np.float32); slot = np.zeros(len(c), np.int32); mats = list(MATS)
    if frame is not None:
        a, b = (np.asarray(x, np.float32) for x in frame); ax = (b - a) / np.linalg.norm(b - a); e2 = V(0, 0, 1) - ax * ax[2] if abs(ax[2]) < .9 else V(0, 1, 0); e2 /= np.linalg.norm(e2); e1 = np.cross(ax, e2); q = p - a; x, z = q @ e1, q @ e2; ang = np.arctan2(x, z); cq = c - a; ca = np.arctan2(cq @ e1, cq @ e2)[fi]; ang = ca + (ang - ca + np.pi) % (2 * np.pi) - np.pi; rad = np.linalg.norm(np.stack([cq @ e1, cq @ e2], 1), axis=1).mean(); S_, T_ = ang * rad, q @ ax
    else:
        k = np.abs(n).argmax(1)[fi]; S_ = np.where(k == 0, p[:, 2], p[:, 0]); T_ = np.where(k == 1, p[:, 2], p[:, 1])
    for nm in np.unique(names):
        m, u0, v0, u1, v1, px = PATCH[nm]; s = names[fi] == nm; slot[names == nm] = mats.index(m)
        UV[s, 0] = u0 + (u1 - u0) * fold(S_[s] * dens / ((u1 - u0) * px) + .5); UV[s, 1] = v0 + (v1 - v0) * fold(T_[s] * dens / ((v1 - v0) * px))
    set_uv(o, [UV]); assign(o, slot); return o
def assign(o, slot):
    for m in MATS: o.data.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
    o.data.polygons.foreach_set('material_index', np.broadcast_to(np.asarray(slot, np.int32), (len(o.data.polygons),)).copy()); o.data.update()
def whole(o, m): assign(o, list(MATS).index(m)); return o
