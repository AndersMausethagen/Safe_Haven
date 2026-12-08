"""Shared Blender code for Safe Haven's baked props: modelling helpers, the scanned-texture bake materials and the bake
itself, so each asset script (forage_nodes.py, ore_nodes.py, ...) holds only its shapes.

Every asset is baked from its own materials (or from a sculpted high mesh onto a low one, selected to active) into one
atlas and written to Assets/_Project/Art/Gathering/<Asset>/ as an FBX of its variants and these textures, which the
game's Layered Lit shader reads:

- <Asset>_Albedo.png: colour, without light or occlusion.
- <Asset>_Normal.png: tangent-space normals (the sculpt's and the scans' relief).
- <Asset>_ORM.png: R ambient occlusion (its own geometry, darker near the ground), G roughness, B metallic (from an
  "SH Metal" node).
- <Asset>_Height.png: height for parallax occlusion (white high, mid-grey where a material has none).
- <Asset>_BlendMask.png: where the shader's live layers (moss, lichen) grow: R curvature (convex), G edge wear,
  B cavity, A coverage (faces turned to the sky, in patches).
- <Asset>_Emission.png: only for glowing assets, from the bake materials' "SH Glow" node.

A bake material marks its height with a node labelled "SH Height" (any node; its first output, 0 to 1) and its glow
with one labelled "SH Glow" (colour). The curvature, cavity and coverage come from the geometry (Cycles' pointiness,
ambient occlusion and the normal), so every material gets them.
"""
import itertools
import math
import os
import random
import sys

import bmesh
import bpy
import numpy
from mathutils import Matrix, Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = args[0] if args else "D:/Safe Haven/Safe Haven"
SOURCES = os.path.join(ROOT, "Tools", "Blender", "Sources", "PolyHaven")
# Where the assets go: the gathering nodes' folder, or another group's (SH_ART, set by generate_gathering.py --group).
ART = os.environ.get("SH_ART") or os.path.join(ROOT, "Assets", "_Project", "Art", "Gathering")

# ----- Small helpers ------------------------------------------------------------------------------------------------

def collection(name):
    found = bpy.data.collections.get(name)
    if found is None:
        found = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(found)
    return found


def mesh_object(name, bm, coll, materials=()):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    coll.objects.link(obj)
    for material in materials:
        mesh.materials.append(material)
    return obj


def select_only(objects, active=None):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = active or objects[0]


def join(objects, name):
    select_only(objects)
    bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = name
    joined.data.name = name
    return joined


def image(path, colourspace):
    img = bpy.data.images.load(path, check_existing=True)
    img.colorspace_settings.name = colourspace
    return img


def source(asset, kind):
    return os.path.join(SOURCES, asset, f"{asset}_{kind}_2k.jpg")


def node(tree, kind, location, **inputs):
    n = tree.nodes.new(kind)
    n.location = location
    for key, value in inputs.items():
        n.inputs[key].default_value = value
    return n


def ramp(tree, location, stops):
    n = tree.nodes.new("ShaderNodeValToRGB")
    n.location = location
    elements = n.color_ramp.elements
    while len(elements) > len(stops):
        elements.remove(elements[-1])
    while len(elements) < len(stops):
        elements.new(0.5)
    for element, (pos, colour) in zip(elements, stops):
        element.position = pos
        element.color = (*colour, 1.0)
    return n


def mix(tree, location, a, b, factor, blend='MIX'):
    n = tree.nodes.new("ShaderNodeMix")
    n.data_type = 'RGBA'
    n.blend_type = blend
    n.location = location
    tree.links.new(factor, n.inputs["Factor"])
    tree.links.new(a, n.inputs["A"])
    tree.links.new(b, n.inputs["B"])
    return n.outputs["Result"]


def value(tree, location, v):
    n = tree.nodes.new("ShaderNodeValue")
    n.location = location
    n.outputs[0].default_value = v
    return n.outputs[0]


def rgb(tree, location, colour):
    n = tree.nodes.new("ShaderNodeRGB")
    n.location = location
    n.outputs[0].default_value = (*colour, 1.0)
    return n.outputs[0]


def new_material(name):
    material = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    tree.nodes.clear()
    out = node(tree, "ShaderNodeOutputMaterial", (1200, 0))
    bsdf = node(tree, "ShaderNodeBsdfPrincipled", (900, 0))
    tree.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return material, tree, bsdf


# ----- Tubes: sticks and stems --------------------------------------------------------------------------------------

def tube(bm, points, radii, sides, uv, wood_cap=True, jagged=0.0, rng=None, material=0, cap_material=1, tile=0.5):
    """A tube through points (each ring sized by radii) with parallel-transport frames, so it never twists. Its "grain"
    UVs run round it (U, in metres of circumference / tile) and along it (V, metres / tile), so a tiling bark texture
    keeps its real size. The ends are closed with caps of cap_material (pale broken wood), the far end jagged."""
    rng = rng or random.Random(0)
    rings = []
    tangent = (points[1] - points[0]).normalized()
    normal = tangent.orthogonal().normalized()
    length = 0.0
    for i, p in enumerate(points):
        if i > 0:
            length += (p - points[i - 1]).length
            new_tangent = (points[min(i + 1, len(points) - 1)] - points[i - 1]).normalized()
            rotation = tangent.rotation_difference(new_tangent)
            normal = (rotation @ normal).normalized()
            tangent = new_tangent
        binormal = tangent.cross(normal)
        ring = []
        for s in range(sides):
            a = 2 * math.pi * s / sides
            offset = normal * math.cos(a) + binormal * math.sin(a)
            # Bark is never perfectly round.
            wobble = 1.0 + 0.08 * noise.noise(p * 40.0 + offset * 3.0)
            ring.append(bm.verts.new(p + offset * radii[i] * wobble))
        rings.append((ring, length, radii[i]))
    faces = []
    for (ring_a, la, ra), (ring_b, lb, rb) in zip(rings, rings[1:]):
        for s in range(sides):
            quad = (ring_a[s], ring_a[(s + 1) % sides], ring_b[(s + 1) % sides], ring_b[s])
            f = bm.faces.new(quad)
            f.material_index = material
            circumference_a = 2 * math.pi * ra / tile
            circumference_b = 2 * math.pi * rb / tile
            loops = f.loops
            loops[0][uv].uv = (circumference_a * s / sides, la / tile)
            loops[1][uv].uv = (circumference_a * (s + 1) / sides, la / tile)
            loops[2][uv].uv = (circumference_b * (s + 1) / sides, lb / tile)
            loops[3][uv].uv = (circumference_b * s / sides, lb / tile)
            faces.append(f)
    if wood_cap:
        for index, (ring, _, radius) in ((0, rings[0]), (-1, rings[-1])):
            centre_point = points[index]
            direction = (points[-1] - points[-2]).normalized() if index == -1 else (points[0] - points[1]).normalized()
            # A broken end: the cap pulled out into splinters.
            centre = bm.verts.new(centre_point + direction * radius * (0.6 if index == -1 else 0.2) * (1 + jagged))
            for v in ring:
                v.co += direction * radius * rng.uniform(0.0, 0.9) * jagged
            for s in range(sides):
                tri = (ring[s], ring[(s + 1) % sides], centre) if index == -1 else (ring[(s + 1) % sides], ring[s], centre)
                f = bm.faces.new(tri)
                f.material_index = cap_material
                for loop in f.loops:
                    co = loop.vert.co - centre_point
                    loop[uv].uv = (0.5 + co.dot(direction.orthogonal().normalized()) / (radius * 4 + 1e-6),
                                   0.5 + co.dot(direction.cross(direction.orthogonal()).normalized()) / (radius * 4 + 1e-6))
                faces.append(f)
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    return faces


