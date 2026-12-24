"""Pictures and movement out of Blender. Everything it changes for that is put back afterwards."""
import json
import math
import os
import re

import bpy
import numpy as np
from mathutils import Matrix, Vector

from .figure import use_action

INK = "2D Mocap ink"
UP = Vector((0, 0, 1))
IN_AIR = ("jump", "leap", "hop", "fall", "air", "somersault", "flip")


class Problem(Exception):
    """Something the user can do something about, in plain words."""


def clean(name):
    """A name that's allowed for a file. The same rule as in Unity."""
    for c in "/\\:*?\"<>|#%&{}$!'@+`=":
        name = name.replace(c, " ")
    return name.strip(" .") or "Unnamed"


# ---------------------------------------------------------------- the character

class Character:
    """A skeleton with everything that hangs on it, or one object without a skeleton."""

    def __init__(self, context, thing):
        self.context, self.scene = context, context.scene
        while thing and thing.type != 'ARMATURE' and (thing.find_armature() or thing.parent):
            up = thing.find_armature() or thing.parent
            if up.type == 'EMPTY' and up.get("mocap2d_size"):
                break
            thing = up
        if thing is None:
            raise Problem("Click your character first.")
        if thing.type == 'EMPTY':
            inside = [o for o in thing.children_recursive if o.type == 'ARMATURE']
            thing = inside[0] if inside else thing
        self.thing = thing
        self.rig = thing if thing.type == 'ARMATURE' else None
        belongs = {thing, *thing.children_recursive}
        if self.rig:
            for o in self.scene.objects:
                if o.type == 'MESH' and o.find_armature() == self.rig:
                    belongs |= {o, *o.children_recursive}
        self.meshes = [o for o in self.scene.objects if o in belongs and o.type in {'MESH', 'CURVE', 'SURFACE', 'FONT', 'META'} and not o.hide_render and not o.hide_viewport]

    @property
    def name(self):
        return clean(self.thing.name)

    def stand(self):
        o = self.thing
        while o:
            if o.get("mocap2d_size"):
                return o
            o = o.parent
        return None

    # ---- which way it looks

    def _pair(self):
        """The first bones that exist on both sides."""
        if self.rig is None:
            return None
        bones = self.rig.data.bones
        for bone in bones:
            n = bone.name
            for a, b in ((".L", ".R"), ("_L", "_R"), (".l", ".r"), ("_l", "_r"), ("Left", "Right"), ("left", "right")):
                other = n.replace(a, b) if a in ("Left", "left") else (n[:-2] + b if n.endswith(a) else n)
                if other != n and other in bones and (bone.head_local - bones[other].head_local).length > .0001:
                    return bone, bones[other]
        return None

    def front(self):
        """Where it looks, without the user's own turn. Characters without left and right bones look towards -Y."""
        pair = self._pair()
        if pair:
            m = self.rig.matrix_world
            left = (m @ pair[0].head_local) - (m @ pair[1].head_local)
            left.z = 0
            if left.length > .0001:
                return left.normalized().cross(UP).normalized()
        return Vector((0, -1, 0))

    def right(self, props):
        """The direction that's to the right in the pictures: where the character looks."""
        turn = math.radians(float(props.turn) + props.angle)
        return (Matrix.Rotation(turn, 3, 'Z') @ self.front()).normalized()

    # ---- where it is

    def points(self):
        """Every point of the character in the world, as it is now."""
        graph = self.context.evaluated_depsgraph_get()
        all_ = []
        for o in self.meshes:
            e = o.evaluated_get(graph)
            mesh = e.to_mesh()
            if mesh is None or len(mesh.vertices) == 0:
                e.to_mesh_clear()
                continue
            p = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
            mesh.vertices.foreach_get("co", p)
            e.to_mesh_clear()
            m = np.array(e.matrix_world, dtype=np.float32)
            all_.append(p.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3])
        return np.concatenate(all_) if all_ else np.zeros((0, 3), dtype=np.float32)

    def middle(self):
        """The point that carries the body: the hips, or the object itself."""
        if self.rig is None:
            return self.thing.matrix_world.translation.copy()
        bones = self.rig.pose.bones
        hips = next((b for b in bones if re.search(r"hip|pelvis", b.name, re.I) and not re.search(r"ik|ctrl|control", b.name, re.I)), None)
        hips = hips or next((b for b in bones if b.bone.use_deform), None) or (bones[0] if len(bones) else None)
        return self.rig.matrix_world @ hips.head if hips else self.rig.matrix_world.translation.copy()

    # ---- its moves

    def moves(self):
        return [a for a in bpy.data.actions if self.fits(a)]

    def fits(self, action):
        if self.rig is None:
            return self.thing.animation_data is not None and self.thing.animation_data.action == action
        bones = self.rig.data.bones
        for path in paths(action):
            m = re.match(r'pose\.bones\["(.+?)"\]', path)
            if m:
                return m.group(1) in bones
        return False


