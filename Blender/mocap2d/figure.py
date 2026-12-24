"""The starter scene: a figure of 1.8 meters with five example moves, a wall with a meter grid, and a camera from the side."""
import math

import bpy
from mathutils import Matrix, Vector

TALL = 1.8
FPS = 24

# name, parent, where it starts, where it ends. The figure looks towards -Y, as most Blender characters do. Left is +X.
_MIDDLE = [
    ("Hips", None, (0, 0, .95), (0, 0, 1.08)),
    ("Spine", "Hips", (0, 0, 1.08), (0, 0, 1.25)),
    ("Chest", "Spine", (0, 0, 1.25), (0, 0, 1.48)),
    ("Neck", "Chest", (0, 0, 1.48), (0, 0, 1.56)),
    ("Head", "Neck", (0, 0, 1.56), (0, 0, 1.80)),
]
_SIDE = [
    ("UpperArm", "Chest", (.19, 0, 1.44), (.23, 0, 1.17)),
    ("Forearm", "UpperArm", (.23, 0, 1.17), (.24, -.02, .92)),
    ("Hand", "Forearm", (.24, -.02, .92), (.24, -.03, .76)),
    ("Thigh", "Hips", (.10, 0, .93), (.10, -.01, .50)),
    ("Shin", "Thigh", (.10, -.01, .50), (.10, .01, .09)),
    ("Foot", "Shin", (.10, .01, .09), (.10, -.11, .03)),
    ("Toes", "Foot", (.10, -.11, .03), (.10, -.19, .03)),
]


def bones():
    for name, parent, a, b in _MIDDLE:
        yield name, parent, Vector(a), Vector(b)
    for side, sign in (("L", 1), ("R", -1)):
        for name, parent, a, b in _SIDE:
            up = parent if parent in ("Chest", "Hips") else f"{parent}.{side}"
            yield f"{name}.{side}", up, Vector((a[0] * sign, a[1], a[2])), Vector((b[0] * sign, b[1], b[2]))


def _skeleton(collection):
    data = bpy.data.armatures.new("Hero")
    rig = bpy.data.objects.new("Hero", data)
    collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent, a, b in bones():
        bone = data.edit_bones.new(name)
        bone.head, bone.tail = a, b
        # Every bone's own X points to the figure's left, so that turning around X always bends it forwards or backwards.
        along = (b - a).normalized()
        bone.align_roll(Vector((1, 0, 0)).cross(along))
        if parent:
            bone.parent = data.edit_bones[parent]
            bone.use_connect = (data.edit_bones[parent].tail - a).length < .001
    bpy.ops.object.mode_set(mode='OBJECT')
    data.display_type = 'STICK'
    rig.show_in_front = True
    for bone in rig.pose.bones:
        bone.rotation_mode = 'XYZ'
    return rig


# ---------------------------------------------------------------- the body

_COLOURS = {
    "Skin": (.80, .52, .36), "Tunic": (.16, .36, .48), "Trousers": (.20, .17, .24), "Boots": (.24, .13, .08),
    "Hair": (.35, .10, .05), "Scarf": (.75, .16, .12), "Blade": (.70, .76, .82), "Grip": (.30, .19, .08),
}


def material(name):
    full = f"Hero {name}"
    m = bpy.data.materials.get(full) or bpy.data.materials.new(full)
    colour = (*_COLOURS[name], 1)
    m.diffuse_color = colour
    if m.node_tree is None:
        m.use_nodes = True
    for node in m.node_tree.nodes:
        if node.type == 'BSDF_PRINCIPLED':
            node.inputs["Base Color"].default_value = colour
            node.inputs["Roughness"].default_value = .8
    return m