def bent_path(start, direction, length, segments, bend, rng, lift=0.0, droop=0.0):
    """Points along a gently bending line: a branch."""
    points = []
    d = direction.normalized()
    side = Vector((-d.y, d.x, 0.0)).normalized() if abs(d.z) < 0.99 else Vector((1, 0, 0))
    seed = Vector((rng.uniform(0, 100), rng.uniform(0, 100), rng.uniform(0, 100)))
    for i in range(segments + 1):
        t = i / segments
        p = start + d * length * t
        p += side * bend * math.sin(t * math.pi) * length
        p += side * 0.035 * length * noise.noise(seed + Vector((t * 3.0, 0, 0)))
        p.z += lift * math.sin(t * math.pi) - droop * t * t
        points.append(p)
    return points


# ----- Materials for the bake ---------------------------------------------------------------------------------------

def rock_material(name="Field Stone (bake)", texture="rock_boulder_dry", scale=1.6, saturation=0.6, brightness=0.6,
                  tint=(1.0, 1.0, 1.0), relief=0.5):
    """Scanned rock (a Poly Haven texture set), projected from six sides in object space so it has no seams. Its
    displacement map is the height (cracks and pits low) and, as a bump, the fine relief the normal map gets."""
    material, tree, bsdf = new_material(name)
    links = tree.links
    coords = node(tree, "ShaderNodeTexCoord", (-900, 0))
    mapping = node(tree, "ShaderNodeMapping", (-700, 0))
    # The textures are about 2 m across; finer reads better on stones this small.
    mapping.inputs["Scale"].default_value = (scale, scale, scale)
    links.new(coords.outputs["Object"], mapping.inputs["Vector"])
    maps = {}
    for i, (kind, space) in enumerate((("diff", 'sRGB'), ("rough", 'Non-Color'), ("disp", 'Non-Color'))):
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.location = (-450, 300 - i * 300)
        tex.image = image(source(texture, kind), space)
        tex.projection = 'BOX'
        tex.projection_blend = 0.35
        links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
        maps[kind] = tex
    # A little greyer and darker than the sunlit scan, like the Haven's other field stones.
    grade = node(tree, "ShaderNodeHueSaturation", (-100, 300), Saturation=saturation, Value=brightness)
    links.new(maps["diff"].outputs["Color"], grade.inputs["Color"])
    tinted = mix(tree, (150, 300), grade.outputs["Color"], rgb(tree, (-100, 500), tint), value(tree, (-100, 600), 1.0),
                 blend='MULTIPLY')
    links.new(tinted, bsdf.inputs["Base Color"])
    links.new(maps["rough"].outputs["Color"], bsdf.inputs["Roughness"])
    # Box-projected normal maps don't line up with tangents: the relief comes from the sculpt and a bump of the
    # displacement map.
    bump = node(tree, "ShaderNodeBump", (500, -300), Strength=relief, Distance=0.006)
    links.new(maps["disp"].outputs["Color"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    maps["disp"].label = "SH Height"
    return material


def bark_material(name="Brown Bark (bake)", tint=(0.78, 0.68, 0.56)):
    """Poly Haven bark_brown_02 on the tubes' grain UVs (real size: 1 m to a tile)."""
    material, tree, bsdf = new_material(name)
    links = tree.links
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "grain"
    uv.location = (-900, 0)
    mapping = node(tree, "ShaderNodeMapping", (-700, 0))
    # Grain UVs are in half metres; the texture covers 1 m. Twigs have finer bark: scale it down a little.
    mapping.inputs["Scale"].default_value = (1.4, 1.4, 1.0)
    links.new(uv.outputs["UV"], mapping.inputs["Vector"])
    maps = {}
    for i, (kind, space) in enumerate((("diff", 'sRGB'), ("rough", 'Non-Color'), ("nor_gl", 'Non-Color'),
                                       ("disp", 'Non-Color'))):
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.location = (-450, 300 - i * 300)
        tex.image = image(source("bark_brown_02", kind), space)
        links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
        maps[kind] = tex
    maps["disp"].label = "SH Height"
    tinted = mix(tree, (100, 300), maps["diff"].outputs["Color"], rgb(tree, (-100, 450), tint), value(tree, (-100, 550), 1.0),
                 blend='MULTIPLY')
    # Dead wood weathers grey where it faces the sky.
    up = node(tree, "ShaderNodeNewGeometry", (-450, 700))
    split = node(tree, "ShaderNodeSeparateXYZ", (-250, 700))
    links.new(up.outputs["Normal"], split.inputs["Vector"])
    weather = ramp(tree, (-50, 700), [(0.5, (0, 0, 0)), (1.0, (0.18, 0.18, 0.18))])
    links.new(split.outputs["Z"], weather.inputs["Fac"])
    grey = node(tree, "ShaderNodeRGB", (100, 650))
    grey.outputs[0].default_value = (0.22, 0.2, 0.17, 1)
    coloured = mix(tree, (350, 400), tinted, grey.outputs[0], weather.outputs["Color"])
    links.new(coloured, bsdf.inputs["Base Color"])
    links.new(maps["rough"].outputs["Color"], bsdf.inputs["Roughness"])
    normal_map = node(tree, "ShaderNodeNormalMap", (300, -300), Strength=1.0)
    links.new(maps["nor_gl"].outputs["Color"], normal_map.inputs["Color"])
    links.new(normal_map.outputs["Normal"], bsdf.inputs["Normal"])
    return material


def broken_wood_material():
    """The pale, splintered wood of a broken end: fibres along the break, darker towards the bark."""
    material, tree, bsdf = new_material("Broken Wood (bake)")
    links = tree.links
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "grain"
    uv.location = (-800, 0)
    wave = tree.nodes.new("ShaderNodeTexWave")
    wave.location = (-500, 0)
    wave.wave_type = 'RINGS'
    wave.inputs["Scale"].default_value = 9.0
    wave.inputs["Distortion"].default_value = 4.0
    links.new(uv.outputs["UV"], wave.inputs["Vector"])
    colour = ramp(tree, (-200, 0), [(0.2, (0.36, 0.28, 0.18)), (0.8, (0.55, 0.45, 0.31))])
    links.new(wave.outputs["Fac"], colour.inputs["Fac"])
    links.new(colour.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    bump = node(tree, "ShaderNodeBump", (500, -250), Strength=0.4, Distance=0.002)
    links.new(wave.outputs["Fac"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    wave.label = "SH Height"
    return material




# ----- Stones ------------------------------------------------------------------------------------------------------

def stone(name, size, rng, coll, high_subdiv=6, low_faces=260, splits=(5, 7), cut=(0.42, 0.62), lumps=0.035):
    """A split stone: an ellipsoid broken along a few planes, worn round, flattened under and a little sunk in, with
    lumps and fine grain (the high mesh), and a decimated copy of about low_faces faces (the low mesh the game uses)."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=high_subdiv, radius=1.0)
    seed = Vector((rng.uniform(0, 500), rng.uniform(0, 500), rng.uniform(0, 500)))
    sx, sy, sz = size[0], size[1], size[2] * 0.8
    planes = []
    for _ in range(rng.randint(*splits)):
        n = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.1, 1.0))).normalized()
        reach = abs(n.x) * sx + abs(n.y) * sy + abs(n.z) * sz
        planes.append((n, reach * rng.uniform(*cut)))
    for v in bm.verts:
        d = v.co.normalized()
        # Broad facets: the stone was split along planes and then worn round.
        facets = 0.0
        bumps = lumps * noise.fractal(d * 2.5 + seed, 0.6, 2.0, 4)
        grain = 0.012 * noise.fractal(d * 18.0 + seed, 0.5, 2.0, 3)
        r = 1.0 + facets + bumps + grain
        p = Vector((d.x * sx, d.y * sy, d.z * sz)) * r
        # Split faces: a few planes the stone broke along, worn a little round at the edges.
        for normal, depth in planes:
            over = p.dot(normal) - depth
            if over > 0:
                p -= normal * over
        v.co = p
    # Sits on the ground: the lower part flattened, a little sunk in.
    lowest = min(v.co.z for v in bm.verts)
    floor = lowest + sz * 0.45
    for v in bm.verts:
        if v.co.z < floor:
            v.co.z = floor + (v.co.z - floor) * 0.15
    shift = -min(v.co.z for v in bm.verts) - sz * 0.08
    for v in bm.verts:
        v.co.z += shift
    high = mesh_object(f"{name} High", bm, coll)
    low = high.copy()
    low.data = high.data.copy()
    low.name = name
    low.data.name = name
    coll.objects.link(low)
    decimate = low.modifiers.new("Decimate", 'DECIMATE')
    decimate.ratio = min(1.0, low_faces / len(high.data.polygons))
    select_only([low])
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    for poly in high.data.polygons:
        poly.use_smooth = True
    for poly in low.data.polygons:
        poly.use_smooth = True
    return low, high



def centre_on_ground(obj):
    xs = [v.co.x for v in obj.data.vertices]
    ys = [v.co.y for v in obj.data.vertices]
    zs = [v.co.z for v in obj.data.vertices]
    obj.data.transform(Matrix.Translation((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs))))




# ----- UVs, baking, export ------------------------------------------------------------------------------------------

REGION_DIRECTIONS = [Vector(d).normalized() for d in
                     [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
                     + [p for p in itertools.product((1, -1), repeat=3)]
                     + [d for d in itertools.product((1, 0, -1), repeat=3) if sum(abs(x) for x in d) == 2]]


SMART_FALLBACK = []  # looks whose region unwrap ran away and took smart project (more vertices): recorded by the ingest
# Selected-to-active rays per low mesh name, (cage extrusion, max ray distance) in metres; the default (0.03, 0.08)
# otherwise. A measured game-ready LOD0 can sit farther from its full mesh than 5 cm (ingest_generated.py sets these
# from the low's measured distance to the high), and a ray that falls short bakes nothing there.
BAKE_RAYS = {}


def region_seams(obj, smooth=6):
    """Seams between a few large regions of faces that look the same way (26 directions, a majority filter so borders
    don't zigzag, small pieces merged into the neighbour they touch most). Smart project on a noisy generated mesh cuts
    a thousand islands (Copper Ore: 10k vertices in Unity for 5k triangles, every island border splitting vertices);
    these regions give ~17 islands and 0.7 vertices a triangle, like the Haven's scanned rocks."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.faces.ensure_lookup_table()
    count = len(REGION_DIRECTIONS)
    label = [max(range(count), key=lambda k: f.normal.dot(REGION_DIRECTIONS[k])) for f in bm.faces]
    for _ in range(smooth):
        new = list(label)
        for f in bm.faces:
            votes = [0] * count
            votes[label[f.index]] += 1
            for e in f.edges:
                for g in e.link_faces:
                    if g is not f:
                        votes[label[g.index]] += 1
            new[f.index] = max(range(count), key=lambda k: votes[k])
        label = new

    def components():
        comp, comps = [-1] * len(bm.faces), []
        for f in bm.faces:
            if comp[f.index] >= 0:
                continue
            members, stack = [], [f]
            while stack:
                g = stack.pop()
                if comp[g.index] >= 0:
                    continue
                comp[g.index] = len(comps)
                members.append(g)
                stack.extend(h for e in g.edges for h in e.link_faces
                             if comp[h.index] < 0 and label[h.index] == label[g.index])
            comps.append(members)
        return comps

    for _ in range(8):
        small = [c for c in components() if len(c) < max(30, len(bm.faces) // 60)]
        if not small:
            break
        for c in small:
            votes = {}
            for g in c:
                for e in g.edges:
                    for h in e.link_faces:
                        if label[h.index] != label[g.index]:
                            votes[label[h.index]] = votes.get(label[h.index], 0) + 1
            if votes:
                k = max(votes, key=votes.get)
                for g in c:
                    label[g.index] = k
    for e in bm.edges:
        faces = e.link_faces
        e.seam = len(faces) == 2 and label[faces[0].index] != label[faces[1].index]
    bm.to_mesh(obj.data)
    bm.free()


TEXEL_DENSITY = {}  # look -> texels per metre on its seen faces in the baked maps (make_asset; the ingest records it)
SEEN_ATTRIBUTE = "sh_seen"  # face attribute: 1 where a game camera sees the face (ingest_generated's game-ready reduce)


def _uv_area_of(obj, layer):
    """The UV area of obj's faces in layer, and their 3D area, per face (numpy arrays)."""
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv = numpy.empty(len(mesh.loops) * 2, dtype=numpy.float64)
    mesh.uv_layers[layer].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    uv_area = numpy.zeros(len(mesh.polygons))
    area = numpy.zeros(len(mesh.polygons))
    for tri in mesh.loop_triangles:
        a, b, c = (uv[k] for k in tri.loops)
        uv_area[tri.polygon_index] += abs((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])) * 0.5
        area[tri.polygon_index] += tri.area
    return uv_area, area


def seen_faces(obj):
    """Per face, whether a game camera sees it (all True when the mesh carries no record)."""
    attribute = obj.data.attributes.get(SEEN_ATTRIBUTE)
    seen = numpy.ones(len(obj.data.polygons), dtype=numpy.int32)
    if attribute is not None and attribute.domain == 'FACE':
        attribute.data.foreach_get("value", seen)
    return seen.astype(bool)


def texel_density(objects, size, layer="atlas"):
    """Texels per metre on the faces a game camera sees, over objects, at a size x size texture."""
    uv_total = area_total = 0.0
    for obj in objects:
        uv_area, area = _uv_area_of(obj, layer)
        seen = seen_faces(obj)
        uv_total += float(uv_area[seen].sum())
        area_total += float(area[seen].sum())
    return math.sqrt(uv_total * size * size / area_total) if area_total > 0 else 0.0


def source_uvs(objects, margin):
    """The "atlas" from each look's own source UVs ("grain", which the game-ready reduce keeps): its charts at one
    texel density, packed together. Returns the looks whose grain map is unusable (none, or almost no area), for a fresh
    unwrap. (Unseen faces keep full density: a tilted kit piece or a stamped rock shows faces the upright measurement
    never saw.)"""
    usable, unusable = [], []
    for obj in objects:
        layers = obj.data.uv_layers
        grain = layers.get("grain")
        # Only a look the game-ready reduce rebuilt (it carries the seen record) has its source charts intact: a look
        # decimated in Blender (a cart's wheel) collapsed across them.
        if grain is None or SEEN_ATTRIBUTE not in obj.data.attributes or uv_area(obj, "grain") < 0.02:
            unusable.append(obj)
            continue
        data = numpy.empty(len(obj.data.loops) * 2, dtype=numpy.float32)
        grain.data.foreach_get("uv", data)
        layers["atlas"].data.foreach_set("uv", data)
        usable.append(obj)
    if not usable:
        return unusable
    select_only(usable)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    return unusable


# Gap between islands in the 'source' atlas, in texels of the baked map: the source charts come in hundreds of small
# islands (Sunken Log 743), and a margin scaled per island left 92% of the atlas empty.
SOURCE_MARGIN_TEXELS = 4


def atlas_uvs(objects, margin=0.004, region=(0.0, 0.0, 1.0, 1.0), unwrap='smart', size=2048):
    """A shared "atlas" UV map over all of an asset's variants, for the bake (the old UVs stay as "grain"): islands at
    one texel density (averaged), packed tightly with rotation into region (u0, v0, u1, v1) of the texture.
    unwrap 'source' keeps each look's own source charts (see source_uvs); a look without usable ones is unwrapped by
    regions (smart project if that runs away)."""
    for obj in objects:
        layers = obj.data.uv_layers
        if "atlas" not in layers:
            layers.new(name="atlas")
        layers.active = layers["atlas"]
        # Normal maps are baked in the tangent space of the UV map Blender renders with: it must be the one the game
        # reads (the atlas, UV0), not the grain map the procedural textures follow.
        layers["atlas"].active_render = True
    if unwrap == 'source':
        fresh = source_uvs(objects, margin)
        for obj in fresh:
            print("ATLAS", obj.name, "has no usable source charts - unwrapped by regions")
            _regions_unwrap(obj, margin)
        # One texel density for every look (a fresh unwrap was scaled alone), then packed together.
        select_only(objects)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='FRACTION',
                                margin=SOURCE_MARGIN_TEXELS / size, shape_method='CONCAVE')
        bpy.ops.object.mode_set(mode='OBJECT')
        _place_in_region(objects, region)
        return
    if unwrap == 'regions':
        # Each look unwrapped on its own: with several objects in edit mode at once the minimum-stretch solver collapsed
        # them all (Copper Ore A and B together), though each unwraps fine alone.
        # The solver can also run away on one region of a noisy generated mesh (a sliver with a huge extent and no area):
        # packed with the rest it shrinks every look to nothing, and every bake came out black (Copper Ore A at 5,000
        # triangles). A trial pack of the look alone shows it; that look takes smart project, which always works.
        for obj in objects:
            region_seams(obj)
            select_only([obj])
            bpy.ops.object.mode_set(mode='EDIT')
            bpy.ops.mesh.select_all(action='SELECT')
            bpy.ops.uv.unwrap(method='MINIMUM_STRETCH', margin=margin)
            bpy.ops.uv.select_all(action='SELECT')
            bpy.ops.uv.average_islands_scale()
            bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='SCALED', margin=margin,
                                    shape_method='CONCAVE')
            bpy.ops.object.mode_set(mode='OBJECT')
            if uv_area(obj) < 0.05:
                print("ATLAS region unwrap ran away on", obj.name, "- smart project for it")
                SMART_FALLBACK.append(obj.name)
                bpy.ops.object.mode_set(mode='EDIT')
                bpy.ops.mesh.select_all(action='SELECT')
                bpy.ops.mesh.mark_seam(clear=True)
                bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=margin, scale_to_bounds=False)
                bpy.ops.object.mode_set(mode='OBJECT')
    select_only(objects)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    if unwrap != 'regions':
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=margin, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='SCALED', margin=margin,
                            shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')
    collapsed = [obj for obj in objects if unwrap == 'regions' and uv_area(obj) < 0.01]
    if collapsed:
        # The minimum-stretch solver can collapse a region to nothing on a noisy generated mesh (Copper Ore A at 5,000
        # triangles: 98.5% of its faces at zero UV area, so every bake came out black). Those looks take smart project
        # (it always works, at more vertices); the others keep their regions; all are packed together again.
        print("ATLAS region unwrap collapsed on", [o.name for o in collapsed], "- smart project for those")
        select_only(collapsed)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.mark_seam(clear=True)
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=margin, scale_to_bounds=False)
        bpy.ops.object.mode_set(mode='OBJECT')
        select_only(objects)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='SCALED', margin=margin,
                                shape_method='CONCAVE')
        bpy.ops.object.mode_set(mode='OBJECT')
    _place_in_region(objects, region)


def _regions_unwrap(obj, margin):
    """One look unwrapped by regions (region_seams + minimum stretch), smart project when that runs away."""
    region_seams(obj)
    select_only([obj])
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.unwrap(method='MINIMUM_STRETCH', margin=margin)
    bpy.ops.object.mode_set(mode='OBJECT')
    if uv_area(obj) < 0.05:
        print("ATLAS region unwrap ran away on", obj.name, "- smart project for it")
        SMART_FALLBACK.append(obj.name)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.mark_seam(clear=True)
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=margin, scale_to_bounds=False)
        bpy.ops.object.mode_set(mode='OBJECT')


def _place_in_region(objects, region):
    u0, v0, u1, v1 = region
    if tuple(region) != (0.0, 0.0, 1.0, 1.0):
        for obj in objects:
            for loop in obj.data.uv_layers["atlas"].data:
                loop.uv = (u0 + loop.uv.x * (u1 - u0), v0 + loop.uv.y * (v1 - v0))


def uv_area(obj, layer="atlas"):
    """The share of the UV square obj's faces cover in layer."""
    data = obj.data.uv_layers[layer].data
    total = 0.0
    for poly in obj.data.polygons:
        pts = [data[i].uv for i in poly.loop_indices]
        total += abs(0.5 * sum(pts[i].x * pts[(i + 1) % len(pts)].y - pts[(i + 1) % len(pts)].x * pts[i].y
                               for i in range(len(pts))))
    return total


def uv_order(obj, names):
    """Keep only these UV maps, in this order (FBX and Unity number them by their order): copy each, rebuild."""
    mesh = obj.data
    saved = {}
    for name in names:
        layer = mesh.uv_layers.get(name)
        data = numpy.zeros(len(mesh.loops) * 2, dtype=numpy.float32)
        if layer is not None:
            layer.data.foreach_get("uv", data)
        saved[name] = data
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    for name in names:
        layer = mesh.uv_layers.new(name=name)
        layer.data.foreach_set("uv", saved[name])


def use_gpu(scene):
    scene.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = 'OPTIX'
        prefs.get_devices()
        for device in prefs.devices:
            device.use = True
        scene.cycles.device = 'GPU'
    except Exception:
        scene.cycles.device = 'CPU'


def ground_for_ao(coll):
    """A plane under everything, so the occlusion bake darkens what touches the ground."""
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=40.0)
    return mesh_object("AO Ground", bm, coll)


