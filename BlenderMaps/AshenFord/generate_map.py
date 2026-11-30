# Генератор оригинальной карты "Ashen Ford" (Пепельный брод) для Blender 5.x
# Запуск:  blender -b --python generate_map.py
# Результат: AshenFord.blend, textures/*.png, heightmap_257.raw, map_data.json, renders/*.png
import bpy, bmesh, math, json, os
import numpy as np
from mathutils import Vector, Matrix

OUT = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(OUT, "textures"); os.makedirs(TEX, exist_ok=True)
REN = os.path.join(OUT, "renders"); os.makedirs(REN, exist_ok=True)

L = 253.0          # размер карты, м
N = 257            # сетка высот (2^n+1, как у Unity Terrain)
WL = -0.6          # уровень воды
BASE_H = 2.5       # высота плато баз
BASES = [np.array([38.0, 38.0]), np.array([L - 38.0, L - 38.0])]
CENTER = np.array([L / 2, L / 2])

def mirror(p): return np.array([L - p[0], L - p[1]])
def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ---------------- аналитический шум (считается в любой точке) ----------------
def fbm(X, Y, seed, wl, octaves):
    rng = np.random.default_rng(seed); out = np.zeros_like(X); amp = 1.0; tot = 0.0
    for o in range(octaves):
        w = wl / (2 ** o)
        for _ in range(4):
            a = rng.uniform(0, 2 * np.pi); ph = rng.uniform(0, 2 * np.pi)
            k = 2 * np.pi / w
            out += amp * np.sin(k * np.cos(a) * X + k * np.sin(a) * Y + ph)
        tot += amp * 4 * 0.5; amp *= 0.5
    return out / tot
def sym(f, X, Y, *a):   # центральная симметрия для честной карты 1x1
    return 0.5 * (f(X, Y, *a) + f(L - X, L - Y, *a))

# ---------------- река ----------------
M = 900
s_arr = np.linspace(0, 1, M)
off = 22 * np.sin(2 * np.pi * s_arr) + 6 * np.sin(4 * np.pi * s_arr)
nrm = np.array([1, 1]) / np.sqrt(2)
RIV = np.stack([253 * s_arr, 253 - 253 * s_arr], 1) + off[:, None] * nrm
FORDS = [0.25, 0.75]
def river_dist(X, Y):
    P = np.stack([X.ravel(), Y.ravel()], 1).astype(np.float32)
    R = RIV.astype(np.float32); d = np.empty(len(P), np.float32); idx = np.empty(len(P), np.int32)
    for i in range(0, len(P), 2048):
        D = ((P[i:i + 2048, None, :] - R[None]) ** 2).sum(-1)
        idx[i:i + 2048] = D.argmin(1); d[i:i + 2048] = np.sqrt(D.min(1))
    return d.reshape(X.shape), s_arr[idx].reshape(X.shape)
def river_params(s):
    f = sum(np.exp(-((s - sf) / 0.022) ** 2) for sf in FORDS)
    return 8 + 2 * f, -2.2 + 1.35 * f, 7 + 7 * f, f   # полуширина, дно, ширина берега, "брод"
def river_point(s):
    i = int(round(s * (M - 1))); q = RIV[i]
    t = RIV[min(i + 1, M - 1)] - RIV[max(i - 1, 0)]; t /= np.linalg.norm(t)
    n = np.array([-t[1], t[0]])
    if n @ np.array([1, 1]) > 0: n = -n            # n смотрит на юго-запад (сторона игрока 1)
    return q, t, n
def river_pt_dist(p):
    d = np.sqrt(((RIV - p) ** 2).sum(1)); i = d.argmin(); return d[i], s_arr[i]

# ---------------- отрезки: хребты и дороги ----------------
def seg_dist(X, Y, a, b):
    a = np.asarray(a, float); b = np.asarray(b, float); ab = b - a
    t = np.clip(((X - a[0]) * ab[0] + (Y - a[1]) * ab[1]) / (ab @ ab), 0, 1)
    return np.hypot(X - (a[0] + t * ab[0]), Y - (a[1] + t * ab[1]))
def poly_dist(X, Y, poly):
    return np.min([seg_dist(X, Y, poly[i], poly[i + 1]) for i in range(len(poly) - 1)], 0)

RIDGES_SW = [((64, 108), (81, 91)), ((91, 81), (108, 64))]   # проход ~8 м между ними
RIDGES = RIDGES_SW + [(tuple(mirror(np.array(a))), tuple(mirror(np.array(b)))) for a, b in RIDGES_SW]