class _Clay:
    """Collects simple round shapes into one mesh, each fixed to one bone."""

    def __init__(self):
        self.points, self.faces, self.groups, self.paint, self.colours = [], [], {}, [], []

    def tube(self, bone, colour, rings, around=16):
        """rings: (centre, half width to the side, half width along `front`, front). Closed at both ends."""
        if colour not in self.colours:
            self.colours.append(colour)
        first = len(self.points)
        side = Vector((1, 0, 0))
        for centre, wide, deep, front in rings:
            for i in range(around):
                a = i * math.tau / around
                self.points.append(Vector(centre) + side * math.cos(a) * wide + Vector(front) * math.sin(a) * deep)
        made = []
        for r in range(len(rings) - 1):
            for i in range(around):
                n = (i + 1) % around
                made.append((first + r * around + i, first + r * around + n, first + (r + 1) * around + n, first + (r + 1) * around + i))
        made.append(tuple(first + i for i in reversed(range(around))))
        made.append(tuple(first + (len(rings) - 1) * around + i for i in range(around)))
        self.faces += made
        self.paint += [self.colours.index(colour)] * len(made)
        self.groups.setdefault(bone, []).extend(range(first, len(self.points)))

    def limb(self, bone, colour, a, b, start, end, middle=None):
        """A rounded limb from a to b."""
        a, b = Vector(a), Vector(b)
        way = (b - a).normalized()
        front = way.cross(Vector((1, 0, 0))).normalized()
        middle = (start + end) * .5 if middle is None else middle
        rings = []
        for t in (-1, -.85, -.5, 0):
            r = start * math.sqrt(max(0, 1 - t * t))
            rings.append((a + way * start * t, max(r, .001), max(r, .001), front))
        rings.append((a.lerp(b, .35), middle, middle, front))
        for t in (0, .5, .85, 1):
            r = end * math.sqrt(max(0, 1 - t * t))
            rings.append((b + way * end * t, max(r, .001), max(r, .001), front))
        self.tube(bone, colour, rings)

    def ball(self, bone, colour, centre, wide, deep, high, steps=9):
        rings = []
        for i in range(steps + 1):
            a = -math.pi / 2 + math.pi * i / steps
            r = max(.01, math.cos(a))
            rings.append((Vector(centre) + Vector((0, 0, math.sin(a) * high)), wide * r, deep * r, (0, 1, 0)))
        self.tube(bone, colour, rings)

    def finish(self, name, collection, rig):
        import bmesh
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        for c in self.colours:
            mesh.materials.append(material(c))
        mesh.polygons.foreach_set("material_index", self.paint)
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
        b = bmesh.new()
        b.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
        b.to_mesh(mesh)
        b.free()
        o = bpy.data.objects.new(name, mesh)
        collection.objects.link(o)
        for bone, points in self.groups.items():
            o.vertex_groups.new(name=bone).add(points, 1.0, 'REPLACE')
        o.parent = rig
        o.modifiers.new("Skeleton", 'ARMATURE').object = rig
        return o


