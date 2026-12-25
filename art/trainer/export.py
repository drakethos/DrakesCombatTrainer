"""blender -b -P export.py -- <resource dir> <dir with the game's textures, for the preview only> <preview .blend>
Builds the Trainer, weights him to the bones and writes trainer.bin (gzip: skeleton, body mesh, sword mesh; one submesh per
game material). Then saves a preview of him at rest and mid-swing, posed with the same maths the game uses."""
import bpy, sys, os, glob, struct, gzip, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *; import weights, parts
out, texdir, preview = sys.argv[sys.argv.index('--') + 1:][:3]; os.makedirs(out, exist_ok=True); bpy.ops.wm.read_factory_settings(use_empty=True); MN = list(MATS)
OBJ = parts.build()
for o, r_ in OBJ: o['rule'] = r_; print(f'  {o.name:14s} {sum(len(p.vertices) - 2 for p in o.data.polygons):5d} tris')
BONES = [b for b in REST if not b.endswith('attach') and not b.endswith('Attach')]
def mesh(objs):
    P, Nn, U, I, BI, BW, MI, off = [], [], [], [], [], [], [], 0
    for o in objs:
        me = o.data; me.calc_loop_triangles(); nl = len(me.loops); vi = np.empty(nl, np.int32); me.loops.foreach_get('vertex_index', vi); uv = np.empty(nl * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2); nr = np.empty(nl * 3, np.float32); me.corner_normals.foreach_get('vector', nr); nr = G(nr.reshape(-1, 3)); mt = np.empty(len(me.loop_triangles), np.int32); me.loop_triangles.foreach_get('material_index', mt); p = coords(o)
        key = np.concatenate([vi[:, None], np.round(uv * 65535).astype(np.int32), np.round(nr * 50).astype(np.int32)], 1); _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.ravel(); t = np.empty(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get('loops', t); t = inv[t].reshape(-1, 3)[:, ::-1]
        if o['rule'] == 'sword': bi, bw = np.zeros((len(p), 4), int), np.tile([1., 0, 0, 0], (len(p), 1))
        else: bi, bw = weights.top4(weights.rule(o['rule'], p), BONES)
        if o['rule'] != 'sword':
            if o['rule'].startswith('Head') and o.name not in ('patch', 'rim', 'beardrings'): p = onhead(p, .007 if o.name == 'cap' else .004)
            p = sum(bw[:, k:k + 1] * np.stack([refit(p, b) for b in BONES], 1)[np.arange(len(p)), bi[:, k]] for k in range(4)).astype(np.float32)
        sel = vi[first]; P.append(p[sel]); Nn.append(nr[first]); U.append(uv[first]); I.append(t + off); BI.append(bi[sel]); BW.append(bw[sel]); off += len(sel); MI.append(mt)
    return [np.concatenate(x) for x in (P, Nn, U, I, BI, BW, MI)]
def wstr(s): b = s.encode(); return struct.pack('<B', len(b)) + b
def wmesh(M):
    P, Nn, U, I, BI, BW, MI = M; assert len(P) < 65536; w = np.round(BW * 255).astype(int); w[:, 0] += 255 - w.sum(1)
    return struct.pack('<ii', len(P), len(set(MI))) + P.astype('<f4').tobytes() + Nn.astype('<f4').tobytes() + U.astype('<f4').tobytes() + BI.astype('u1').tobytes() + w.astype('u1').tobytes() + b''.join(wstr(MN[m]) + struct.pack('<i', int((MI == m).sum())) + I[MI == m].astype('<u2').tobytes() for m in sorted(set(MI)))
body = mesh([o for o, r_ in OBJ if r_ != 'sword']); sword = mesh([o for o, r_ in OBJ if r_ == 'sword'])
ALL = list(REST); order = BONES + [b for b in ALL if b not in BONES]; blob = b'DCTM' + struct.pack('<ii', len(order), len(BONES))
for b in order: r = REST[b]; blob += wstr(b) + wstr(r['parent'] if r['parent'] in REST else '') + struct.pack('<3f', *JF[b]) + struct.pack('<9f', *np.array(r['axes']).ravel())
blob += wmesh(body) + wmesh(sword); g = gzip.compress(blob, 9, mtime=0); open(os.path.join(out, 'trainer.bin'), 'wb').write(g); print('BODY verts', len(body[0]), 'tris', len(body[3]), '| SWORD verts', len(sword[0]), 'tris', len(sword[3]), '| bin', len(g) // 1024, 'KB')
# ---- weight check: a mid-swing crouch, posed with the same maths the game uses ------------------------------------------------
from mathutils import Matrix, Vector
def rot(ax, deg): return np.array(Matrix.Rotation(math.radians(deg), 3, Vector(ax)), np.float32)
POSE = {'Hips': rot((1, 0, 0), 12), 'Spine1': rot((0, 1, 0), 25), 'Spine2': rot((1, 0, 0), 10), 'Head': rot((0, 1, 0), -25), 'RightArm': rot((0, 1, 0), -70) @ rot((0, 0, 1), 28), 'RightForeArm': rot((0, 1, 0), -55), 'LeftArm': rot((0, 0, 1), -38) @ rot((1, 0, 0), -45), 'LeftForeArm': rot((1, 0, 0), -60), 'RightUpLeg': rot((1, 0, 0), -55), 'RightLeg': rot((1, 0, 0), 62), 'LeftUpLeg': rot((1, 0, 0), 22), 'LeftLeg': rot((1, 0, 0), 30)}
for s in ('Left', 'Right'):
    for f in ('Index', 'Middle', 'Ring', 'Pinky'):
        for k in (1, 2, 3): POSE[f'{s}Hand{f}{k}'] = rot((0, 0, 1), -48 if s == 'Right' else 48)
W = {}
def world(b):
    if b in W: return W[b]
    par = REST[b]['parent']; R = POSE.get(b, np.eye(3, dtype=np.float32))
    if par in REST: pr, pp = world(par); W[b] = (pr @ R, pp + pr @ (JF[b] - JF[par]))
    else: W[b] = (R, JF[b] + V(0, -.10, 0))
    return W[b]
P, _, U, I, BI, BW, MI = body; q = np.zeros_like(P)
for k in range(4):
    for i, b in enumerate(BONES):
        s = BI[:, k] == i
        if s.any(): R, t = world(b); q[s] += BW[s, k:k + 1] * ((P[s] - JF[b]) @ R.T + t)
bpy.ops.wm.read_factory_settings(use_empty=True)
def tex(o, uvs, tris, mi):
    set_uv(o, [uvs[tris[:, ::-1].ravel()]]); shade(o)
    for m, (f, tint) in MATS.items():
        b = bpy.data.materials.get(m) or bpy.data.materials.new(m)
        if not b.use_nodes or not any(n.type == 'TEX_IMAGE' for n in b.node_tree.nodes):
            b.use_nodes = True; nt = b.node_tree; bs = nt.nodes['Principled BSDF']; t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(texdir, f + '.png')); t.image.alpha_mode = 'NONE'; t.interpolation = 'Closest'; x = nt.nodes.new('ShaderNodeVectorMath'); x.operation = 'MULTIPLY'; x.inputs[1].default_value = tint; nt.links.new(t.outputs[0], x.inputs[0]); nt.links.new(x.outputs[0], bs.inputs['Base Color']); bs.inputs['Roughness'].default_value = .75
        o.data.materials.append(b)
    o.data.polygons.foreach_set('material_index', mi.astype(np.int32))
R, t = world('RightHand'); aR = np.array([[.6401, -.7683, -.0208], [.7660, .6398, -.0622], [.0611, .0239, .9978]], np.float32); hp = t + R @ (JF['RightHand_Attach'] - JF['RightHand'])
for nm, off, X in (('rest', -1.0, P), ('posed', .75, q)): o = make(nm + '_final', X + V(off, 0, 0), I.tolist()); tex(o, U, I, MI)
# the player's own head on his neck, the way TrainerModel.cs draws it: everything below the shoulders folded away inside the chest
def player(posed):
    out = np.zeros_like(PP)
    for k in range(4):
        for i, b in enumerate(PB):
            s = PJ[:, k] == i
            if not s.any(): continue
            hd = b in ('Head', 'Jaw'); keep = hd or b in ('Neck', 'Spine2', 'LeftShoulder', 'RightShoulder'); f = FIT['head'] if hd or b == 'Neck' else .85 if keep else 0.; a = b if keep else 'Spine2'; R, t = world(a) if posed else (np.eye(3), JF[a])
            out[s] += PW[s, k:k + 1] * (((PP[s] - V(*REST[b]['pos'])) * f) @ R.T + t)
    return out
for off, ps in ((-1.0, 0), (.75, 1)): T_ = np.concatenate(PT); o = make('player_head', player(ps) + V(off, 0, 0), T_.tolist()); tex(o, PU, T_, np.repeat([MN.index('skin'), MN.index('hair')], [len(x) for x in PT])); o.data.materials
print('height', max(P[:, 1].max(), player(0)[:, 1].max()), 'player', PP[:, 1].max())
o = make('sword_final', (sword[0] @ aR) @ R.T + hp + V(.75, 0, 0), sword[3].tolist()); tex(o, sword[2], sword[3], sword[6]); bpy.ops.wm.save_as_mainfile(filepath=preview)