qB, tB, nB = river_point(0.5)
w0, _, bank0, _ = river_params(0.5)
BR_HALF = w0 + bank0 + 1          # половина длины пролёта моста
br_sw = qB + nB * (BR_HALF + 5); br_ne = qB - nB * (BR_HALF + 5)
fords_bank = []
for sf in FORDS:
    q, t, n = river_point(sf); w, _, bk, _ = river_params(sf)
    fords_bank.append(q + n * (w + bk + 3))
GAP = np.array([86.0, 86.0])
ROADS_SW = [[BASES[0], GAP, br_sw], [BASES[0], fords_bank[1]], [BASES[0], fords_bank[0]]]
ROADS = ROADS_SW + [[mirror(p) for p in r] for r in ROADS_SW]
CAPTURE_SW = [0.5 * (BASES[0] + fords_bank[1]), 0.5 * (BASES[0] + fords_bank[0])]
CAPTURE = CAPTURE_SW + [mirror(p) for p in CAPTURE_SW]

def ramp_dirs(base):
    return [math.atan2(*(r[1] - r[0])[::-1]) for r in ROADS if np.allclose(r[0], base)]

# ---------------- размещение лесов и ям (с проверками) ----------------
FOREST_SIZES = [(22, 14), (24, 10), (19, 11), (16, 11), (12, 8), (9, 7)]     # полуоси эллипса
PIT_SPECS = [(28, 0.8), (24, 0.6), (32, 0.95), (14, 0.9), (26, 1.6), (30, 0.3)]  # диаметр, глубина

def place(seed):
    rng = np.random.default_rng(seed); feats = []
    def ok(p, R):
        if not (R + 2 < p[0] < L - R - 2 and R + 2 < p[1] < L - R - 2): return False
        dr, s = river_pt_dist(p)
        if dr < R + 16: return False
        q, _, n = river_point(s)
        if (p - q) @ n < 0: return False                      # только юго-западный берег
        if min(np.linalg.norm(p - b) for b in BASES) < R + 36: return False
        Xp, Yp = np.array([p[0]]), np.array([p[1]])
        if min(poly_dist(Xp, Yp, r)[0] for r in ROADS) < R + 3: return False
        if min(seg_dist(Xp, Yp, a, b)[0] for a, b in RIDGES) < R + 6: return False
        if min(np.linalg.norm(p - c) for c in CAPTURE) < R + 10: return False
        for f in feats:
            for fp in (f["p"], mirror(f["p"])):
                if np.linalg.norm(p - fp) < R + f["R"] + 3: return False
        if np.linalg.norm(p - mirror(p)) < 2 * R + 5: return False
        return True
    items = [("forest", s) for s in FOREST_SIZES] + [("pit", s) for s in PIT_SPECS]
    items.sort(key=lambda it: -(it[1][0] if it[0] == "forest" else it[1][0] / 2))
    for kind, spec in items:
        R = (spec[0] + spec[1]) / 2 + 2 if kind == "forest" else spec[0] / 2
        for _ in range(4000):
            p = rng.uniform(0, L, 2)
            if ok(p, R):
                feats.append({"kind": kind, "spec": spec, "p": p, "R": R, "ang": rng.uniform(0, 180)}); break
        else:
            print("  seed", seed, "failed on", kind, spec); return None
    return feats
for seed in range(1, 200):
    FEATS = place(seed)
    if FEATS: print("placement seed", seed); break
assert FEATS, "не удалось разместить объекты"
FORESTS, PITS = [], []
for f in FEATS:
    for k, p in enumerate((f["p"], mirror(f["p"]))):
        d = dict(f, p=p, ang=f["ang"] + 180 * k)
        (FORESTS if f["kind"] == "forest" else PITS).append(d)