def _body(collection, rig):
    at = {n: (a, b) for n, _, a, b in bones()}
    c = _Clay()
    y = (0, 1, 0)
    c.tube("Hips", "Tunic", [((0, 0, .80), .165, .125, y), ((0, 0, .84), .17, .13, y), ((0, 0, .95), .15, .115, y), ((0, 0, 1.06), .125, .10, y), ((0, 0, 1.10), .11, .09, y)])
    c.tube("Spine", "Tunic", [((0, 0, 1.04), .11, .09, y), ((0, 0, 1.08), .125, .10, y), ((0, 0, 1.2), .135, .105, y), ((0, 0, 1.28), .13, .10, y)])
    c.tube("Chest", "Tunic", [((0, 0, 1.18), .12, .095, y), ((0, 0, 1.24), .14, .11, y), ((0, 0, 1.36), .165, .12, y), ((0, 0, 1.45), .15, .10, y), ((0, 0, 1.50), .07, .06, y)])
    c.tube("Hips", "Grip", [((0, 0, 1.015), .137, .112, y), ((0, 0, 1.02), .147, .12, y), ((0, 0, 1.055), .142, .117, y), ((0, 0, 1.06), .13, .108, y)])
    c.limb("Neck", "Skin", (0, 0, 1.46), (0, 0, 1.58), .05, .05)
    c.ball("Chest", "Scarf", (0, -.005, 1.50), .10, .095, .045)
    c.ball("Head", "Skin", (0, -.012, 1.665), .088, .102, .118)
    c.ball("Head", "Skin", (0, -.118, 1.65), .016, .022, .022)
    c.ball("Head", "Hair", (0, .022, 1.70), .098, .106, .10)
    c.ball("Head", "Hair", (0, .115, 1.66), .05, .05, .085)
    for s in ("L", "R"):
        g = lambda n: at[f"{n}.{s}"]
        c.limb(f"UpperArm.{s}", "Tunic", *g("UpperArm"), .062, .046)
        c.limb(f"Forearm.{s}", "Skin", *g("Forearm"), .044, .034, .042)
        a, b = g("Hand")
        c.limb(f"Hand.{s}", "Boots", a, a.lerp(b, .7), .036, .036, .044)
        c.limb(f"Thigh.{s}", "Trousers", *g("Thigh"), .088, .058, .082)
        a, b = g("Shin")
        c.limb(f"Shin.{s}", "Trousers", a, a.lerp(b, .4), .056, .055)
        c.limb(f"Shin.{s}", "Boots", a.lerp(b, .35), b, .062, .044, .060)
        a, b = g("Foot")
        c.limb(f"Foot.{s}", "Boots", (a.x, a.y + .02, .052), (b.x, b.y, .042), .050, .040, .046)
        a, b = g("Toes")
        c.limb(f"Toes.{s}", "Boots", (a.x, a.y, .038), (b.x, b.y + .03, .032), .038, .030)
    body = c.finish("Hero body", collection, rig)

    c = _Clay()
    hand = at["Hand.R"][0].lerp(at["Hand.R"][1], .55)
    hold = lambda d: (hand.x, hand.y - d, hand.z)
    up = (0, 0, 1)
    c.tube("Hand.R", "Grip", [(hold(-.10), .014, .016, up), (hold(.09), .014, .016, up)], 8)
    c.tube("Hand.R", "Grip", [(hold(.085), .018, .085, up), (hold(.11), .018, .085, up)], 8)
    c.tube("Hand.R", "Blade", [(hold(.10), .008, .032, up), (hold(.80), .008, .026, up), (hold(.92), .001, .001, up)], 8)
    c.finish("Hero sword", collection, rig)
    return body


# ---------------------------------------------------------------- the moves
# Angles in degrees. Positive = the way that sounds right: legs, arms and elbows forwards, knees bent, torso leaning
# forwards, toes down. "up" is how high the lowest foot is, in meters.

_SIGN = {"Thigh": -1, "UpperArm": -1, "Forearm": -1, "Shin": 1, "Foot": 1, "Toes": -1, "Hand": 1}