def paths(action):
    """What an action moves. Newer versions of Blender keep it in layers."""
    if getattr(action, "is_action_layered", False) or not hasattr(action, "fcurves"):
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for c in bag.fcurves:
                        yield c.data_path
    else:
        for c in action.fcurves:
            yield c.data_path


def length(action):
    a, b = action.frame_range
    return float(a), float(max(b, a))


def times(action, scene, fps):
    """The moments of the pictures. The last frame of a move that repeats is its first again, so it's left out."""
    a, b = length(action)
    seconds = (b - a) / (scene.render.fps / scene.render.fps_base)
    if action.use_cyclic:
        n = max(2, round(seconds * fps))
        return [a + (b - a) * i / n for i in range(n)]
    n = max(2, round(seconds * fps) + 1)
    return [a + (b - a) * i / (n - 1) for i in range(n)]


# ---------------------------------------------------------------- leaving everything as it was

class Keep:
    def __init__(self):
        self._undo = []

    def set(self, owner, name, value):
        old = getattr(owner, name)
        if hasattr(old, "copy") and not isinstance(old, bpy.types.ID):
            old = old.copy()
        self._undo.append(lambda: setattr(owner, name, old))
        setattr(owner, name, value)

    def later(self, what):
        self._undo.append(what)

    def back(self):
        for what in reversed(self._undo):
            try:
                what()
            except (ReferenceError, RuntimeError, AttributeError, TypeError):
                pass # it was deleted meanwhile
        self._undo.clear()


def _go(scene, t):
    scene.frame_set(math.floor(t), subframe=t - math.floor(t))


def _view_colours(material_):
    """The colour of a material, for the painted look."""
    if material_ is None or material_.node_tree is None:
        return None
    for node in material_.node_tree.nodes:
        if node.type == 'BSDF_PRINCIPLED' and not node.inputs["Base Color"].is_linked:
            return tuple(node.inputs["Base Color"].default_value)
    return None


# ---------------------------------------------------------------- pictures

def _read(path):
    image = bpy.data.images.load(path, check_existing=False)
    try:
        image.colorspace_settings.name = 'Non-Color'
        image.alpha_mode = 'STRAIGHT'
        w, h = image.size
        p = np.empty(w * h * 4, dtype=np.float32)
        image.pixels.foreach_get(p)
        return p.reshape(h, w, 4)
    finally:
        bpy.data.images.remove(image)


def _write(path, p):
    h, w = p.shape[:2]
    image = bpy.data.images.new("2D Mocap picture", w, h, alpha=True)
    try:
        image.alpha_mode = 'STRAIGHT'
        image.pixels.foreach_set(np.clip(p, 0, 1).astype(np.float32).ravel())
        image.filepath_raw, image.file_format = path, 'PNG'
        image.save()
    finally:
        bpy.data.images.remove(image)