# ---------------- рельеф ----------------
def terrain(X, Y):
    h = sym(fbm, X, Y, 1, 90, 4) * 0.6 + sym(fbm, X, Y, 2, 25, 3) * 0.25
    h *= smoothstep(14, 32, np.hypot(X - CENTER[0], Y - CENTER[1]))      # ровно у моста
    ridge_m = np.zeros_like(X)
    for a, b in RIDGES:
        ds = seg_dist(X, Y, a, b)
        r = (5.5 * (0.65 + 0.35 * sym(fbm, X, Y, 3, 9, 2))) * (1 - smoothstep(1.5, 7, ds))
        h += r; ridge_m = np.maximum(ridge_m, 1 - smoothstep(2, 7.5, ds))
    plat_m = np.zeros_like(X)
    for b in BASES:
        r = np.hypot(X - b[0], Y - b[1]); ang = np.arctan2(Y - b[1], X - b[0])
        ramp = np.zeros_like(X)
        for a in ramp_dirs(b):
            da = np.abs((ang - a + np.pi) % (2 * np.pi) - np.pi)
            ramp = np.maximum(ramp, 1 - smoothstep(np.radians(7), np.radians(13), da))
        ew = 3 + 15 * ramp
        p = 1 - smoothstep(28, 28 + ew, r)
        h = h * (1 - p) + BASE_H * p; plat_m = np.maximum(plat_m, p)
    pit_m = np.zeros_like(X)
    for pt in PITS:
        R = pt["R"]; depth = pt["spec"][1]
        r = np.hypot(X - pt["p"][0], Y - pt["p"][1])
        inner = 1 - smoothstep(0.45 * R, R, r)
        h += -depth * inner + 0.15 * np.exp(-((r - 1.05 * R) / 1.8) ** 2)
        pit_m = np.maximum(pit_m, inner)
    d, s = river_dist(X, Y)
    w, bed, bank, ford = river_params(s)
    bed = bed + 0.15 * sym(fbm, X, Y, 4, 12, 2)
    t = smoothstep(w, w + bank, d)
    h = np.where(d < w + bank, bed + (h - bed) * t, h)
    droad = np.min([poly_dist(X, Y, r) for r in ROADS], 0)
    return dict(h=h, d=d, s=s, w=w, bank=bank, droad=droad, ridge=ridge_m, plat=plat_m, pit=pit_m)

xs = np.linspace(0, L, N); X, Y = np.meshgrid(xs, xs)
T = terrain(X, Y); H = T["h"]
def h_at(x, y):
    fx = np.clip(x / L * (N - 1), 0, N - 1.001); fy = np.clip(y / L * (N - 1), 0, N - 1.001)
    i, j = int(fx), int(fy); u, v = fx - i, fy - j
    return float(H[j, i] * (1 - u) * (1 - v) + H[j, i + 1] * u * (1 - v) + H[j + 1, i] * (1 - u) * v + H[j + 1, i + 1] * u * v)

# ---------------- текстуры 1k (бесшовные, процедурные) ----------------
def tile_noise(n, beta, seed):
    rng = np.random.default_rng(seed); F = np.fft.fft2(rng.standard_normal((n, n)))
    k = np.fft.fftfreq(n); K = np.sqrt(k[None] ** 2 + k[:, None] ** 2); K[0, 0] = 1
    z = np.real(np.fft.ifft2(F / K ** beta)); return (z - z.min()) / (z.max() - z.min())