def labelled(tree, label):
    return next((n for n in tree.nodes if n.label == label), None)


def signals(tree, cavity_distance, dense, occlusion_distance):
    """The geometry signals the mask bakes read, built once into a bake material: curvature, edge wear, cavity and
    coverage from Cycles' pointiness, ambient occlusion and the normal; height and glow from the labelled nodes.
    Pointiness is per vertex: a dense sculpt bends a little at each one, a low mesh a lot, so its ranges differ."""
    links = tree.links
    geometry = node(tree, "ShaderNodeNewGeometry", (-1400, -1600))
    bend, sharp = ((0.5, 0.53), (0.512, 0.55)) if dense else ((0.5, 0.6), (0.535, 0.62))
    curvature = ramp(tree, (-1150, -1500), [(bend[0], (0, 0, 0)), (bend[1], (1, 1, 1))])
    links.new(geometry.outputs["Pointiness"], curvature.inputs["Fac"])
    edge_noise = node(tree, "ShaderNodeTexNoise", (-1400, -1900), Scale=40.0, Detail=6.0)
    edge = ramp(tree, (-1150, -1700), [(sharp[0], (0, 0, 0)), (sharp[1], (1, 1, 1))])
    links.new(geometry.outputs["Pointiness"], edge.inputs["Fac"])
    edge_broken = node(tree, "ShaderNodeMath", (-900, -1750))
    edge_broken.operation = 'MULTIPLY'
    links.new(edge.outputs["Color"], edge_broken.inputs[0])
    links.new(edge_noise.outputs["Fac"], edge_broken.inputs[1])
    ao = tree.nodes.new("ShaderNodeAmbientOcclusion")
    ao.location = (-1400, -2100)
    ao.samples = 16
    ao.only_local = True
    ao.inputs["Distance"].default_value = cavity_distance
    cavity = ramp(tree, (-1150, -2100), [(0.45, (1, 1, 1)), (0.95, (0, 0, 0))])
    links.new(ao.outputs["AO"], cavity.inputs["Fac"])
    # Occlusion: the object's own geometry only (a low mesh lying on the high one's flat faces would block every ray),
    # darkened towards the ground it stands on.
    shade = tree.nodes.new("ShaderNodeAmbientOcclusion")
    shade.location = (-1400, -3300)
    shade.samples = 32
    shade.only_local = True
    shade.inputs["Distance"].default_value = occlusion_distance
    height_split = node(tree, "ShaderNodeSeparateXYZ", (-1400, -3500))
    links.new(geometry.outputs["Position"], height_split.inputs["Vector"])
    grounded = ramp(tree, (-1150, -3500), [(0.0, (0.35, 0.35, 0.35)), (0.25, (1, 1, 1))])
    links.new(height_split.outputs["Z"], grounded.inputs["Fac"])
    occlusion = node(tree, "ShaderNodeMath", (-900, -3400))
    occlusion.operation = 'MULTIPLY'
    links.new(shade.outputs["AO"], occlusion.inputs[0])
    links.new(grounded.outputs["Color"], occlusion.inputs[1])
    split = node(tree, "ShaderNodeSeparateXYZ", (-1150, -2350))
    links.new(geometry.outputs["Normal"], split.inputs["Vector"])
    up = ramp(tree, (-950, -2350), [(0.25, (0, 0, 0)), (0.85, (1, 1, 1))])
    links.new(split.outputs["Z"], up.inputs["Fac"])
    patches = node(tree, "ShaderNodeTexNoise", (-1150, -2600), Scale=6.0, Detail=4.0)
    patch_ramp = ramp(tree, (-950, -2600), [(0.35, (0.25, 0.25, 0.25)), (0.65, (1, 1, 1))])
    links.new(patches.outputs["Fac"], patch_ramp.inputs["Fac"])
    coverage = node(tree, "ShaderNodeMath", (-700, -2450))
    coverage.operation = 'MULTIPLY'
    links.new(up.outputs["Color"], coverage.inputs[0])
    links.new(patch_ramp.outputs["Color"], coverage.inputs[1])
    bsdf = next((n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is not None and bsdf.inputs["Base Color"].links:
        albedo = bsdf.inputs["Base Color"].links[0].from_socket
    else:
        albedo = rgb(tree, (-900, -3100), tuple(bsdf.inputs["Base Color"].default_value[:3]) if bsdf else (0.5, 0.5, 0.5))
    height_node = labelled(tree, "SH Height")
    glow_node = labelled(tree, "SH Glow")
    metal_node = labelled(tree, "SH Metal")
    return {
        "Albedo": albedo,
        "Solid": labelled(tree, "SH Solid").outputs[0] if labelled(tree, "SH Solid") else value(tree, (-900, -3200), 1.0),
        "Occlusion": occlusion.outputs["Value"],
        "Curvature": curvature.outputs["Color"],
        "Edge": edge_broken.outputs["Value"],
        "Cavity": cavity.outputs["Color"],
        "Coverage": coverage.outputs["Value"],
        "Height": height_node.outputs[0] if height_node else value(tree, (-900, -2800), 0.5),
        "Glow": glow_node.outputs[0] if glow_node else rgb(tree, (-900, -2900), (0, 0, 0)),
        "Metal": metal_node.outputs[0] if metal_node else value(tree, (-900, -3000), 0.0),
    }


def emit(tree, socket):
    """Show socket as the material's emission for an EMIT bake; returns how to put the material back."""
    out = next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output)
    original = out.inputs["Surface"].links[0].from_socket if out.inputs["Surface"].links else None
    emission = tree.nodes.new("ShaderNodeEmission")
    emission.inputs["Strength"].default_value = 1.0
    tree.links.new(socket, emission.inputs["Color"])
    tree.links.new(emission.outputs["Emission"], out.inputs["Surface"])

    def restore():
        tree.nodes.remove(emission)
        if original is not None:
            tree.links.new(original, out.inputs["Surface"])
    return restore


def pixels(img):
    data = numpy.empty(img.size[0] * img.size[1] * 4, dtype=numpy.float32)
    img.pixels.foreach_get(data)
    return data.reshape(-1, 4)


def grow_margin(img, mask, margin):
    """The texels outside every chart filled, margin rings deep, from the chart texels next to them; chart texels are
    never written. One pass after all looks have baked (a per-look margin painted over the other looks' charts)."""
    w, h = img.size
    px = numpy.empty(w * h * 4, dtype=numpy.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    filled = mask.copy()
    for _ in range(margin):
        acc = numpy.zeros_like(px)
        count = numpy.zeros((h, w), dtype=numpy.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            f = numpy.roll(filled, (dy, dx), (0, 1))
            acc += numpy.roll(px, (dy, dx), (0, 1)) * f[..., None]
            count += f
        new = ~filled & (count > 0)
        if not new.any():
            break
        px[new] = acc[new] / count[new, None]
        filled |= new
    img.pixels.foreach_set(px.ravel())


def pack(name, size, channels, colourspace='Non-Color'):
    """A new RGBA image from four single-channel arrays (None leaves 0, alpha 1)."""
    img = bpy.data.images.new(name, size, size, alpha=True)
    img.colorspace_settings.name = colourspace
    data = numpy.zeros((size * size, 4), dtype=numpy.float32)
    data[:, 3] = 1.0
    for i, channel in enumerate(channels):
        if channel is not None:
            data[:, i] = channel
    img.pixels.foreach_set(data.ravel())
    return img


# Maps read straight off a look's own material (its colour): baked from colour_sources when bake() has them.
# Degrees between the full model's baked normal and the source's own past which the full model's is a wrong hit.
WRONG_HIT = 35.0
COLOUR_KINDS = {"Albedo", "Rough", "Metal", "Emission", "Coverage", "ColourMask", "NormalCopy"}


def bake(name, lows, highs, size, ground, glow=False, cavity_distance=0.05, masks=True, alpha=False, colour_sources=None):
    """Every map the game reads (see the module's notes) for the lows, from the highs when there are any (selected to
    active), else from the lows' own materials. masks=False skips Height and BlendMask (no parallax, no moss). alpha=True
    puts the coverage (what was baked at all: leaf shapes on a sprite sheet) into the albedo's alpha, unpadded so cut-out
    edges stay where the leaf ends. ORM, Height and BlendMask are saved at half size: they change slowly."""
    scene = bpy.context.scene
    use_gpu(scene)
    scene.cycles.samples = 16
    folder = os.path.join(ART, name)
    os.makedirs(folder, exist_ok=True)
    sources = (highs or lows) + [c for c in (colour_sources or []) if c is not None]
    source_trees = list({m.node_tree for obj in sources for m in obj.data.materials})
    if highs:
        target_material, tree, _ = new_material(f"{name} (target)")
        for low in lows:
            low.data.materials.clear()
            low.data.materials.append(target_material)
        target_trees = [tree]
    else:
        target_trees = source_trees
    targets = []
    for tree in target_trees:
        target = tree.nodes.new("ShaderNodeTexImage")
        uv = tree.nodes.new("ShaderNodeUVMap")
        uv.uv_map = "atlas"
        tree.links.new(uv.outputs["UV"], target.inputs["Vector"])
        tree.nodes.active = target
        targets.append(target)
    occlusion_distance = max(0.15, cavity_distance * 5)
    signal_sockets = {tree: signals(tree, cavity_distance, bool(highs), occlusion_distance) for tree in source_trees}

    def run(kind, bake_type, colourspace='Non-Color', pass_filter=None, signal=None, with_ground=False, margin=16):
        img = bpy.data.images.new(f"{name}_{kind}", size, size, alpha=False)
        img.colorspace_settings.name = colourspace
        for target in targets:
            target.image = img
        restores = [emit(tree, signal_sockets[tree][signal]) for tree in source_trees] if signal else []
        ground.hide_render = not with_ground
        pairs = list(zip(lows, highs)) if highs else [(low, None) for low in lows]
        if kind in COLOUR_KINDS and colour_sources:
            # The look's own colour, read off an exact copy wearing the source material on the kept source UVs: no ray
            # can miss it (rays from the reduced mesh to the full one missed in folds and left flat patches).
            pairs = [(low, colour_sources[i] if i < len(colour_sources) and colour_sources[i] is not None else high)
                     for i, (low, high) in enumerate(pairs)]
        extras = [c for c in (colour_sources or []) if c is not None]
        for index, (low, high) in enumerate(pairs):
            # Only this pair renders while it bakes: another look's mesh in the scene could stop every ray (two generated
            # copper ores baked entirely black together, each fine alone).
            others = [o for pair in pairs for o in pair if o is not None and o is not low and o is not high]
            others += [c for c in extras if c is not high and c not in others]
            hidden = [(o, o.hide_render) for o in others]
            for o, _ in hidden:
                o.hide_render = True
            select_only([high, low] if high else [low], active=low)
            if os.environ.get("SH_BAKE_DEBUG") and kind == "Albedo":
                for o in (low, high):
                    if o is None:
                        continue
                    corners = [o.matrix_world @ Vector(c) for c in o.bound_box]
                    lo = [round(min(c[k] for c in corners), 2) for k in range(3)]
                    hi = [round(max(c[k] for c in corners), 2) for k in range(3)]
                    print("BAKEPOS", o.name, "world", lo, hi, "hidden", o.hide_render, "selected", o.select_get(), "polys", len(o.data.polygons))
            # Several looks share the image and bake one after another: a bake's margin paints every texel its own
            # faces don't cover, so each look smeared flat colour over the charts the looks before it had baked
            # (flat, straight-edged patches on Crag Chunk once the source charts packed 4 texels apart). Each pair
            # bakes without a margin; the margin is grown once, over all the charts, after the last pair.
            shared = len(pairs) > 1 and margin > 0
            kwargs = dict(type=bake_type, use_clear=index == 0, margin=0 if shared else margin)
            if pass_filter:
                kwargs["pass_filter"] = pass_filter
            if bake_type == 'NORMAL':
                kwargs["normal_space"] = 'TANGENT'
            if high is not None:
                cage, reach = (0.002, 0.004) if high in extras else BAKE_RAYS.get(low.name, (0.03, 0.08))
                kwargs.update(use_selected_to_active=True, cage_extrusion=cage, max_ray_distance=reach)
            bpy.ops.object.bake(**kwargs)
            for o, was in hidden:
                o.hide_render = was
            if os.environ.get("SH_BAKE_DEBUG"):
                px = numpy.empty(size * size * 4, dtype=numpy.float32)
                img.pixels.foreach_get(px)
                print("BAKEDBG", kind, index, low.name, high.name if high else "-", "lit %.2f" % (px.reshape(-1, 4)[:, :3].max(axis=1) > 0.02).mean())
        for restore in restores:
            restore()
        ground.hide_render = True
        if len(pairs) > 1 and margin > 0:
            grow_margin(img, chart_mask(kind in COLOUR_KINDS and bool(colour_sources)), margin)
        return img

    covered = {}

    def chart_mask(colour):
        """The texels some look baked into (a flat white bake without margin, made once per bake call and source), bottom
        row first. A texel whose ray found nothing stays out, so the margin pass fills it from its neighbours too."""
        if colour not in covered:
            solid = pixels(run("ColourMask" if colour else "Mask", 'EMIT', signal="Solid", margin=0))[:, 0] > 0.5
            covered[colour] = solid.reshape(size, size)
        return covered[colour]

    # The base colour itself (a diffuse-colour bake would leave metals black).
    albedo = run("Albedo", 'EMIT', 'sRGB', signal="Albedo")
    if alpha:
        coverage = pixels(run("Coverage", 'EMIT', signal="Solid", margin=0))[:, 0]
        colour = pixels(albedo)
        albedo = pack(f"{name}_Albedo", size, (colour[:, 0], colour[:, 1], colour[:, 2], coverage), 'sRGB')
    if colour_sources and any(c is not None for c in colour_sources):
        # Where a ray from the reduced mesh found the full model, its normal (with the shape the reduction lost); where it
        # missed (folds, overhangs), the source's own normal map read off the exact copy. A fill from the neighbours there
        # left whole triangles shaded flat (straight-edged patches on Crag Chunk C).
        normal = run("Normal", 'NORMAL', margin=0)
        copy = run("NormalCopy", 'NORMAL', margin=0)
        hit, own = chart_mask(False), chart_mask(True)
        px, fill = pixels(normal).reshape(size, size, 4), pixels(copy).reshape(size, size, 4)
        # Both maps are in the reduced mesh's tangent space, so they compare texel by texel. A ray can also hit the wrong
        # surface (the next block across a crevice on Crag Chunk): those normals disagree with the source's own by far more
        # than the shape the reduction lost, and whole triangles shaded as straight-edged patches. Past WRONG_HIT degrees
        # the source's own normal is kept.
        a = px[..., :3] * 2.0 - 1.0
        b = fill[..., :3] * 2.0 - 1.0
        cos = (a * b).sum(-1) / numpy.maximum(numpy.linalg.norm(a, axis=-1) * numpy.linalg.norm(b, axis=-1), 1e-6)
        wrong = hit & (cos < math.cos(math.radians(WRONG_HIT)))
        use = own & (~hit | wrong)
        px[use] = fill[use]
        normal.pixels.foreach_set(px.ravel())
        grow_margin(normal, own | hit, 16)
        print("NORMAL", name, f"{(own & ~hit).sum() / max(1, own.sum()) * 100:.1f}% missed, "
              f"{(own & wrong).sum() / max(1, own.sum()) * 100:.1f}% wrong hits: from the source's own normal map")
    else:
        normal = run("Normal", 'NORMAL')
    ao = pixels(run("AO", 'EMIT', signal="Occlusion"))[:, 0]
    rough = pixels(run("Rough", 'ROUGHNESS'))[:, 0]
    metal = pixels(run("Metal", 'EMIT', signal="Metal"))[:, 0] if any(labelled(t, "SH Metal") for t in source_trees) else None
    out = {"Albedo": albedo, "Normal": normal, "ORM": pack(f"{name}_ORM", size, (ao, rough, metal))}
    if masks:
        height = pixels(run("HeightRaw", 'EMIT', signal="Height"))[:, 0]
        mask = [pixels(run(kind, 'EMIT', signal=kind))[:, 0] for kind in ("Curvature", "Edge", "Cavity", "Coverage")]
        out["Height"] = pack(f"{name}_Height", size, (height, height, height))
        out["BlendMask"] = pack(f"{name}_BlendMask", size, mask)
    if glow:
        out["Emission"] = run("Emission", 'EMIT', 'sRGB', signal="Glow")
    for kind, img in out.items():
        if kind in ("ORM", "Height", "BlendMask"):
            img.scale(size // 2, size // 2)
        img.filepath_raw = os.path.join(folder, f"{name}_{kind}.png")
        img.file_format = 'PNG'
        img.save()
    return out


def baked_material(name, images):
    """What the variants wear once baked, for the preview: the maps on the atlas UVs."""
    material, tree, bsdf = new_material(name)
    links = tree.links
    uv = tree.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"  # the atlas, renamed by finish()
    uv.location = (-700, 0)
    albedo = node(tree, "ShaderNodeTexImage", (-400, 300))
    albedo.image = images["Albedo"]
    links.new(uv.outputs["UV"], albedo.inputs["Vector"])
    links.new(albedo.outputs["Color"], bsdf.inputs["Base Color"])
    if images["Albedo"].alpha_mode != 'NONE' and images["Albedo"].channels == 4:
        links.new(albedo.outputs["Alpha"], bsdf.inputs["Alpha"])  # leaf cards cut out where the leaf ends
    orm = node(tree, "ShaderNodeTexImage", (-400, 0))
    orm.image = images["ORM"]
    links.new(uv.outputs["UV"], orm.inputs["Vector"])
    split = node(tree, "ShaderNodeSeparateColor", (-100, 0))
    links.new(orm.outputs["Color"], split.inputs["Color"])
    links.new(split.outputs["Green"], bsdf.inputs["Roughness"])
    normal_tex = node(tree, "ShaderNodeTexImage", (-400, -300))
    normal_tex.image = images["Normal"]
    links.new(uv.outputs["UV"], normal_tex.inputs["Vector"])
    normal_map = node(tree, "ShaderNodeNormalMap", (-100, -300))
    normal_map.uv_map = "UVMap"
    links.new(normal_tex.outputs["Color"], normal_map.inputs["Color"])
    links.new(normal_map.outputs["Normal"], bsdf.inputs["Normal"])
    if "Emission" in images:
        glow = node(tree, "ShaderNodeTexImage", (-400, -600))
        glow.image = images["Emission"]
        links.new(uv.outputs["UV"], glow.inputs["Vector"])
        links.new(glow.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 4.0
    return material


def finish(objects, material):
    """Only the baked material and the UVs the game reads go to it: the atlas first (Unity's UV0), then the wind
    channels Tree Wind reads, when the asset has them (uv1 = sway, flex; uv2 = phase, flutter)."""
    for obj in objects:
        obj.data.materials.clear()
        obj.data.materials.append(material)
        windy = "wind" in obj.data.uv_layers
        uv_order(obj, ["atlas", "wind", "phase"] if windy else ["atlas"])
        obj.data.uv_layers["atlas"].name = "UVMap"
        for attribute in [a.name for a in obj.data.attributes if a.name.startswith("sh_") and a.name != "sh_card"]:
            obj.data.attributes.remove(obj.data.attributes[attribute])


def lod(obj, level, ratio, mode, rng):
    """A copy of obj for a level of detail: decimated (solid shapes), or thinned (foliage: whole leaf cards, the faces
    marked sh_card, dropped at random, the rest kept as they are so the silhouette stays; solid parts decimated)."""
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = f"{obj.name} LOD{level}"
    copy.data.name = copy.name
    for coll in obj.users_collection:
        coll.objects.link(copy)
    if mode == 'thin' and "sh_card" in copy.data.attributes:
        bm = bmesh.new()
        bm.from_mesh(copy.data)
        card = bm.faces.layers.int.get("sh_card")
        bm.faces.ensure_lookup_table()
        seen, doomed = set(), []
        for face in bm.faces:
            if face.index in seen or not face[card]:
                continue
            island, stack = [], [face]
            while stack:
                f = stack.pop()
                if f.index in seen:
                    continue
                seen.add(f.index)
                island.append(f)
                stack.extend(g for e in f.edges for g in e.link_faces if g[card] and g.index not in seen)
            if rng.random() > ratio:
                doomed.extend(island)
        bmesh.ops.delete(bm, geom=doomed, context='FACES')
        bm.to_mesh(copy.data)
        bm.free()
        # The solid parts (stems, berries, heads) decimated in a separate copy and joined back: the Berry Bush's LOD2
        # kept 86% of LOD0's triangles while only its cards were thinned.
        solids = copy.copy()
        solids.data = copy.data.copy()
        for coll in copy.users_collection:
            coll.objects.link(solids)
        for target, keep_cards in ((copy, True), (solids, False)):
            bm = bmesh.new()
            bm.from_mesh(target.data)
            flag = bm.faces.layers.int.get("sh_card")
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if bool(f[flag]) != keep_cards], context='FACES')
            bm.to_mesh(target.data)
            bm.free()
        if len(solids.data.polygons) > 0 and len(copy.data.polygons) > 0:
            decimate = solids.modifiers.new("Decimate", 'DECIMATE')
            decimate.ratio = ratio
            select_only([solids])
            bpy.ops.object.modifier_apply(modifier=decimate.name)
            name = copy.name
            copy = join([copy, solids], name)
        elif len(solids.data.polygons) > 0:
            bpy.data.objects.remove(copy)
            copy = solids
            decimate = copy.modifiers.new("Decimate", 'DECIMATE')
            decimate.ratio = ratio
            select_only([copy])
            bpy.ops.object.modifier_apply(modifier=decimate.name)
        else:
            bpy.data.objects.remove(solids)
    else:
        decimate = copy.modifiers.new("Decimate", 'DECIMATE')
        decimate.ratio = ratio
        select_only([copy])
        bpy.ops.object.modifier_apply(modifier=decimate.name)
    return copy


def hull(obj, name, faces=96):
    """A convex hull of obj, decimated to about faces: a node's collider (never a box round a round rock)."""
    # The hull's points, a farthest-point sample of them (the extremes first, so the shape keeps its reach), and the
    # hull of those. (A decimate modifier on the hull silently did nothing: Granite's collider was 2,030 triangles;
    # PhysX cooks at most 255 polygons anyway, so the rest was load time and memory.)
    points = max(8, faces // 2 + 2)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    hull_geom = bmesh.ops.convex_hull(bm, input=bm.verts, use_existing_faces=False)["geom"]
    cos = list({tuple(v.co) for v in hull_geom if isinstance(v, bmesh.types.BMVert)})
    bm.free()
    if len(cos) > points:
        vecs = [Vector(c) for c in cos]
        centre = sum(vecs, Vector()) / len(vecs)
        chosen = [max(vecs, key=lambda v: (v - centre).length)]
        nearest = [(v - chosen[0]).length for v in vecs]
        while len(chosen) < points:
            i = max(range(len(vecs)), key=lambda k: nearest[k])
            chosen.append(vecs[i])
            nearest = [min(nearest[k], (vecs[k] - vecs[i]).length) for k in range(len(vecs))]
        cos = [tuple(v) for v in chosen]
    bm = bmesh.new()
    for c in cos:
        bm.verts.new(c)
    bmesh.ops.convex_hull(bm, input=list(bm.verts), use_existing_faces=False)
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    collider = bpy.data.objects.new(name, mesh)
    for coll in obj.users_collection:
        coll.objects.link(collider)
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    return collider


def export(objects, name):
    select_only(objects)
    path = os.path.join(ART, name, f"{name}.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z',
                             axis_up='Y', bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='STRIP', embed_textures=False)
    return path


MAP_CHECKS = {}  # look -> its baked maps' checks (map_checks; the ingest writes them into <Asset>_Budget.json)
# A tangent normal's Z below this (0..1 encoded 0.65, about 72 degrees off the surface) is grazing; below 0.5 it faces
# into the surface. The rasteriser and both counts follow aeon-unity-tools' hp_to_lp_pbr_bake.py (MIT).
GRAZING_Z = 0.65


def _raster(uv, size, owner, look, overlaps):
    """Rasterises one look's UV triangles ((T, 3, 2), 0..1) at size x size texel centres into owner (look index per
    texel, -1 empty; rows bottom-up as Blender's pixels). Texels strictly inside a triangle that another triangle
    already holds are counted into overlaps[look] (triangles sharing an edge never count). Returns this look's mask."""
    mask = numpy.zeros((size, size), bool)
    tri_owner = numpy.full((size, size), -1, numpy.int64)
    points = uv * size
    for t, p in enumerate(points):
        x0, x1 = max(int(math.floor(p[:, 0].min())), 0), min(int(math.ceil(p[:, 0].max())), size)
        y0, y1 = max(int(math.floor(p[:, 1].min())), 0), min(int(math.ceil(p[:, 1].max())), size)
        if x1 <= x0 or y1 <= y0:
            continue
        xs = numpy.arange(x0, x1) + 0.5
        ys = (numpy.arange(y0, y1) + 0.5)[:, None]
        a, b, c = p
        w0 = (c[0] - b[0]) * (ys - b[1]) - (c[1] - b[1]) * (xs - b[0])
        w1 = (a[0] - c[0]) * (ys - c[1]) - (a[1] - c[1]) * (xs - c[0])
        w2 = (b[0] - a[0]) * (ys - a[1]) - (b[1] - a[1]) * (xs - a[0])
        strict = ((w0 > 0) & (w1 > 0) & (w2 > 0)) | ((w0 < 0) & (w1 < 0) & (w2 < 0))
        held = (tri_owner[y0:y1, x0:x1] >= 0) | (owner[y0:y1, x0:x1] >= 0)
        overlaps[look] = overlaps.get(look, 0) + int((strict & held).sum())
        tri_owner[y0:y1, x0:x1][strict] = t
        mask[y0:y1, x0:x1] |= strict
    owner[mask] = look
    return mask


def map_checks(lows, normal_image, size):
    """What the bake left in each look's own texels: how many tangent normals face into the surface or graze it (a
    ray that hit a wrong surface or the back of one; a fold the reduction bridged), and how many texels two triangles
    share in the atlas (overlapping charts bake one over the other). Into MAP_CHECKS by look; printed per look."""
    normal = pixels(normal_image).reshape(normal_image.size[1], normal_image.size[0], 4)
    if normal.shape[0] != size:
        size = normal.shape[0]
    owner = numpy.full((size, size), -1, numpy.int64)
    overlaps = {}
    for index, low in enumerate(lows):
        layer = low.data.uv_layers.get("atlas")
        if layer is None:
            continue
        mesh = low.data
        mesh.calc_loop_triangles()
        loops = numpy.empty(len(mesh.loop_triangles) * 3, numpy.int64)
        mesh.loop_triangles.foreach_get("loops", loops)
        coords = numpy.empty(len(mesh.loops) * 2, numpy.float32)
        layer.data.foreach_get("uv", coords)
        uv = coords.reshape(-1, 2)[loops].reshape(-1, 3, 2).astype(numpy.float64)
        mask = _raster(uv, size, owner, index, overlaps)
        z = normal[..., 2][mask]
        texels = max(1, int(mask.sum()))
        MAP_CHECKS[low.name] = {
            "normal_into_surface_pct": round(float((z < 0.5).sum()) / texels * 100, 3),
            "normal_grazing_pct": round(float((z < GRAZING_Z).sum()) / texels * 100, 3),
            "uv_overlap_texels": overlaps.get(index, 0),
            "atlas_texels": int(mask.sum()),
        }
        print("MAPCHECK", low.name, MAP_CHECKS[low.name])


def make_asset(name, builder, size, coll, glow=False, cavity_distance=0.05, masks=True, lods=(0.5, 0.22),
               lod_mode='decimate', collider=False, alpha=False, solid_region=(0.0, 0.0, 1.0, 1.0), unwrap='smart',
               after_bake=None):
    """Build an asset's variants, bake them into one atlas and export them, each with its levels of detail
    ("<variant> LOD1", "LOD2", at the ratios in lods) and, with collider, a convex "<variant> Collider".

    builder(coll) returns the variants (lows), or (lows, highs) to bake sculpted highs onto them, or a dict with
    "lows", "highs", "cards" (one card object per variant, already UV'd onto the sprite sheet, joined to its variant
    after the bake) and "sheet" (the flat sprite sheet baked with the lows, then dropped). solid_region is where the
    lows' own islands go, so the sheet can have the rest. after_bake(variants) runs on the baked variants before their
    levels of detail are made (a cart's wheels are moved onto their hubs there)."""
    built = builder(coll)
    if isinstance(built, dict):
        lows, highs = built["lows"], built.get("highs", [])
        cards, sheet = built.get("cards", []), built.get("sheet")
    else:
        lows, highs = built if isinstance(built, tuple) else (built, [])
        cards, sheet = [], None
    atlas_uvs(lows, margin=0.006 if highs else 0.003, region=solid_region, unwrap=unwrap, size=size)
    for low in lows:
        TEXEL_DENSITY[low.name] = round(texel_density([low], size), 1)
    colour = []
    if unwrap == 'source' and highs:
        # A look that kept its source charts reads its colour off a copy of itself in the source material (see bake()).
        for low in lows:
            if SEEN_ATTRIBUTE in low.data.attributes and low.data.uv_layers.get("grain") is not None:
                copy = low.copy()
                copy.data = low.data.copy()
                copy.name = copy.data.name = f"{low.name} (colour)"
                for c in low.users_collection:
                    c.objects.link(copy)
                colour.append(copy)
            else:
                colour.append(None)
    ground = ground_for_ao(coll)
    # The variants share the origin: spread them out for the bake so they don't shade each other.
    for i, low in enumerate(lows):
        low.location.x = i * 5.0
        if highs:
            highs[i].location.x = i * 5.0
        if i < len(colour) and colour[i] is not None:
            colour[i].location.x = i * 5.0
    if sheet is not None:
        sheet.location = (-20.0, 0.0, 30.0)  # flat, high and far from everything, so nothing shades it
    images = bake(name, lows + ([sheet] if sheet else []), highs, size, ground, glow=glow,
                  cavity_distance=cavity_distance, masks=masks, alpha=alpha, colour_sources=colour or None)
    try:
        map_checks(lows, images["Normal"], size)
    except Exception as exc:  # a check must not cost the ingest
        print("MAPCHECK failed:", exc)
    for copy in colour:
        if copy is not None:
            mesh = copy.data
            bpy.data.objects.remove(copy)
            bpy.data.meshes.remove(mesh)
    for low in lows:
        low.location.x = 0.0
    bpy.data.objects.remove(ground)
    for high in highs:
        bpy.data.objects.remove(high)
    if sheet is not None:
        bpy.data.objects.remove(sheet)
    variants = []
    for i, low in enumerate(lows):
        if i < len(cards) and cards[i] is not None:
            kept = low.name
            low = join([low, cards[i]], kept)
        variants.append(low)
    material = baked_material(name, images)
    finish(variants, material)
    if after_bake:
        after_bake(variants)
    exported = []
    rng = random.Random(7)
    for variant in variants:
        exported.append(variant)
        levels = [lod(variant, k + 1, ratio, lod_mode, rng) for k, ratio in enumerate(lods)]
        exported.extend(levels)
        if collider:
            exported.append(hull(levels[-1] if levels else variant, f"{variant.name} Collider"))
        for level in levels:
            level.hide_render = True
    for obj in exported:
        if "sh_card" in obj.data.attributes:
            obj.data.attributes.remove(obj.data.attributes["sh_card"])
    export(exported, name)
    for obj in exported:
        if obj.name.endswith("Collider"):
            obj.hide_render = True
    return variants


# ----- Preview ------------------------------------------------------------------------------------------------------

def stage(rows, spacing=0.85, row_spacing=1.25):
    """The variants in rows on a meadow, under a low sun. rows: lists of objects, or (objects, spacing) pairs."""
    scene = bpy.context.scene
    y = 0.0
    for row in rows:
        objects, gap = row if isinstance(row, tuple) else (row, spacing)
        for i, obj in enumerate(objects):
            obj.location = ((i - (len(objects) - 1) / 2) * gap, y, 0)
        y -= max(row_spacing, gap * 0.8)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=30.0)
    ground = mesh_object("Meadow", bm, collection("Preview"))
    grass, tree, bsdf = new_material("Meadow")
    noise_node = node(tree, "ShaderNodeTexNoise", (-400, 0), Scale=6.0, Detail=8.0)
    colours = ramp(tree, (-150, 0), [(0.3, (0.1, 0.13, 0.04)), (0.7, (0.2, 0.22, 0.07))])
    tree.links.new(noise_node.outputs["Fac"], colours.inputs["Fac"])
    tree.links.new(colours.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.95
    ground.data.materials.append(grass)
    bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), math.radians(10), math.radians(-40)))
    sun = bpy.context.active_object
    sun.data.energy = 3.5
    sun.data.angle = math.radians(3)
    world = bpy.data.worlds.new("Sky")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.65, 0.8, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
    return -y


def camera(location, target, lens=50):
    bpy.ops.object.camera_add(location=location)
    cam = bpy.context.active_object
    cam.rotation_euler = (Vector(target) - Vector(location)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = lens
    bpy.context.scene.camera = cam
    return cam


def render(path, width, height):
    scene = bpy.context.scene
    use_gpu(scene)
    scene.cycles.samples = 96
    scene.cycles.use_denoising = True
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.render.film_transparent = False
    scene.view_settings.view_transform = 'AgX'
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