class Studio:
    """Renders one character from the side."""

    def __init__(self, character, props, keep, painted, scale=1):
        self.c, self.props, self.keep, self.painted = character, props, keep, painted
        self.scene = character.scene
        self.ppm = props.pixels * scale
        self.page = scale > 1
        self.right = character.right(props)
        s, r = self.scene, self.scene.render
        self.temp = os.path.join(bpy.app.tempdir or "/tmp", "mocap2d")
        for name in ("camera", "use_nodes"):
            if hasattr(s, name):
                keep.set(s, name, getattr(s, name))
        for name in ("resolution_x", "resolution_y", "resolution_percentage", "pixel_aspect_x", "pixel_aspect_y", "filepath", "film_transparent", "use_border", "engine", "use_compositing", "use_sequencer", "use_overwrite", "use_file_extension"):
            keep.set(r, name, getattr(r, name))
        r.resolution_percentage, r.pixel_aspect_x, r.pixel_aspect_y = 100, 1, 1
        r.film_transparent, r.use_border, r.use_sequencer, r.use_overwrite, r.use_file_extension = True, False, False, True, True
        out = r.image_settings
        if hasattr(out, "media_type"):
            keep.set(out, "media_type", 'IMAGE')
        for name, v in (("file_format", 'PNG'), ("color_mode", 'RGBA'), ("color_depth", '8')):
            keep.set(out, name, v)
        # Only the character is in the pictures.
        mine = set(character.meshes)
        for o in s.objects:
            if o not in mine and o.type not in {'LIGHT', 'ARMATURE', 'EMPTY', 'CAMERA', 'LIGHT_PROBE', 'SPEAKER'} and not o.hide_render:
                keep.set(o, "hide_render", True)
        data = bpy.data.cameras.new("2D Mocap picture camera")
        data.type, data.sensor_fit, data.clip_start, data.clip_end = 'ORTHO', 'HORIZONTAL', .01, 1000
        self.camera = bpy.data.objects.new("2D Mocap picture camera", data)
        s.collection.objects.link(self.camera)
        def away():
            bpy.data.objects.remove(self.camera, do_unlink=True)
            bpy.data.cameras.remove(data)
        keep.later(away)
        s.camera = self.camera
        if painted:
            self._painted()

    def _painted(self):
        keep, s = self.keep, self.scene
        s.render.engine = 'BLENDER_WORKBENCH'
        s.render.use_compositing = False
        view = s.view_settings
        for name, v in (("view_transform", 'Standard'), ("look", 'None'), ("exposure", 0), ("gamma", 1)):
            keep.set(view, name, v)
        self.shade = shade = s.display.shading
        for name in ("light", "color_type", "single_color", "show_backface_culling", "show_cavity", "show_shadows", "show_object_outline", "show_specular_highlight", "show_xray", "use_dof"):
            keep.set(shade, name, getattr(shade, name))
        shade.show_cavity = shade.show_shadows = shade.show_object_outline = shade.show_xray = shade.use_dof = False
        keep.set(s.display, "render_aa", '16')
        self.hulls = []
        ink = bpy.data.materials.new(INK)
        ink.diffuse_color = (0, 0, 0, 1)
        plain = bpy.data.materials.new(INK + " plain")
        keep.later(lambda: [bpy.data.materials.remove(m) for m in (ink, plain)])
        seen, done = set(), set()
        for o in self.c.meshes:
            for slot in o.material_slots:
                m = slot.material
                if m and m not in seen:
                    seen.add(m)
                    colour = _view_colours(m)
                    if colour and not m.library:
                        keep.set(m, "diffuse_color", tuple(m.diffuse_color))
                        m.diffuse_color = colour
            if o.type != 'MESH' or o.library or o.data.library or self.props.ink <= 0:
                continue
            # The line is a slightly larger, black copy of the body that's only seen from behind.
            if o.data not in done:
                done.add(o.data)
                empty = len(o.data.materials) == 0
                if empty:
                    o.data.materials.append(plain)
                o.data.materials.append(ink)
                keep.later(lambda d=o.data, both=empty: [d.materials.pop(index=len(d.materials) - 1) for _ in range(2 if both else 1)])
            hull = o.modifiers.new(INK, 'SOLIDIFY')
            size = abs(o.matrix_world.median_scale) or 1
            hull.thickness, hull.offset, hull.use_flip_normals = self.props.ink / 1000 / size, 1, True
            hull.use_rim, hull.use_quality_normals = False, True
            hull.material_offset = len(o.data.materials)
            hull.show_render = hull.show_viewport = False
            self.hulls.append(hull)
            keep.later(lambda ob=o, m=hull: ob.modifiers.remove(m))

    def frame(self, shots):
        """Works out how large the pictures of a move are. shots: (moment, how far it went, how high it is)."""
        left = low = 1e9
        far = high = -1e9
        r = self.right
        for t, went, up in shots:
            _go(self.scene, t)
            p = self.c.points()
            if len(p) == 0:
                raise Problem("There's nothing to see. Is the character hidden from renders?")
            x = p @ np.array(r, dtype=np.float32) - went
            z = p[:, 2] - up
            left, far = min(left, float(x.min())), max(far, float(x.max()))
            low, high = min(low, float(z.min())), max(high, float(z.max()))
            yield
        border = (.12 if self.page else 2 / self.ppm) + (self.props.ink / 1000 if self.painted else 0)
        ppm = self.ppm
        side = max(-left, far, .05) + border
        low = min(low, 0) - border
        high = high + border
        most = max(side * 2, high - low) * ppm
        if most > 4096:
            ppm *= 4092 / most
        w, h = math.ceil(side * 2 * ppm / 4) * 4, math.ceil((high - low) * ppm / 4) * 4
        self.size = (w, h, ppm, low)

    def shoot(self, t, went, up, path, page=False):
        w, h, ppm, low = self.size
        s = self.scene
        s.render.resolution_x, s.render.resolution_y = w, h
        self.camera.data.ortho_scale = w / ppm
        r = self.right
        look = UP.cross(r)
        centre = r * went + UP * (low + h / ppm / 2 + up)
        # Camera: X = right in the picture, Y = up, looks along -Z.
        self.camera.matrix_world = Matrix.Translation(centre - look * 100) @ Matrix((r, UP, -look)).transposed().to_4x4()
        _go(s, t)
        if not self.painted:
            s.render.filepath = path
            bpy.ops.render.render(write_still=True, scene=s.name)
            return
        shade = self.shade
        def take(name, light, colour):
            shade.light, shade.color_type, shade.show_backface_culling = light, colour, False
            if light != 'FLAT':
                shade.show_specular_highlight = False
            if colour == 'SINGLE':
                shade.single_color = (1, 1, 1)
            s.render.filepath = f"{self.temp} {name}.png"
            bpy.ops.render.render(write_still=True, scene=s.name)
            return _read(s.render.filepath)
        flat = take("colour", 'FLAT', 'TEXTURE')
        rgb, alpha = flat[..., :3], flat[..., 3:4]
        if self.props.shadow > 0:
            lit = take("light", 'STUDIO', 'SINGLE')[..., :3].mean(axis=2, keepdims=True)
            # Two tones with a short soft step between them, a little cooler in the shade.
            dark = 1 - np.clip((lit - .52) / .06, 0, 1)
            tint = 1 - np.array([.46, .42, .30], dtype=np.float32) * self.props.shadow
            rgb = rgb * (1 - dark + dark * tint)
        if self.hulls:
            ink = self._lines()
            colour = np.array(self.props.ink_colour, dtype=np.float32)
            rgb, alpha = _over(np.broadcast_to(colour, rgb.shape), ink, rgb, alpha)
        out = np.concatenate([rgb, alpha], axis=2)
        _write(path, self._page(out) if page else out)

    def _lines(self):
        """How much of each pixel the ink line covers: the body in white with a black shell that only shows around the edges."""
        s, shade = self.scene, self.shade
        was = {}
        for o in self.c.meshes:
            for slot in o.material_slots:
                m = slot.material
                if m and not m.name.startswith(INK) and not m.library and m not in was:
                    was[m] = tuple(m.diffuse_color)
        shade.light, shade.color_type, shade.show_backface_culling = 'FLAT', 'MATERIAL', True
        try:
            for m in was:
                m.diffuse_color = (1, 1, 1, 1)
            for m in self.hulls:
                m.show_render = True
            s.render.filepath = f"{self.temp} line.png"
            bpy.ops.render.render(write_still=True, scene=s.name)
            line = _read(s.render.filepath)
        finally:
            for m, c in was.items():
                m.diffuse_color = c
            for m in self.hulls:
                m.show_render = False
        return (1 - line[..., :1]) * line[..., 3:4]

    def _page(self, p):
        """A pale picture on white, with the floor, to paint over."""
        w, h, ppm, low = self.size
        a = p[..., 3:4]
        grey = p[..., :3].mean(axis=2, keepdims=True)
        pale = 1 - (1 - (p[..., :3] * .35 + grey * .65)) * .42
        out = np.ones_like(p)
        floor = int(round(-low * ppm))
        thick = max(1, round(ppm / 200))
        out[max(0, floor - thick):floor, :, :3] = (.55, .75, .95)
        out[:, w // 2 - thick // 2:w // 2 - thick // 2 + thick, :3] = np.minimum(out[:, w // 2 - thick // 2:w // 2 - thick // 2 + thick, :3], (.86, .92, .98))
        out[..., :3] = pale * a + out[..., :3] * (1 - a)
        return out


def _over(top, a, under, b):
    """One see-through picture over another."""
    alpha = a + b * (1 - a)
    rgb = (top * a + under * b * (1 - a)) / np.maximum(alpha, 1e-5)
    return rgb, alpha


# ---------------------------------------------------------------- the folder in Unity

def folder(props):
    """Where Unity looks for things from Blender."""
    path = os.path.abspath(bpy.path.abspath(props.project)) if props.project else ""
    if not path or not os.path.isdir(path):
        raise Problem("Choose the folder of your Unity project first.")
    parts = path.replace("\\", "/").split("/")
    if "Assets" in parts:
        path = "/".join(parts[:parts.index("Assets")])
    if not (os.path.isdir(os.path.join(path, "Assets")) and os.path.isdir(os.path.join(path, "ProjectSettings"))):
        raise Problem("This isn't a Unity project: it has no Assets and ProjectSettings in it. Choose the folder that holds both.")
    return os.path.join(path, "Assets", "My 2D Mocap", "From Blender")


def _note(path, **what):
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"tool": "2D Mocap for Blender", "version": 1, **what}, f, indent=1)