def lerp3(a, b, t): return np.array(a)[None, None] * (1 - t[..., None]) + np.array(b)[None, None] * t[..., None]
def save_img(name, rgb, alpha=None, noncolor=False):
    n = rgb.shape[0]; img = bpy.data.images.new(name, n, n, alpha=True)
    a = np.ones((n, n, 1)) if alpha is None else alpha[..., None]
    img.pixels.foreach_set(np.concatenate([np.clip(rgb, 0, 1), a], -1).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save()
    if noncolor: img.colorspace_settings.name = "Non-Color"
    return img
S = 1024
n1, n2, n3 = tile_noise(S, 1.4, 11), tile_noise(S, 0.9, 12), tile_noise(S, 0.5, 13)
grass = lerp3((0.20, 0.18, 0.10), (0.36, 0.33, 0.19), n1 * 0.7 + n2 * 0.3)
grass = lerp3((0, 0, 0), (1, 1, 1), np.ones((S, S))) * grass * (0.85 + 0.3 * n3[..., None])
dirt = lerp3((0.24, 0.17, 0.11), (0.40, 0.30, 0.20), n2 * 0.6 + tile_noise(S, 1.6, 14) * 0.4)
peb = (tile_noise(S, 0.3, 15) > 0.78).astype(float)
dirt = dirt * (1 - 0.35 * peb[..., None]) + 0.12 * peb[..., None]
rn = tile_noise(S, 1.2, 16); crack = 1 - smoothstep(0.0, 0.03, np.abs(tile_noise(S, 1.0, 17) - 0.5))
rock = lerp3((0.28, 0.27, 0.26), (0.50, 0.48, 0.45), rn * 0.7 + n3 * 0.3) * (1 - 0.55 * crack[..., None])
mud = lerp3((0.11, 0.09, 0.07), (0.24, 0.19, 0.14), tile_noise(S, 1.3, 18) * 0.8 + n3 * 0.2)
IMG = {k: save_img(k, v) for k, v in [("tex_scorched_grass", grass), ("tex_dirt", dirt), ("tex_rock", rock), ("tex_mud", mud)]}

# сплат-карта 1k: R трава, G земля, B камень, A грязь
xs2 = (np.arange(S) + 0.5) / S * L; X2, Y2 = np.meshgrid(xs2, xs2)
T2 = terrain(X2, Y2); h2 = T2["h"]
gy, gx = np.gradient(h2, L / S); slope = np.hypot(gx, gy)
pn = sym(fbm, X2, Y2, 7, 30, 3)
w_rock = np.clip(smoothstep(0.45, 0.85, slope) + 0.6 * T2["ridge"], 0, 1)
w_mud = np.clip((1 - smoothstep(T2["w"] + 1, T2["w"] + T2["bank"] + 2, T2["d"])) + 0.7 * T2["pit"], 0, 1)
w_dirt = np.clip(smoothstep(0.15, 0.55, pn) * 0.8 + (1 - smoothstep(1.8, 4.5, T2["droad"])) + 0.45 * T2["plat"], 0, 1)
w_dirt *= 1 - w_mud; w_rock *= 1 - 0.7 * w_mud
w_grass = np.clip(1 - w_dirt - w_rock - w_mud, 0.0, 1)
Wt = np.stack([w_grass, w_dirt, w_rock, w_mud], -1); Wt /= Wt.sum(-1, keepdims=True)
splat = save_img("splat_RGBA_grass_dirt_rock_mud", Wt[..., :3], Wt[..., 3], noncolor=True)
splat.alpha_mode = "CHANNEL_PACKED"

# ---------------- сцена ----------------
bpy.ops.wm.read_factory_settings(use_empty=True)
for k in list(IMG): IMG[k] = bpy.data.images.load(os.path.join(TEX, k + ".png"))
splat = bpy.data.images.load(os.path.join(TEX, "splat_RGBA_grass_dirt_rock_mud.png"))
splat.colorspace_settings.name = "Non-Color"; splat.alpha_mode = "CHANNEL_PACKED"
sc = bpy.context.scene; sc.unit_settings.system = "METRIC"
def coll(name, parent=None):
    c = bpy.data.collections.new(name); (parent or sc.collection).children.link(c); return c
C_T, C_W, C_B = coll("Terrain"), coll("Water"), coll("Bridge")
C_F, C_R, C_RU, C_MK = coll("Trees"), coll("Rocks"), coll("Ruins"), coll("Markers")
C_TRG = coll("Triggers"); C_TF, C_TR, C_TP = coll("TRG_Forest", C_TRG), coll("TRG_River", C_TRG), coll("TRG_Pits", C_TRG)
C_LIB = coll("_AssetLibrary"); C_LIB.hide_render = True
def link(o, c): c.objects.link(o); return o

def principled(name, color, rough=0.9, alpha=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1); b.inputs["Roughness"].default_value = rough
    if alpha < 1:
        b.inputs["Alpha"].default_value = alpha
        try: m.surface_render_method = "BLENDED"
        except Exception: m.blend_method = "BLEND"
    m.diffuse_color = (*color, alpha); return m
def tex_material(name, img, scale, tint=(1, 1, 1)):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (scale, scale, scale)
    ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = img; ti.projection = "BOX"; ti.projection_blend = 0.3
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1
    mx.inputs[7].default_value = (*tint, 1)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], ti.inputs["Vector"])
    nt.links.new(ti.outputs["Color"], mx.inputs[6]); nt.links.new(mx.outputs[2], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.92; return m

# --- материал земли: 4 слоя по сплат-карте, тайлинг 8 м
mt = bpy.data.materials.new("M_Terrain"); mt.use_nodes = True; nt = mt.node_tree; bsdf = nt.nodes["Principled BSDF"]
bsdf.inputs["Roughness"].default_value = 0.95
uv = nt.nodes.new("ShaderNodeUVMap"); mpn = nt.nodes.new("ShaderNodeMapping")
mpn.inputs["Scale"].default_value = (L / 8, L / 8, 1); nt.links.new(uv.outputs["UV"], mpn.inputs["Vector"])
sp = nt.nodes.new("ShaderNodeTexImage"); sp.image = splat; sp.interpolation = "Linear"; nt.links.new(uv.outputs["UV"], sp.inputs["Vector"])
sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(sp.outputs["Color"], sep.inputs["Color"])
weights = [sep.outputs[0], sep.outputs[1], sep.outputs[2], sp.outputs["Alpha"]]
acc = None
for img_key, wout in zip(["tex_scorched_grass", "tex_dirt", "tex_rock", "tex_mud"], weights):
    ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = IMG[img_key]; nt.links.new(mpn.outputs["Vector"], ti.inputs["Vector"])
    vm = nt.nodes.new("ShaderNodeVectorMath"); vm.operation = "MULTIPLY_ADD"
    nt.links.new(ti.outputs["Color"], vm.inputs[0]); nt.links.new(wout, vm.inputs[1])
    if acc is None: vm.inputs[2].default_value = (0, 0, 0)
    else: nt.links.new(acc, vm.inputs[2])
    acc = vm.outputs["Vector"]
nt.links.new(acc, bsdf.inputs["Base Color"])

# --- меш рельефа
me = bpy.data.meshes.new("Terrain")
co = np.stack([X.ravel(), Y.ravel(), H.ravel()], 1).astype(np.float32)
me.vertices.add(N * N); me.vertices.foreach_set("co", co.ravel())
ii, jj = np.meshgrid(np.arange(N - 1), np.arange(N - 1)); a = (jj * N + ii).ravel()
quads = np.stack([a, a + 1, a + N + 1, a + N], 1)
me.loops.add(quads.size); me.loops.foreach_set("vertex_index", quads.ravel().astype(np.int32))
me.polygons.add(len(quads)); me.polygons.foreach_set("loop_start", np.arange(0, quads.size, 4, dtype=np.int32))
me.update(); me.validate()
uvl = me.uv_layers.new(name="UVMap"); vi = quads.ravel()
uvl.data.foreach_set("uv", np.stack([X.ravel()[vi] / L, Y.ravel()[vi] / L], 1).astype(np.float32).ravel())
me.polygons.foreach_set("use_smooth", np.ones(len(quads), bool)); me.materials.append(mt)
terrain_obj = link(bpy.data.objects.new("Terrain", me), C_T)

# --- вода (лента по руслу)
def ribbon(name, half_fn, z, step=1):
    bm = bmesh.new(); prev = None
    for i in range(0, M, step):
        q, t, n = river_point(s_arr[i]); w, _, bk, _ = river_params(s_arr[i]); hw = half_fn(w, bk)
        v1 = bm.verts.new((*np.clip(q + n * hw, 0, L), z)); v2 = bm.verts.new((*np.clip(q - n * hw, 0, L), z))
        if prev: bm.faces.new((prev[0], prev[1], v2, v1))
        prev = (v1, v2)
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free(); return m
wm = ribbon("Water", lambda w, bk: w + bk, WL, 3)
wm.materials.append(principled("M_Water", (0.10, 0.13, 0.10), 0.05, 0.7))
link(bpy.data.objects.new("Water", wm), C_W)

# --- примитивы
def box_mesh(name, sx, sy, sz, mat):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free(); m.materials.append(mat); return m
def place_obj(name, mesh, loc, rot_z=0.0, scale=1.0, c=None, rot=None):
    o = bpy.data.objects.new(name, mesh); o.location = loc
    o.rotation_euler = rot if rot else (0, 0, rot_z); o.scale = (scale,) * 3 if np.isscalar(scale) else scale
    return link(o, c)

M_STONE = tex_material("M_Stone", IMG["tex_rock"], 0.5, (0.9, 0.85, 0.8))
M_ROCK = tex_material("M_Rock", IMG["tex_rock"], 0.35)

# --- мост
ax = math.atan2(nB[1], nB[0])
deck_len = 2 * BR_HALF
place_obj("Bridge_Deck", box_mesh("Bridge_Deck", deck_len, 9, 0.6, M_STONE), (*qB, 0.15), ax, c=C_B)
for sgn in (1, -1):
    place_obj(f"Bridge_Rail_{'A' if sgn > 0 else 'B'}", box_mesh("Rail", deck_len, 0.5, 0.9, M_STONE), (*(qB + sgn * 4.5 * np.array([-nB[1], nB[0]])), 0.9), ax, c=C_B)
    place_obj(f"Bridge_Pier_{'A' if sgn > 0 else 'B'}", box_mesh("Pier", 2.5, 7, 3.0, M_STONE), (*(qB + sgn * 5.5 * nB), -1.4), ax, c=C_B)
    end = qB + sgn * nB * BR_HALF; gz = h_at(*(qB + sgn * nB * (BR_HALF + 5)))
    bm = bmesh.new()
    p0, p1 = end, qB + sgn * nB * (BR_HALF + 5); side = 4.5 * np.array([-nB[1], nB[0]])
    vs = [bm.verts.new((*(p0 + side), 0.45)), bm.verts.new((*(p0 - side), 0.45)),
          bm.verts.new((*(p1 - side), gz)), bm.verts.new((*(p1 + side), gz)),
          bm.verts.new((*(p0 + side), gz - 1.0)), bm.verts.new((*(p0 - side), gz - 1.0)),
          bm.verts.new((*(p1 - side), gz - 1.0)), bm.verts.new((*(p1 + side), gz - 1.0))]
    for f in [(0, 1, 2, 3), (7, 6, 5, 4), (0, 3, 7, 4), (1, 5, 6, 2), (0, 4, 5, 1), (3, 2, 6, 7)]:
        bm.faces.new([vs[k] for k in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    rm = bpy.data.meshes.new("Ramp"); bm.to_mesh(rm); bm.free(); rm.materials.append(M_STONE)
    link(bpy.data.objects.new(f"Bridge_Ramp_{'A' if sgn > 0 else 'B'}", rm), C_B)

# --- библиотека моделей: деревья, камни, руины
M_BARK = principled("M_Bark", (0.16, 0.11, 0.08)); M_BURNT = principled("M_Burnt", (0.07, 0.06, 0.05))
M_NEEDLE = principled("M_Needles", (0.17, 0.19, 0.10)); M_BUSH = principled("M_Bush", (0.22, 0.20, 0.11))
def mesh_from_parts(name, parts, mats):
    bm = bmesh.new()
    for fn, mi in parts:
        new = fn(bm)
        for f in {f for v in new for f in v.link_faces}: f.material_index = mi
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    for mt_ in mats: m.materials.append(mt_)
    return m
def cone(r1, r2, h, z, seg=7, tilt=None):
    def f(bm):
        r = bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=h)
        vs = r["verts"]; bmesh.ops.translate(bm, vec=(0, 0, h / 2), verts=vs)
        if tilt: bmesh.ops.rotate(bm, verts=vs, cent=(0, 0, 0), matrix=Matrix.Rotation(tilt[0], 3, "X") @ Matrix.Rotation(tilt[1], 3, "Z").transposed())
        bmesh.ops.translate(bm, vec=(0, 0, z), verts=vs); return vs
    return f
TREES = [
    mesh_from_parts("Tree_Dead", [(cone(0.28, 0.07, 5.5, 0), 0), (cone(0.09, 0.02, 2.2, 2.6, 5, (0.9, 0.3)), 0),
                                  (cone(0.08, 0.02, 1.8, 3.4, 5, (-0.8, 1.9)), 0), (cone(0.07, 0.02, 1.5, 1.8, 5, (1.0, 3.6)), 0)], [M_BURNT]),
    mesh_from_parts("Tree_Pine", [(cone(0.22, 0.12, 2.2, 0), 0), (cone(1.9, 0.0, 2.6, 1.6), 1), (cone(1.5, 0.0, 2.3, 2.9), 1), (cone(1.0, 0.0, 2.0, 4.0), 1)], [M_BARK, M_NEEDLE]),
    mesh_from_parts("Tree_HalfBurnt", [(cone(0.25, 0.12, 2.0, 0), 0), (cone(1.6, 0.0, 2.4, 1.5), 1), (cone(0.9, 0.0, 2.2, 3.0), 2)], [M_BARK, M_NEEDLE, M_BURNT]),
]
def bush(bm):
    r = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0); vs = r["verts"]
    bmesh.ops.scale(bm, vec=(1.3, 1.1, 0.7), verts=vs); bmesh.ops.translate(bm, vec=(0, 0, 0.4), verts=vs); return vs
TREES.append(mesh_from_parts("Bush", [(bush, 0)], [M_BUSH]))
rng = np.random.default_rng(42)
ROCKS = []
for k in range(4):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    for v in bm.verts:
        v.co *= 0.75 + 0.5 * rng.random(); v.co.z *= 0.6
    m = bpy.data.meshes.new(f"Rock_{k}"); bm.to_mesh(m); bm.free(); m.materials.append(M_ROCK); ROCKS.append(m)
for m in TREES + ROCKS:   # образцы в скрытой коллекции
    o = link(bpy.data.objects.new("LIB_" + m.name, m), C_LIB); o.location = (-30, 0, 0)
C_LIB.hide_viewport = True

def poisson_in_ellipse(c, a, b, ang, spacing, rr):
    pts = []; ca, sa = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    for _ in range(int(a * b * 2.5)):
        u, v = rr.uniform(-a, a), rr.uniform(-b, b)
        if (u / a) ** 2 + (v / b) ** 2 > 1: continue
        p = c + np.array([u * ca - v * sa, u * sa + v * ca])
        if all(np.linalg.norm(p - q) >= spacing for q in pts): pts.append(p)
    return pts

summary = {"forests": [], "pits": []}
def prism(name, poly, z0, z1, c, color):
    bm = bmesh.new(); bot = [bm.verts.new((x, y, z0)) for x, y in poly]; top = [bm.verts.new((x, y, z1)) for x, y in poly]
    bm.faces.new(bot[::-1]); bm.faces.new(top); n = len(poly)
    for i in range(n): bm.faces.new((bot[i], bot[(i + 1) % n], top[(i + 1) % n], top[i]))
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    mat = bpy.data.materials.get("M_TRG_" + c.name) or principled("M_TRG_" + c.name, color, 0.5, 0.35)
    m.materials.append(mat)
    o = link(bpy.data.objects.new(name, m), c); o.display_type = "WIRE"; o.color = (*color, 1); o.hide_render = True
    return o

# --- леса + триггеры (только если площадь массива > 24x24 = 576 м²)
for i, f in enumerate(FORESTS, 1):
    a, b = f["spec"]; area = math.pi * a * b; c = f["p"]
    pts = poisson_in_ellipse(c, a, b, f["ang"], 3.4, rng)
    for k, p in enumerate(pts):
        r = rng.random(); mesh = TREES[1] if r < 0.45 else TREES[2] if r < 0.7 else TREES[0] if r < 0.9 else TREES[3]
        place_obj(f"Tree_F{i:02d}_{k:03d}", mesh, (*p, h_at(*p) - 0.05), rng.uniform(0, 6.28), rng.uniform(0.8, 1.3), C_F)
    trig = area > 576.0
    if trig:
        ca, sa = math.cos(math.radians(f["ang"])), math.sin(math.radians(f["ang"]))
        poly = [(c[0] + (a + 1) * math.cos(t) * ca - (b + 1) * math.sin(t) * sa, c[1] + (a + 1) * math.cos(t) * sa + (b + 1) * math.sin(t) * ca)
                for t in np.linspace(0, 2 * np.pi, 24, endpoint=False)]
        zs = [h_at(x, y) for x, y in poly] + [h_at(*c)]
        o = prism(f"TRG_Forest_{i:02d}", poly, min(zs) - 1, max(zs) + 8, C_TF, (0.1, 0.8, 0.2))
        o["trigger_type"] = "Forest"; o["area_m2"] = round(area, 1)
    summary["forests"].append({"id": i, "center": [round(float(c[0]), 1), round(float(c[1]), 1)], "axes": [a, b],
                               "area_m2": round(area, 1), "trees": len(pts), "trigger": trig})

# --- ямы + триггеры (глубина 0.5–1 м и диаметр >= 24 м)
for i, pt in enumerate(PITS, 1):
    D, depth = pt["spec"]; R = pt["R"]; c = pt["p"]
    ok = 0.5 <= depth <= 1.0 and D >= 24
    if ok:
        poly = [(c[0] + R * math.cos(t), c[1] + R * math.sin(t)) for t in np.linspace(0, 2 * np.pi, 24, endpoint=False)]
        zs = [h_at(x, y) for x, y in poly]
        o = prism(f"TRG_Pit_{i:02d}", poly, h_at(*c) - 0.5, max(zs) + 2, C_TP, (1.0, 0.55, 0.1))
        o["trigger_type"] = "Pit"; o["diameter_m"] = D; o["depth_m"] = depth
    summary["pits"].append({"id": i, "center": [round(float(c[0]), 1), round(float(c[1]), 1)], "diameter_m": D, "depth_m": depth, "trigger": ok})

# --- река: триггер из выпуклых сегментов (для MeshCollider convex в Unity)
riv_parent = link(bpy.data.objects.new("TRG_River", None), C_TR); riv_parent["trigger_type"] = "River"
STEP = 25; seg_count = 0
for i in range(0, M - 1, STEP):
    j = min(i + STEP, M - 1); poly = []
    qa, _, na = river_point(s_arr[i]); qb_, _, nb_ = river_point(s_arr[j])
    wa = sum(river_params(s_arr[i])[:1]) + 3; wb = sum(river_params(s_arr[j])[:1]) + 3
    poly = [tuple(np.clip(v, 0, L)) for v in (qa + na * wa, qb_ + nb_ * wb, qb_ - nb_ * wb, qa - na * wa)]
    o = prism(f"TRG_River_Seg_{seg_count:02d}", poly, -2.8, WL + 0.5, C_TR, (0.1, 0.4, 1.0))
    o.parent = riv_parent; o["trigger_type"] = "River"; seg_count += 1

# --- камни: вдоль хребтов и россыпью
k = 0
for a, b in RIDGES:
    for t in np.linspace(0, 1, 9):
        p = np.array(a) + (np.array(b) - np.array(a)) * t + rng.normal(0, 2.5, 2)
        place_obj(f"Rock_{k:03d}", ROCKS[k % 4], (*p, h_at(*p) - 0.3), rng.uniform(0, 6.28), rng.uniform(1.2, 2.6), C_R); k += 1
for _ in range(400):
    if k >= 36 + 90: break
    p = rng.uniform(5, L - 5, 2); Xp, Yp = np.array([p[0]]), np.array([p[1]])
    if river_pt_dist(p)[0] < 17 or min(poly_dist(Xp, Yp, r)[0] for r in ROADS) < 5: continue
    if min(np.linalg.norm(p - bb) for bb in BASES) < 33: continue
    if any(np.linalg.norm(p - f["p"]) < f["R"] + 2 for f in FORESTS + PITS): continue
    for q in (p, mirror(p)):
        place_obj(f"Rock_{k:03d}", ROCKS[k % 4], (*q, h_at(*q) - 0.2), rng.uniform(0, 6.28), rng.uniform(0.4, 1.3), C_R); k += 1

# --- руины у точек захвата + маркеры
for ci, cp in enumerate(CAPTURE, 1):
    e = link(bpy.data.objects.new(f"CapturePoint_{ci:02d}", None), C_MK); e.empty_display_type = "CIRCLE"
    e.empty_display_size = 5; e.location = (*cp, h_at(*cp) + 0.1)
    for wi in range(4):
        ang = wi * math.pi / 2 + 0.6 + rng.uniform(-0.3, 0.3); p = cp + 9 * np.array([math.cos(ang), math.sin(ang)])
        bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
        lw, hw = rng.uniform(3, 6), rng.uniform(1.5, 3.2)
        bmesh.ops.scale(bm, vec=(lw, 0.7, hw), verts=bm.verts); bmesh.ops.translate(bm, vec=(0, 0, hw / 2), verts=bm.verts)
        for v in bm.verts:
            if v.co.z > 0.1: v.co.z -= rng.uniform(0, hw * 0.6)
        m = bpy.data.meshes.new("Ruin"); bm.to_mesh(m); bm.free(); m.materials.append(M_STONE)
        place_obj(f"Ruin_{ci:02d}_{wi}", m, (*p, h_at(*p) - 0.3), ang + math.pi / 2, 1.0, C_RU)
for bi, b in enumerate(BASES, 1):
    e = link(bpy.data.objects.new(f"PlayerStart_{bi}", None), C_MK); e.empty_display_type = "SINGLE_ARROW"
    e.empty_display_size = 6; e.location = (*b, BASE_H)

# --- свет, мир, камеры
sun = bpy.data.lights.new("Sun", "SUN"); sun.energy = 3.2; sun.angle = 0.05
so = link(bpy.data.objects.new("Sun", sun), sc.collection); so.rotation_euler = (math.radians(50), 0, math.radians(35))
world = bpy.data.worlds.new("World"); sc.world = world; world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.42, 0.38, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
cam_top = bpy.data.cameras.new("CamTop"); cam_top.type = "ORTHO"; cam_top.ortho_scale = L; cam_top.clip_end = 500
ct = link(bpy.data.objects.new("Cam_Top", cam_top), sc.collection); ct.location = (L / 2, L / 2, 150)
cam_p = bpy.data.cameras.new("CamPersp"); cam_p.lens = 28; cam_p.clip_end = 1000
cp_ = link(bpy.data.objects.new("Cam_Perspective", cam_p), sc.collection); cp_.location = (-40, -40, 110)
cp_.rotation_euler = (Vector((L / 2, L / 2, 0)) - cp_.location).to_track_quat("-Z", "Y").to_euler()

# --- данные для переноса в Unity
hmin, hmax = float(H.min()), float(H.max())
raw = np.round((H - hmin) / (hmax - hmin) * 65535).astype("<u2")
raw.tofile(os.path.join(OUT, "heightmap_257.raw"))   # строка 0 = юг (y=0); Unity RAW: Byte Order Windows, Flip Vertically выкл.
summary.update({"size_m": L, "heightmap_res": N, "height_min": hmin, "height_max": hmax, "water_level": WL,
                "player_starts": [[float(v) for v in b] + [BASE_H] for b in BASES],
                "capture_points": [[round(float(v), 2) for v in c] for c in CAPTURE], "river_trigger_segments": seg_count})
json.dump(summary, open(os.path.join(OUT, "map_data.json"), "w", encoding="utf-8"), indent=1, ensure_ascii=False)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "AshenFord.blend"))

# --- превью-рендеры
r = sc.render; r.resolution_x = r.resolution_y = 1024; r.image_settings.file_format = "PNG"
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try: r.engine = eng; break
    except Exception: pass
try: sc.eevee.taa_render_samples = 16
except Exception: pass
def render(cam, name, show_trg=False):
    sc.camera = cam
    for o in C_TRG.all_objects: o.hide_render = not show_trg
    r.filepath = os.path.join(REN, name); bpy.ops.render.render(write_still=True)
render(ct, "top.png"); render(ct, "top_triggers.png", True); render(cp_, "perspective.png")
for o in C_TRG.all_objects: o.hide_render = True
print("FORESTS", json.dumps(summary["forests"], ensure_ascii=False))
print("PITS", json.dumps(summary["pits"], ensure_ascii=False))
print("HEIGHT", hmin, hmax, "river segs", seg_count, "objects", len(bpy.data.objects))
