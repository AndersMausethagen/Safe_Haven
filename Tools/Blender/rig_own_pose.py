"""Rigs a generated creature in the pose it was made in, for bodies Make-It-Animatable (rig_mia.py) can't put in a T-pose: the Old
Moss Troll (a deep stoop, its head in front of its chest) and the Trollkjerring V2 (a cape and skirt against the arms). 2026-12-12:
the predicted T-pose bent the moss troll's head over backwards and drew its beard out in sheets, and folk_creatures.py then cut 489
and 725 stretched faces out of the two. Nothing is stretched here: the mesh keeps its own pose, the joints are placed by hand
(JOINTS), and Unity is told what a T-pose of that skeleton is (AgentScripts/SetCreatureBody.cs, the avatar's skeleton description).

Weights: LocalSpawn's geodesic voxel binding (distance through the body, D:/ComfyUI/agent/rig_weights.py), then what distance can't
know (weights_for): a beard and a nose are the head's though they hang on the chest, the tree stands on the back, a skirt hangs from
the hips and follows the thighs a little, a cape hangs from the back and not from the arms it lies against (told apart from skin by
its grey).

Run with LocalSpawn's Python from the project root:
  D:/ComfyUI/.venv/Scripts/python.exe Tools/Blender/rig_own_pose.py <out folder> [Name ...]
It reads Tools/LocalSpawn/Creatures/<Name>/A/model/<Name>.glb (game_ready.make's reduced model; its maps beside it) and writes
<out folder>/<Name>/<Name>.fbx with the maps, to be copied to Assets/_Project/Art/Enemies/Downloaded/<Name>.
"""
import glob
import os
import shutil
import subprocess
import sys

import numpy as np

AGENT = "D:/ComfyUI/agent"
PREFIX = "mixamorig:"
SOURCE = "Tools/LocalSpawn/Creatures"

# Metres, the creature's left on +X, facing -Y, Z up, feet on 0, at its full height.
JOINTS = {
    "OldMossTroll": dict(
        height=5.3,
        spine=[(0, 1.0, 1.75), (0, 1.2, 2.29), (0, 1.05, 2.85), (0, .65, 3.2), (0, .2, 3.15), (0, -.35, 2.95)], top=(0, -.8, 3.75),
        clavicle=(.35, .6, 3.25), arm=[(1.3, .67, 3.36), (1.85, .54, 2.15), (2.08, .33, 1.45), (2.2, .2, .8)],
        leg=[(.65, 1.0, 1.75), (.9, .65, 1.2), (1.0, .94, .48), (1.05, .2, .15), (1.08, -.1, .12)]),
    "TrollkjerringV2": dict(
        height=1.9,
        spine=[(0, .07, .70), (0, .1, .88), (0, .1, 1.07), (0, .07, 1.25), (0, .0, 1.38), (0, -.12, 1.48)], top=(0, -.15, 1.86),
        clavicle=(.09, .05, 1.33), arm=[(.36, .05, 1.32), (.62, 0, 1.09), (.79, -.05, .94), (.9, -.1, .78)],
        leg=[(.19, .08, .66), (.28, .06, .38), (.28, .17, .13), (.29, -.05, .05), (.3, -.15, .04)]),
}


def bones_of(name):
    joints, bones = JOINTS[name], []

    def add(bone, head, tail, parent):
        at = next(i for i, b in enumerate(bones) if b["name"] == PREFIX + parent) if parent else -1
        bones.append(dict(name=PREFIX + bone, parent=at, head=[float(x) for x in head], tail=[float(x) for x in tail], roll=0.0))
        return bone

    spine, parent = joints["spine"], None
    for k, bone in enumerate(["Hips", "Spine", "Spine1", "Spine2", "Neck"]):
        parent = add(bone, spine[k], spine[k + 1], parent)
    add("Head", spine[5], joints["top"], "Neck")
    for side, sign in (("Left", 1), ("Right", -1)):
        arm = [(q[0] * sign, q[1], q[2]) for q in joints["arm"]]
        leg = [(q[0] * sign, q[1], q[2]) for q in joints["leg"]]
        clavicle = joints["clavicle"]
        parent = add(side + "Shoulder", (clavicle[0] * sign, clavicle[1], clavicle[2]), arm[0], "Spine2")
        for k, bone in enumerate(["Arm", "ForeArm", "Hand"]):
            parent = add(side + bone, arm[k], arm[k + 1], parent)
        parent = "Hips"
        for k, bone in enumerate(["UpLeg", "Leg", "Foot", "ToeBase"]):
            parent = add(side + bone, leg[k], leg[k + 1], parent)
    return bones