def _shots(character, props, action, fps):
    """The moments of a move, with how far and how high the character is then."""
    scene = character.scene
    right = character.right(props)
    all_ = times(action, scene, fps)
    a, b = length(action)
    _go(scene, a)
    start = character.middle().dot(right)
    _go(scene, b)
    end = character.middle().dot(right)
    # Walks forward in Blender: the camera goes along evenly, because in the game the hero's own movement carries it.
    travel = end - start if props.on_the_spot else 0
    air = props.on_the_spot and any(w in action.name.lower() for w in IN_AIR)
    shots = []
    for t in all_:
        up = 0
        if air:
            _go(scene, t)
            p = character.points()
            up = max(0, float(p[:, 2].min())) if len(p) else 0
        shots.append((t, start + travel * (t - a) / max(b - a, 1e-6), up))
    return shots


def pictures(character, props, actions, into, painted, page=False):
    """Makes the pictures of these moves. It stops after every picture, so that Blender can show how far it is."""
    keep = Keep()
    scene = character.scene
    animated = character.thing
    keep.later(lambda f=scene.frame_current: scene.frame_set(f))
    old = animated.animation_data.action if animated.animation_data else None
    keep.later(lambda: use_action(animated, old))
    if character.rig:
        keep.set(character.rig.data, "pose_position", 'POSE')
    fps = int(props.fps)
    total = sum(len(times(a, scene, fps)) for a in actions) * 2
    done = 0
    try:
        studio = Studio(character, props, keep, painted, 4 if page else 1)
        for action in actions:
            use_action(animated, action)
            shots = _shots(character, props, action, fps)
            for _ in studio.frame(shots):
                done += 1
                yield done / total, action.name
            name = clean(action.name)
            home = os.path.join(into, character.name, name)
            os.makedirs(home, exist_ok=True)
            for i, (t, went, up) in enumerate(shots):
                studio.shoot(t, went, up, os.path.join(home, f"{name} {i + 1:03d}.png"), page)
                done += 1
                yield done / total, action.name
            # Pictures of an earlier, longer version. Only names that are made here.
            i = len(shots) + 1
            while os.path.exists(os.path.join(home, f"{name} {i:03d}.png")):
                os.remove(os.path.join(home, f"{name} {i:03d}.png"))
                i += 1
            w, h, ppm, low = studio.size
            # Written last: Unity starts when this file is there.
            _note(os.path.join(home, name + ".json"), kind="page" if page else "pictures", character=character.name, move=name, loop=action.use_cyclic, fps=fps,
                  count=len(shots), width=w, height=h, pixelsPerMeter=ppm, pivotX=.5, pivotY=-low * ppm / h)
    finally:
        keep.back()