def _legs(phase, table):
    thigh, knee, foot = table
    n = len(thigh)
    pose = {}
    for side, shift in (("R", 0), ("L", n // 2)):
        i = (phase + shift) % n
        pose |= {f"Thigh.{side}": thigh[i], f"Shin.{side}": knee[i], f"Foot.{side}": foot[i]}
    return pose


def _walking(table, arms, elbow, lean, twist, bounce):
    n = len(table[0])
    poses = []
    for i in range(n + 1):
        swing = math.cos(i * math.tau / n)
        pose = _legs(i, table)
        pose |= {"UpperArm.R": -arms * swing, "UpperArm.L": arms * swing, "Forearm.R": elbow - elbow * .25 * swing, "Forearm.L": elbow + elbow * .25 * swing,
                 "Spine": lean * .6, "Chest": lean * .4, "Head": -lean * .4, "turn": twist * swing, "up": bounce[i % n], "Hand.R": 20}
        poses.append(pose)
    return poses


_READY = {"Thigh.L": 24, "Shin.L": 26, "Foot.L": -2, "Thigh.R": -6, "Shin.R": 24, "Foot.R": -18, "Spine": 5, "Chest": 5, "Head": -3, "turn": -8,
          "UpperArm.R": -8, "Forearm.R": 48, "Hand.R": 25, "UpperArm.L": 12, "Forearm.L": 58}


def _with(**more):
    return _READY | {k.replace("_", "."): v for k, v in more.items()}


def moves():
    """name, repeats, frames of the poses, poses"""
    run = ([44, 30, 6, -20, -26, 6, 44, 56], [22, 40, 34, 14, 52, 104, 96, 48], [-8, 4, 6, 28, 42, 30, 8, -6])
    walk = ([26, 18, 4, -12, -22, -6, 18, 30], [6, 18, 10, 6, 32, 58, 44, 12], [-14, 0, 2, 8, 24, 14, 0, -12])
    yield "Idle", True, [0, 24, 48], [_READY, _with(Chest=8, Spine=6, UpperArm_R=-11, UpperArm_L=8, Forearm_L=62, Thigh_L=27, Shin_L=32, Foot_L=-5, Thigh_R=-4, Shin_R=29, Foot_R=-25), _READY]
    yield "Walk", True, list(range(0, 25, 3)), _walking(walk, 24, 28, 4, 7, [0] * 8)
    yield "Run", True, list(range(0, 17, 2)), _walking(run, 46, 82, 16, 12, [0, 0, 0, .03, .07, .0, .0, .03][:4] * 2)
    crouch = _with(Thigh_L=72, Shin_L=98, Foot_L=-28, Thigh_R=48, Shin_R=98, Foot_R=-50, Spine=20, Chest=14, Head=-12, UpperArm_R=-50, UpperArm_L=-45, Forearm_L=25, Forearm_R=25)
    rise = _with(Thigh_L=20, Shin_L=12, Foot_L=45, Thigh_R=-12, Shin_R=10, Foot_R=48, Spine=2, Chest=-4, Head=-6, UpperArm_R=95, UpperArm_L=120, Forearm_L=35, Forearm_R=40, up=.25)
    top = _with(Thigh_L=78, Shin_L=88, Foot_L=20, Thigh_R=30, Shin_R=80, Foot_R=30, Spine=12, Chest=8, Head=-8, UpperArm_R=50, UpperArm_L=70, up=.95)
    fall = _with(Thigh_L=40, Shin_L=30, Foot_L=5, Thigh_R=6, Shin_R=28, Foot_R=18, Spine=6, Chest=4, Head=10, UpperArm_R=85, UpperArm_L=105, up=.35)
    yield "Jump", False, [0, 4, 8, 12, 16, 20, 26], [_READY, crouch, rise, top, fall, crouch, _READY]
    back = _with(Thigh_L=20, Shin_L=30, Foot_L=-8, Thigh_R=-14, Shin_R=42, Foot_R=-28, Spine=-4, Chest=-4, Head=6, turn=-34, UpperArm_R=152, Forearm_R=62, Hand_R=8, UpperArm_L=40, Forearm_L=40)
    hit = _with(Thigh_L=52, Shin_L=52, Foot_L=0, Thigh_R=-30, Shin_R=14, Foot_R=18, Spine=14, Chest=10, Head=-10, turn=22, UpperArm_R=84, Forearm_R=6, Hand_R=78, UpperArm_L=-30, Forearm_L=40)
    after = _with(Thigh_L=56, Shin_L=58, Foot_L=-2, Thigh_R=-32, Shin_R=16, Foot_R=18, Spine=18, Chest=12, Head=-12, turn=32, UpperArm_R=26, Forearm_R=14, Hand_R=62, UpperArm_L=-42, Forearm_L=46)
    yield "Attack", False, [0, 6, 8, 10, 14, 20], [_READY, back, hit, after, after, _READY]


def _low(rig):
    return min((rig.matrix_world @ (rig.pose.bones[f"{b}.{s}"].tail if t else rig.pose.bones[f"{b}.{s}"].head)).z + r
               for s in "LR" for b, t, r in (("Foot", False, -.09), ("Foot", True, -.03), ("Toes", True, -.03)))


def _pose(rig, pose):
    for bone in rig.pose.bones:
        bone.rotation_euler, bone.location = (0, 0, 0), (0, 0, 0)
    for name, v in pose.items():
        if name in ("up", "turn"):
            continue
        rig.pose.bones[name].rotation_euler.x = math.radians(v * _SIGN.get(name.split(".")[0], 1))
    # The shoulders turn against the hips. The head keeps looking ahead.
    turn = math.radians(pose.get("turn", 0))
    rig.pose.bones["Chest"].rotation_euler.y = turn
    rig.pose.bones["Head"].rotation_euler.y = -turn
    bpy.context.view_layer.update()
    # The lowest foot stands on the floor.
    rig.pose.bones["Hips"].location.y = pose.get("up", 0) - _low(rig)
    bpy.context.view_layer.update()


def use_action(rig, action):
    """Puts a move on a character, also in versions of Blender where an action has slots."""
    data = rig.animation_data or rig.animation_data_create()
    data.action = action
    if action is not None and hasattr(data, "action_slot") and data.action_slot is None:
        fits = list(data.action_suitable_slots)
        if fits:
            data.action_slot = fits[0]


def _moves(rig):
    made = []
    for name, repeats, frames, poses in moves():
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        use_action(rig, action)
        for frame, pose in zip(frames, poses):
            _pose(rig, pose)
            for bone in rig.pose.bones:
                bone.keyframe_insert("rotation_euler", frame=frame, group=bone.name)
            rig.pose.bones["Hips"].keyframe_insert("location", frame=frame, group="Hips")
        # Between two poses a foot could sink into the floor a little, so the hips get a few keys more.
        for (a, low), (b, high) in zip(zip(frames, poses), zip(frames[1:], poses[1:])):
            for frame in range(a + 1, b):
                bpy.context.scene.frame_set(frame)
                up = low.get("up", 0) + (high.get("up", 0) - low.get("up", 0)) * (frame - a) / (b - a)
                off = up - _low(rig)
                if off > .004 or not (low.get("up") or high.get("up")) and abs(off) > .004:
                    hips = rig.pose.bones["Hips"]
                    hips.location.y += off
                    hips.keyframe_insert("location", frame=frame, group="Hips")
        action.use_frame_range = True
        action.frame_start, action.frame_end = frames[0], frames[-1]
        action.use_cyclic = repeats
        made.append(action)
    return made


# ---------------------------------------------------------------- the stage

def _wall(collection):
    """Lines on every meter, behind the figure. Never in a picture."""
    points, lines = [], []
    def line(a, b):
        lines.append((len(points), len(points) + 1))
        points.extend((a, b))
    back = 1.2
    for i in range(-4, 5):
        line((back, i, 0), (back, i, 5))
    for i in range(0, 6):
        line((back, -4, i), (back, 4, i))
    line((0, -4, 0), (0, 4, 0))
    mesh = bpy.data.meshes.new("Meters")
    mesh.from_pydata(points, lines, [])
    wall = bpy.data.objects.new("Meters", mesh)
    collection.objects.link(wall)
    made = [wall]
    for i in range(1, 6):
        text = bpy.data.curves.new(f"{i} m", 'FONT')
        text.body, text.size = f"{i} m", .22
        o = bpy.data.objects.new(f"{i} m", text)
        # Readable from the camera, which looks along +X.
        o.matrix_world = Matrix.Translation((back, 3.95, i + .04)) @ Matrix(((0, 0, -1), (-1, 0, 0), (0, 1, 0))).to_4x4()
        collection.objects.link(o)
        made.append(o)
    for o in made:
        o.hide_render = True
        o.hide_select = True


def starter(context):
    """Makes the starter scene. A file that's in use gets it as a new scene, so nothing of yours is touched."""
    scene = context.scene
    if any(o.name not in ("Cube", "Light", "Camera") for o in scene.objects) or bpy.data.is_saved:
        scene = bpy.data.scenes.new("2D Mocap starter")
        context.window.scene = scene
    else:
        # The three things of an empty new Blender file.
        for o in list(scene.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        scene.name = "2D Mocap starter"
    scene.unit_settings.system, scene.unit_settings.length_unit = 'METRIC', 'METERS'
    scene.render.fps, scene.render.fps_base = FPS, 1
    character = bpy.data.collections.new("Hero")
    stage = bpy.data.collections.new("Stage (not in pictures)")
    scene.collection.children.link(character)
    scene.collection.children.link(stage)
    rig = _skeleton(character)
    _body(character, rig)
    made = _moves(rig)
    _wall(stage)
    data = bpy.data.cameras.new("Side camera")
    data.type, data.ortho_scale = 'ORTHO', 6
    camera = bpy.data.objects.new("Side camera", data)
    camera.location, camera.rotation_euler = (-6, 0, 1.6), (math.pi / 2, 0, -math.pi / 2)
    stage.objects.link(camera)
    scene.camera = camera
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(-120))
    stage.objects.link(sun)
    use_action(rig, made[2])
    scene.frame_start, scene.frame_end = 0, 15
    scene.frame_set(0)
    for o in scene.objects:
        o.select_set(False)
    rig.select_set(True)
    context.view_layer.objects.active = rig
    return rig