def smoothstep(low, high, x):
    t = np.clip((x - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def distance_to_line(verts, points):
    best = np.full(len(verts), np.inf)
    for a, b in zip(points[:-1], points[1:]):
        a, b = np.array(a, float), np.array(b, float)
        axis = b - a
        t = np.clip((verts - a) @ axis / (axis @ axis), 0, 1)
        best = np.minimum(best, np.linalg.norm(verts - a - t[:, None] * axis, axis=1))
    return best


def weights_for(name, verts, faces, bones, colour):
    import rig_weights
    from scipy.spatial import cKDTree
    index = {b["name"][len(PREFIX):]: i for i, b in enumerate(bones)}
    W = rig_weights.geodesic_voxel(verts, faces, bones, resolution=150, falloff=4.0, k=6)
    x, y, z = verts.T
    joints = JOINTS[name]

    def blend(weights, share, to):
        return weights * (1 - share[:, None]) + to * share[:, None]

    def only(bone):
        out = np.zeros_like(W)
        out[:, index[bone]] = 1
        return out

    if name == "OldMossTroll":
        # The whole head with its nose and beard: what stands in front of the chest between the arms.
        low, high, up = 1 - smoothstep(.0, .35, y), 1 - smoothstep(-.45, .2, y), smoothstep(2.6, 3.2, z)
        head = (low * (1 - up) + high * up) * (1 - smoothstep(.85, 1.15, np.abs(x))) * smoothstep(.9, 1.1, z)
        neck, chest = index["Neck"], index["Spine2"]
        W[:, chest] += W[:, neck] * .5
        W[:, neck] *= .5
        W = blend(W, head, only("Head"))
        W = blend(W, smoothstep(4.3, 4.5, z) * (np.abs(x) < .9) * (y > -.7), only("Spine2"))  # the tree on its back
        return rig_weights.clean(W, faces, smooth_passes=5)

    side = np.abs(x)
    mirrored = np.c_[side, y, z]
    off_arm = smoothstep(.13, .21, distance_to_line(mirrored, [(.2, .05, 1.32)] + joints["arm"] + [(1., -.12, .6)]))
    off_arm *= 1 - smoothstep(.57, .63, side) * (z > .6)  # the thumb is the hand's
    leg = np.where(z < .34, 1 - smoothstep(.10, .13, distance_to_line(mirrored, joints["leg"])), 0)
    foot = 1 - smoothstep(.16, .2, z)
    leg = np.maximum(leg, np.where(y < .3, foot, 0))
    # Skirt, belt and cape: from the back's bones by height, the hem following the thighs (the cape less than the skirt).
    body = np.zeros_like(W)
    heights, names = [0, .68, .83, .98, 1.15, 1.35], ["Hips", "Hips", "Spine", "Spine1", "Spine2", "Spine2"]
    for i, bone in enumerate(names):
        one = np.zeros(len(names))
        one[i] = 1
        body[:, index[bone]] += np.interp(z, heights, one)
    thighs = np.zeros_like(W)
    left = smoothstep(-.12, .12, x)
    thighs[:, index["LeftUpLeg"]], thighs[:, index["RightUpLeg"]] = left, 1 - left
    body = blend(body, (1 - smoothstep(.2, .66, z)) * (.75 - .4 * smoothstep(.16, .3, y)), thighs)
    # The cape: grey cloth, where the skin is green and the dress brown; never the arm itself.
    saturation = (colour.max(1) - colour.min(1)) / np.maximum(colour.max(1), .02)
    on_arm = (side > .40) & (distance_to_line(mirrored, joints["arm"]) < .125) & (y < .13)
    cloth = ((saturation < .17) & (side < .62) & (y > -.12) & ~on_arm).astype(float)
    near = rig_weights.adjacency(faces, len(verts))
    count = np.maximum(np.asarray(near.sum(1)).ravel(), 1)
    for _ in range(3):
        cloth = .4 * cloth + .6 * (near @ cloth) / count
    cape = np.maximum(smoothstep(.13, .24, y) * (1 - smoothstep(.56, .62, side)), smoothstep(.35, .6, cloth))
    W = blend(W, np.maximum(off_arm * (1 - smoothstep(1.12, 1.3, z)), cape * (1 - smoothstep(1.2, 1.5, z))) * (1 - leg), body)
    head = distance_to_line(mirrored, [(0, -.2, 1.5), (0, -.15, 1.8)])
    W = blend(W, (1 - smoothstep(.33, .4, head)) * smoothstep(1.36, 1.46, z) * (1 - smoothstep(.15, .28, y)), only("Head"))
    # The cape's two faces and what lies just under it move as one: averaged in space, not along the surface.
    tree = cKDTree(verts)
    for _ in range(3):
        around = np.array([W[i].mean(0) for i in tree.query_ball_point(verts, .09)])
        W = blend(W, smoothstep(.08, .16, y) * (z > .2) * (1 - foot) * (1 - smoothstep(.52, .6, side)), around)
    return rig_weights.clean(W, faces, smooth_passes=4)


IN_BLENDER = '''
import sys, numpy as np, bpy
step, blend, name, texture, out = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.open_mainfile(filepath=blend)
body = bpy.data.objects["RigMesh"]
mesh = body.data
if step == "colour":
    image = bpy.data.images.load(texture)
    w, h = image.size
    pixels = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, 4)
    total, hits, uv = np.zeros((len(mesh.vertices), 3)), np.zeros(len(mesh.vertices)), mesh.uv_layers.active.data
    for face in mesh.polygons:
        middle = np.mean([uv[i].uv for i in face.loop_indices], 0)
        for i, v in zip(face.loop_indices, face.vertices):  # a little inside the corner, off the seam's edge
            at = np.array(uv[i].uv) * .6 + middle * .4
            total[v] += pixels[int(at[1] * h) % h, int(at[0] * w) % w, :3]
            hits[v] += 1
    np.save(out, total / np.maximum(hits, 1)[:, None])
else:
    armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh.materials.clear()
    mesh.materials.append(bpy.data.materials.new(name))
    for face in mesh.polygons:
        face.material_index = 0
    # A tuft's two faces share their tip since the seams were welded, and one normal between them shades one side black:
    # normals made again, split where the surface turns more than 75 degrees.
    if mesh.has_custom_normals:
        bpy.context.view_layer.objects.active = body
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=1.309)
    body.name = mesh.name = name
    armature.name = "Armature"
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    armature.select_set(True)
    bpy.context.view_layer.objects.active = armature
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={"ARMATURE", "MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
                             armature_nodetype="NULL", bake_anim=False, mesh_smooth_type="OFF", use_mesh_modifiers=False,
                             path_mode="STRIP", embed_textures=False)
'''


def make(name, out):
    import export_3d
    import rig_session
    model = os.path.abspath(os.path.join(SOURCE, name, "A", "model"))
    folder = os.path.join(os.path.abspath(out), name)
    os.makedirs(folder, exist_ok=True)
    session = rig_session.RigSession.create(os.path.join(model, name + ".glb"), root=os.path.join(folder, "_session"),
                                            height_m=JOINTS[name]["height"])
    script = session.path("in_blender.py")
    with open(script, "w", encoding="utf-8") as f:
        f.write(IN_BLENDER)

    def blender(step, target):
        done = subprocess.run([export_3d.find_blender(), "-b", "--factory-startup", "--python-exit-code", "1", "--python", script, "--",
                               step, session.path("work.blend"), name, os.path.join(model, name + "_BaseColor.png"), target],
                              capture_output=True, text=True)
        if done.returncode != 0 or not os.path.isfile(target):
            raise RuntimeError(f"Blender failed at '{step}':\n{done.stdout[-2000:]}\n{done.stderr[-2000:]}")

    blender("colour", session.path("colour.npy"))
    verts, faces = session.mesh()
    bones = bones_of(name)
    session.write_skeleton(bones)
    session.write_weights([b["name"] for b in bones], weights_for(name, verts, faces, bones, np.load(session.path("colour.npy"))))
    session.blender("apply", method="weights", skeleton=session.path("skeleton.json"), weights=session.path("weights.npz"))
    report, _ = session.check("humanoid")
    blender("fbx", os.path.join(folder, name + ".fbx"))
    for texture in glob.glob(os.path.join(model, name + "_*.png")):
        shutil.copyfile(texture, os.path.join(folder, os.path.basename(texture)))
    print(f"{name}: {len(faces)} triangles, {len(bones)} bones, pose score {report['score']} (0 best), "
          f"{report['unskinned']} unweighted -> {folder}")


if __name__ == "__main__":
    sys.path.insert(0, AGENT)
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    for creature in sys.argv[2:] or JOINTS:
        make(creature, sys.argv[1])