# ---------------------------------------------------------------- movement

_TO_BVH = Matrix(((1, 0, 0), (0, 0, 1), (0, -1, 0))) # Blender's up is Z, a BVH file's up is Y


def movement(character, props, actions, into):
    """Writes each move as a BVH file, the common format for mocap."""
    rig = character.rig
    if rig is None:
        raise Problem("Movement needs a character with a skeleton. Pictures work without one.")
    all_ = [b for b in rig.data.bones if b.use_deform] or list(rig.data.bones)
    own = [b for b in all_ if b.name.startswith("DEF-")]
    use = {b.name for b in (own or all_)}
    order, parent, children = [], {}, {}
    for b in rig.data.bones: # parents come before their children
        if b.name not in use:
            continue
        up = b.parent
        while up and up.name not in use:
            up = up.parent
        order.append(b)
        parent[b.name] = up.name if up else None
        children.setdefault(up.name if up else None, []).append(b)
    roots = children.get(None, [])
    if not roots:
        raise Problem("This skeleton has no bones.")
    keep = Keep()
    scene = character.scene
    keep.later(lambda f=scene.frame_current: scene.frame_set(f))
    old = rig.animation_data.action if rig.animation_data else None
    keep.later(lambda: use_action(rig, old))
    keep.set(rig.data, "pose_position", 'POSE')
    home = os.path.join(into, character.name, "Movement")
    os.makedirs(home, exist_ok=True)
    fps = scene.render.fps / scene.render.fps_base
    try:
        for n, action in enumerate(actions):
            use_action(rig, action)
            a, b = length(action)
            _go(scene, a)
            world = rig.matrix_world.copy()
            rest = {x.name: world @ x.matrix_local for x in order}
            spot = {k: _TO_BVH @ m.translation for k, m in rest.items()}
            text, listed = ["HIERARCHY"], []

            def joint(bone, depth):
                tab = "\t" * depth
                up = parent[bone.name]
                off = spot[bone.name] - (spot[up] if up else Vector((0, 0, 0)))
                listed.append(bone.name)
                text.append(f"{tab}{'JOINT' if depth else 'ROOT'} {bone.name.replace('mixamorig:', '')}")
                text.append(tab + "{")
                text.append(f"{tab}\tOFFSET {off.x:.6f} {off.y:.6f} {off.z:.6f}")
                text.append(f"{tab}\tCHANNELS " + ("3 Zrotation Xrotation Yrotation" if up else "6 Xposition Yposition Zposition Zrotation Xrotation Yrotation"))
                below = children.get(bone.name, [])
                for x in below:
                    joint(x, depth + 1)
                if not below:
                    end = _TO_BVH @ (world @ bone.tail_local) - spot[bone.name]
                    text.extend((f"{tab}\tEnd Site", tab + "\t{", f"{tab}\t\tOFFSET {end.x:.6f} {end.y:.6f} {end.z:.6f}", tab + "\t}"))
                text.append(tab + "}")

            # A file has one root. The largest tree is the body; loose helpers are left out.
            size = lambda x: 1 + sum(size(y) for y in children.get(x.name, []))
            joint(max(roots, key=size), 0)
            frames = max(2, math.floor(b - a + .001) + 1)
            text += ["MOTION", f"Frames: {frames}", f"Frame Time: {1 / fps:.7f}"]
            before = {}
            for f in range(frames):
                _go(scene, a + f)
                m = rig.matrix_world
                line, turned = [], {}
                for name in listed:
                    pose = m @ rig.pose.bones[name].matrix
                    q = pose.to_quaternion().to_matrix() @ rest[name].to_quaternion().to_matrix().transposed()
                    turned[name] = q = _TO_BVH @ q @ _TO_BVH.transposed()
                    up = parent[name]
                    local = turned[up].transposed() @ q if up in turned else q
                    # File order Z X Y means Z @ X @ Y, which Blender calls YXZ.
                    e = local.to_euler('YXZ', before[name]) if name in before else local.to_euler('YXZ')
                    before[name] = e
                    if up not in turned:
                        p = _TO_BVH @ pose.translation
                        line += [p.x, p.y, p.z]
                    line += [math.degrees(e.z), math.degrees(e.x), math.degrees(e.y)]
                text.append(" ".join(f"{v:.5f}" for v in line))
            name = clean(action.name)
            with open(os.path.join(home, name + ".bvh"), "w", encoding="utf-8", newline="\n") as out:
                out.write("\n".join(text) + "\n")
            _note(os.path.join(home, name + ".json"), kind="movement", character=character.name, move=name, loop=action.use_cyclic, fps=round(fps), count=frames)
            yield (n + 1) / len(actions), action.name
    finally:
        keep.back()


