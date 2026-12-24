"""Runs the add-on in Blender without a window: python tools/test_blender.py (needs the bpy module). Checks the files it makes and that a scene is left as it was."""
import json, math, os, shutil, sys, tempfile
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Blender"))
sys.dont_write_bytecode = True
import bpy
import numpy as np
import mocap2d
from mocap2d import export, figure

def _stop(*problem):
    import traceback
    traceback.print_exception(*problem)
    sys.stderr.flush()
    os._exit(1)
sys.excepthook = _stop
mocap2d.register()
out = os.environ.get("OUT") or tempfile.mkdtemp()
shutil.rmtree(out, ignore_errors=True)
for d in ("Assets", "ProjectSettings"):
    os.makedirs(os.path.join(out, d))
home = os.path.join(out, "Assets", "My 2D Mocap", "From Blender")
os.makedirs(home)
with open(os.path.join(home, "My Sizes.txt"), "w") as f:
    f.write('{ "tall": 1.8, "pixels": 64 }')

bpy.ops.mocap2d.starter()
scene = bpy.context.scene
s = scene.mocap2d
rig = bpy.context.active_object
s.project = os.path.join(out, "Assets")
assert s.pixels == 64 and not s.problem, s.said

def snap():
    meshes = [o for o in scene.objects if o.type == 'MESH']
    return (scene.render.engine, scene.render.filepath, scene.render.resolution_x, scene.render.film_transparent, scene.camera.name, scene.view_settings.view_transform, scene.frame_current,
            len(bpy.data.materials), len(bpy.data.objects), len(bpy.data.cameras), scene.display.shading.light, rig.animation_data.action.name,
            [len(o.modifiers) for o in meshes], [len(o.data.materials) for o in meshes], [tuple(m.diffuse_color) for m in bpy.data.materials])

def tick(*names):
    for a in bpy.data.actions:
        a.mocap2d_send = a.name in names

def files(*where):
    return sorted(os.listdir(os.path.join(home, *where)))

# Every move, as pictures and as movement.
before = snap()
s.send_movement = True
bpy.ops.mocap2d.send()
assert not s.problem, s.said
assert snap() == before
assert files("Hero") == ["Attack", "Idle", "Jump", "Movement", "Run", "Walk"]
for move, count in (("Idle", 24), ("Walk", 12), ("Run", 8), ("Jump", 14), ("Attack", 11)):
    note = json.load(open(os.path.join(home, "Hero", move, move + ".json")))
    assert note["count"] == count == len(files("Hero", move)) - 1, (move, note, files("Hero", move))
    assert note["loop"] == (move in ("Idle", "Walk", "Run"))
    for i in range(count):
        p = export._read(os.path.join(home, "Hero", move, f"{move} {i + 1:03d}.png"))
        assert p.shape[:2] == (note["height"], note["width"])
        a = p[..., 3]
        # Nothing is cut off, and the lowest foot is on the floor (the line is a little lower).
        assert a[0].max() < .5 and a[-1].max() < .5 and a[:, 0].max() < .5 and a[:, -1].max() < .5, (move, i)
        lowest = np.nonzero(a.max(axis=1) > .5)[0][0] / note["pixelsPerMeter"] - note["pivotY"] * note["height"] / note["pixelsPerMeter"]
        assert -.05 < lowest < (.12 if move == "Run" else .06), (move, i, lowest)

# The movement files say the same as Blender: read one back and compare where every joint is.
figure.use_action(rig, bpy.data.actions["Attack"])
truth = {}
for f in (0, 8, 11, 20):
    scene.frame_set(f)
    truth[f] = {b.name: (rig.matrix_world @ b.head).copy() for b in rig.pose.bones}
bpy.ops.import_anim.bvh(filepath=os.path.join(home, "Hero", "Movement", "Attack.bvh"), axis_forward='-Z', axis_up='Y', frame_start=0, rotate_mode='NATIVE')
back = bpy.context.active_object
for f, bones in truth.items():
    scene.frame_set(f + 1) # Blender puts the first frame of a BVH file on frame 1
    for name, at in bones.items():
        d = ((back.matrix_world @ back.pose.bones[name].head) - at).length
        assert d < .002, (f, name, d)
bpy.data.objects.remove(back, do_unlink=True)
bpy.context.view_layer.objects.active = rig

# Fewer pictures than before: the ones left over go away, and other files stay.
tick("Attack")
open(os.path.join(home, "Hero", "Attack", "mine.txt"), "w").close()
s.send_movement, s.fps, s.look, s.angle = False, '8', 'SCENE', 25
scene.render.engine = 'BLENDER_WORKBENCH'
bpy.ops.mocap2d.send()
assert not s.problem and files("Hero", "Attack") == [f"Attack {i:03d}.png" for i in range(1, 9)] + ["Attack.json", "mine.txt"], files("Hero", "Attack")
s.look, s.angle = 'PAINTED', 0

# Pages, twice: the first ones aren't touched.
s.pages, s.pixels = out, 16
bpy.ops.mocap2d.pages()
bpy.ops.mocap2d.pages()
assert os.path.isdir(os.path.join(out, "Pages to draw over 2")) and json.load(open(os.path.join(out, "Pages to draw over", "Hero", "Attack", "Attack.json")))["kind"] == "page"
assert export._read(os.path.join(out, "Pages to draw over", "Hero", "Attack", "Attack 001.png"))[..., 3].min() == 1

# Problems are said in words.
s.project = os.path.join(out, "ProjectSettings")
assert s.problem
s.project = out

# Somebody else's character: tiny, turned, in the air, far away, walks off, with a name that can't be a file.
rig.name, rig.scale, rig.rotation_euler, rig.location = "My: Knight", (.01,) * 3, (0, 0, 2.3), (5, 3, 2)
tick("Run")
figure.use_action(rig, bpy.data.actions["Run"])
hips = rig.pose.bones["Hips"]
for f in range(0, 17, 2):
    scene.frame_set(f)
    hips.location.z = f / 16 * 3
    hips.keyframe_insert("location", frame=f)
s.tall = 2.4
for _ in range(2):
    bpy.ops.mocap2d.fit()
    p = mocap2d._character(bpy.context)
    rig.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    z = p.points()[:, 2]
    rig.data.pose_position = 'POSE'
    assert abs(z.min()) < .001 and abs(z.max() - 2.4) < .001, (z.min(), z.max())
s.pixels, s.fps = 64, '12'
bpy.ops.mocap2d.send()
assert not s.problem, s.said
note = json.load(open(os.path.join(home, "My  Knight", "Run", "Run.json")))
assert note["width"] / note["pixelsPerMeter"] < 4.5, note # it stays in the middle, so the pictures aren't wide
bpy.ops.mocap2d.look()

# A character without a skeleton.
bpy.ops.mesh.primitive_uv_sphere_add(radius=.5, location=(9, 0, .5))
ball = bpy.context.active_object
ball.name = "Slime"
for f, size in ((0, (1, 1, 1)), (6, (1.3, 1.3, .6)), (12, (1, 1, 1))):
    ball.scale = size
    ball.keyframe_insert("scale", frame=f)
ball.animation_data.action.name = "Bounce"
ball.animation_data.action.use_cyclic = True
s.tall = .8
bpy.ops.mocap2d.fit()
bpy.ops.mocap2d.send()
assert not s.problem and len(files("Slime", "Bounce")) == 7, s.said
print("All good in Blender", bpy.app.version_string, flush=True)
mocap2d.unregister()
os._exit(0)