# ---------------------------------------------------------------- your own character

def fit(character, tall):
    """The right height, feet on the floor, in the middle. It hangs everything on one empty, so your character itself isn't changed."""
    context, scene = character.context, character.scene
    stand = character.stand()
    if stand is None:
        tops = []
        for o in [character.thing, *character.meshes]:
            while o.parent:
                o = o.parent
            if o not in tops:
                tops.append(o)
        stand = bpy.data.objects.new(character.thing.name + " size", None)
        stand["mocap2d_size"] = True
        stand.empty_display_type, stand.empty_display_size = 'CIRCLE', .4
        (character.thing.users_collection or [scene.collection])[0].objects.link(stand)
        for o in tops:
            keep = o.matrix_world.copy()
            o.parent = stand
            o.matrix_parent_inverse = Matrix.Identity(4)
            o.matrix_world = keep
    stand.matrix_world = Matrix.Identity(4)
    rig = character.rig
    was = rig.data.pose_position if rig else None
    if rig:
        rig.data.pose_position = 'REST'
    context.view_layer.update()
    try:
        p = character.points()
        if len(p) == 0:
            raise Problem("There's nothing to measure. Is the character hidden?")
        low, high = float(p[:, 2].min()), float(p[:, 2].max())
        if high - low < 1e-6:
            raise Problem("The character is flat. Is it lying down? Stand it up first, then try again.")
        size = tall / (high - low)
        middle = character.middle()
        stand.scale = (size,) * 3
        stand.location = (-middle.x * size, -middle.y * size, -low * size)
        context.view_layer.update()
        return high - low
    finally:
        if rig:
            rig.data.pose_position = was
        context.view_layer.update()
