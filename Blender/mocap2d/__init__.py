"""2D Mocap for Blender: a page in the sidebar of the 3D view (press N) that sends characters and moves to Unity."""
import json
import os

import bpy
from bpy.props import BoolProperty, EnumProperty, FloatProperty, FloatVectorProperty, IntProperty, PointerProperty, StringProperty

from . import export, figure


def _new_project(self, context):
    """Takes over the height and the pixels from My Sizes, when Unity wrote them down."""
    try:
        with open(os.path.join(export.folder(self), "My Sizes.txt"), encoding="utf-8") as f:
            sizes = json.load(f)
        self.tall, self.pixels = float(sizes["tall"]), int(sizes["pixels"])
        self.said, self.problem = f"From My Sizes in Unity: {self.tall:.2f} m tall, {self.pixels} pixels in a meter.", False
    except export.Problem as e:
        if self.project:
            self.said, self.problem = str(e), True
    except (OSError, ValueError, KeyError, TypeError):
        self.said, self.problem = "This is your Unity project. You can send now.", False


class Settings(bpy.types.PropertyGroup):
    project: StringProperty(name="Unity project", subtype='DIR_PATH', update=_new_project, description="The folder of your Unity project: the one that has Assets in it")
    tall: FloatProperty(name="How tall", default=1.8, min=.2, max=20, unit='LENGTH', description="The same height as in Tools > Metroidvania > My Sizes")
    turn: EnumProperty(name="Looks", items=[('0', "As it is", "It already looks to the right in the pictures"), ('90', "Turned left", "A quarter turn"), ('180', "Turned round", "Half a turn"), ('270', "Turned right", "A quarter turn the other way")], description="Only if it looks the wrong way in the pictures")
    angle: FloatProperty(name="Towards the viewer", default=0, min=0, max=60, description="0 = exactly from the side. 20 shows a little of the face and chest, as in many 2D games")
    send_pictures: BoolProperty(name="Pictures", default=True, description="Every move as pictures with a see-through background")
    send_movement: BoolProperty(name="Movement", default=False, description="For your own 2D drawing: only how the skeleton moves, for the 2D Mocap window")
    look: EnumProperty(name="Look", items=[('PAINTED', "Painted", "Flat colours, one shadow tone and an ink line"), ('SCENE', "As in Blender", "With your own lights and materials")], default='PAINTED')
    fps: EnumProperty(name="Pictures a second", items=[('8', "8", "Choppy, very little to draw"), ('12', "12", "The hand-drawn look"), ('24', "24", "Smooth, twice as many pictures as 12")], default='12')
    pixels: IntProperty(name="Pixels in a meter", default=128, min=8, max=1024, description="The same number as in My Sizes. 128 stays sharp on a 4K screen, 16 or 32 is for pixel art")
    ink: FloatProperty(name="Ink line", default=14, min=0, max=60, description="How thick the line is, in millimeters on the character. 0 = no line")
    ink_colour: FloatVectorProperty(name="Line colour", subtype='COLOR_GAMMA', size=3, min=0, max=1, default=(.09, .06, .10))
    shadow: FloatProperty(name="Shadow", default=.8, min=0, max=1, subtype='FACTOR', description="How dark the shadow tone is. 0 = no shadow")
    on_the_spot: BoolProperty(name="Stay on the spot", default=True, description="On for games: your hero's own movement carries the pictures. Jumps stay on the floor, because the game lifts the hero")
    pages: StringProperty(name="Folder for the pages", subtype='DIR_PATH', description="Where the pages to draw over go. Empty = next to this Blender file")
    progress: FloatProperty(min=0, max=1, options={'SKIP_SAVE'})
    said: StringProperty(options={'SKIP_SAVE'})
    problem: BoolProperty(options={'SKIP_SAVE'})


_running = None


def _character(context):
    thing = context.active_object
    if thing is None:
        thing = next((o for o in context.scene.objects if o.type == 'ARMATURE'), None)
    return export.Character(context, thing)


def _chosen(character):
    all_ = character.moves()
    if not all_:
        raise export.Problem("This character has no moves yet. Animate it, or add a mocap file to it.")
    some = [a for a in all_ if a.mocap2d_send]
    if not some:
        raise export.Problem("Tick at least one move.")
    return some


class Work:
    """Shared by the buttons that take a while: Blender stays usable, shows how far it is, and Escape stops it."""

    def start(self, context):
        raise NotImplementedError

    def execute(self, context):
        s = context.scene.mocap2d
        try:
            self.steps, self.after = self.start(context)
            for _ in self.steps:
                pass
        except export.Problem as e:
            return self._sorry(context, str(e))
        except OSError as e:
            return self._sorry(context, f"The files can't be saved: {e.strerror or e}")
        s.said, s.problem = self.after, False
        self.report({'INFO'}, self.after)
        return {'FINISHED'}

    def invoke(self, context, event):
        global _running
        if _running:
            return {'CANCELLED'}
        try:
            self.steps, self.after = self.start(context)
        except (export.Problem, OSError) as e:
            return self._sorry(context, str(e))
        if context.object and context.object.mode != 'OBJECT':
            bpy.ops.object.mode_set(mode='OBJECT')
        _running = self.bl_label
        self.scene = context.scene
        self.timer = context.window_manager.event_timer_add(.01, window=context.window)
        context.window_manager.modal_handler_add(self)
        return {'RUNNING_MODAL'}

    def modal(self, context, event):
        s = self.scene.mocap2d
        if event.type == 'ESC':
            self._end(context)
            s.said, s.problem = "Stopped. The pictures that were finished are there.", False
            return {'CANCELLED'}
        if event.type != 'TIMER':
            return {'RUNNING_MODAL'} # clicks in between would change what's being drawn
        try:
            s.progress, _ = next(self.steps)
            for area in context.screen.areas if context.screen else ():
                area.tag_redraw()
            return {'RUNNING_MODAL'}
        except StopIteration:
            self._end(context)
            s.said, s.problem = self.after, False
            self.report({'INFO'}, self.after)
            return {'FINISHED'}
        except export.Problem as e:
            self._end(context)
            return self._sorry(context, str(e))
        except Exception as e:
            self._end(context)
            self._sorry(context, f"Something went wrong: {e}")
            raise

    def _end(self, context):
        global _running
        _running = None
        self.steps.close() # puts everything back
        context.window_manager.event_timer_remove(self.timer)
        self.scene.mocap2d.progress = 0

    def _sorry(self, context, text):
        s = context.scene.mocap2d
        s.said, s.problem = text, True
        self.report({'WARNING'}, text)
        return {'CANCELLED'}


class MOCAP2D_OT_starter(bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.starter", "Make the starter scene"
    bl_description = "A figure of 1.8 meters with five moves, a wall with a line on every meter, and a camera from the side. In a file that's in use it becomes a new scene"
    bl_options = {'REGISTER', 'UNDO'}

    def execute(self, context):
        if context.object and context.object.mode != 'OBJECT':
            bpy.ops.object.mode_set(mode='OBJECT')
        figure.starter(context)
        s = context.scene.mocap2d
        s.said, s.problem = "Press the space bar to see it move. Choose another move under Moves.", False
        return {'FINISHED'}


class MOCAP2D_OT_fit(bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.fit", "Make my character fit"
    bl_description = "Gives the character you clicked the right height and puts its feet on the floor. Press it again after you change the height"
    bl_options = {'REGISTER', 'UNDO'}

    def execute(self, context):
        s = context.scene.mocap2d
        if context.object and context.object.mode != 'OBJECT':
            bpy.ops.object.mode_set(mode='OBJECT')
        try:
            c = _character(context)
            was = export.fit(c, s.tall)
        except export.Problem as e:
            s.said, s.problem = str(e), True
            self.report({'WARNING'}, str(e))
            return {'CANCELLED'}
        s.said, s.problem = f"{c.name} is {s.tall:.2f} m tall now (it was {was:.2f}).", False
        return {'FINISHED'}


class MOCAP2D_OT_look(bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.look", "Show it from the side"
    bl_description = "Puts the side camera in front of your character, so that you see what the pictures will show"
    bl_options = {'REGISTER', 'UNDO'}

    def execute(self, context):
        from mathutils import Matrix
        scene, s = context.scene, context.scene.mocap2d
        try:
            c = _character(context)
        except export.Problem as e:
            self.report({'WARNING'}, str(e))
            return {'CANCELLED'}
        camera = bpy.data.objects.get("Side camera")
        if camera is None or camera.type != 'CAMERA' or camera.name not in scene.objects:
            camera = bpy.data.objects.new("Side camera", bpy.data.cameras.new("Side camera"))
            scene.collection.objects.link(camera)
        right = c.right(s)
        look = export.UP.cross(right)
        middle = c.middle()
        middle.z = s.tall * .85
        camera.data.type, camera.data.ortho_scale = 'ORTHO', s.tall * 3.4
        camera.matrix_world = Matrix.Translation(middle - look * 6) @ Matrix((right, export.UP, -look)).transposed().to_4x4()
        scene.camera = camera
        for area in context.screen.areas if context.screen else ():
            if area.type == 'VIEW_3D':
                area.spaces.active.region_3d.view_perspective = 'CAMERA'
        return {'FINISHED'}


class MOCAP2D_OT_move(bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.move", "Show this move"
    bl_description = "Puts this move on the character and sets the timeline to it"
    bl_options = {'REGISTER', 'UNDO'}
    name: StringProperty()

    def execute(self, context):
        action = bpy.data.actions.get(self.name)
        if action is None:
            return {'CANCELLED'}
        try:
            c = _character(context)
        except export.Problem as e:
            self.report({'WARNING'}, str(e))
            return {'CANCELLED'}
        figure.use_action(c.thing, action)
        a, b = export.length(action)
        context.scene.frame_start = int(a)
        context.scene.frame_end = max(int(a) + 1, int(b) - (1 if action.use_cyclic else 0))
        context.scene.frame_set(int(a))
        return {'FINISHED'}


class MOCAP2D_OT_send(Work, bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.send", "Send to Unity"
    bl_description = "Saves every ticked move in your Unity project. Unity takes them in as soon as you go back to it. Escape stops it"

    def start(self, context):
        s = context.scene.mocap2d
        if not s.send_pictures and not s.send_movement:
            raise export.Problem("Tick Pictures, Movement or both.")
        c = _character(context)
        moves, into = _chosen(c), export.folder(s)
        def steps():
            if s.send_movement:
                for done, name in export.movement(c, s, moves, into):
                    yield done * (.1 if s.send_pictures else 1), name
            if s.send_pictures:
                yield from export.pictures(c, s, moves, into, s.look == 'PAINTED')
        return steps(), f"{len(moves)} {'move' if len(moves) == 1 else 'moves'} sent. Go to Unity to see them."


class MOCAP2D_OT_pages(Work, bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.pages", "Make pages to draw over"
    bl_description = "Pale, large pictures of every ticked move with a line for the floor. Paint your own hero on a new layer above them. Pages you already have are never replaced"

    def start(self, context):
        s = context.scene.mocap2d
        c = _character(context)
        moves = _chosen(c)
        base = bpy.path.abspath(s.pages) if s.pages else bpy.path.abspath("//") if bpy.data.is_saved else ""
        if not base:
            raise export.Problem("Save your Blender file first, or choose a folder for the pages.")
        into, n = os.path.join(base, "Pages to draw over"), 2
        while os.path.exists(into):
            into, n = os.path.join(base, f"Pages to draw over {n}"), n + 1
        os.makedirs(into)
        s.pages_made = into
        return export.pictures(c, s, moves, into, True, True), f"The pages are in {into}"


class MOCAP2D_OT_open(bpy.types.Operator):
    bl_idname, bl_label = "mocap2d.open", "Show the pages"

    def execute(self, context):
        bpy.ops.wm.path_open(filepath=context.scene.mocap2d.pages_made)
        return {'FINISHED'}


Settings.__annotations__["pages_made"] = StringProperty(options={'SKIP_SAVE'})


class MOCAP2D_UL_moves(bpy.types.UIList):
    def draw_item(self, context, layout, data, item, icon, active_data, active_property, index):
        row = layout.row(align=True)
        row.prop(item, "mocap2d_send", text="")
        row.prop(item, "name", text="", emboss=False)
        row.prop(item, "use_cyclic", text="", icon='FILE_REFRESH')
        row.operator("mocap2d.move", text="", icon='PLAY', emboss=False).name = item.name

    def filter_items(self, context, data, propname):
        try:
            c = _character(context)
        except export.Problem:
            return [0] * len(data.actions), []
        return [self.bitflag_filter_item if c.fits(a) else 0 for a in data.actions], []


class _Page:
    bl_space_type, bl_region_type, bl_category = 'VIEW_3D', 'UI', "2D Mocap"


def _text(layout, context, text, icon='NONE'):
    """Blender doesn't wrap text by itself."""
    wide = max(18, int((context.region.width if context.region else 260) / (7.2 * context.preferences.system.ui_scale)))
    column, line = layout.column(align=True), ""
    column.scale_y = .8
    for word in text.split():
        while len(word) > wide: # a path
            if line:
                column.label(text=line, icon=icon)
                icon, line = ('BLANK1' if icon != 'NONE' else 'NONE'), ""
            column.label(text=word[:wide], icon=icon)
            icon, word = ('BLANK1' if icon != 'NONE' else 'NONE'), word[wide:]
        if line and len(line) + len(word) + 1 > wide:
            column.label(text=line, icon=icon)
            icon, line = ('BLANK1' if icon != 'NONE' else 'NONE'), word
        else:
            line = f"{line} {word}".strip()
    if line:
        column.label(text=line, icon=icon)


class MOCAP2D_PT_character(_Page, bpy.types.Panel):
    bl_label = "1. Your character"

    def draw(self, context):
        s, layout = context.scene.mocap2d, self.layout
        if s.said:
            box = layout.box()
            box.alert = s.problem
            _text(box, context, s.said, 'ERROR' if s.problem else 'CHECKMARK')
        layout.operator("mocap2d.starter", icon='ARMATURE_DATA')
        _text(layout, context, "Or bring your own: click it, then press the button below.")
        layout.prop(s, "tall")
        layout.operator("mocap2d.fit", icon='EMPTY_SINGLE_ARROW')
        layout.operator("mocap2d.look", icon='CAMERA_DATA')
        layout.prop(s, "turn")
        layout.prop(s, "angle")


class MOCAP2D_PT_moves(_Page, bpy.types.Panel):
    bl_label = "2. Moves"

    def draw(self, context):
        layout = self.layout
        layout.template_list("MOCAP2D_UL_moves", "", bpy.data, "actions", context.scene, "mocap2d_move", rows=5)
        _text(layout, context, "Tick what you want to send. The round arrows are for moves that repeat, such as walking.")


class MOCAP2D_PT_send(_Page, bpy.types.Panel):
    bl_label = "3. To Unity"

    def draw(self, context):
        s, layout = context.scene.mocap2d, self.layout
        layout.prop(s, "project", text="Project")
        row = layout.row(align=True)
        row.prop(s, "send_pictures", toggle=True)
        row.prop(s, "send_movement", toggle=True)
        c = layout.column()
        c.active = s.send_pictures
        c.row().prop(s, "look", expand=True)
        if s.look == 'PAINTED':
            c.prop(s, "ink")
            c.prop(s, "ink_colour")
            c.prop(s, "shadow")
        c.label(text="Pictures a second")
        c.row().prop(s, "fps", expand=True)
        c.prop(s, "pixels")
        c.prop(s, "on_the_spot")
        if _running:
            layout.progress(factor=s.progress, text=f"{_running}: {s.progress:.0%}. Escape stops it.")
            return
        row = layout.row()
        row.scale_y = 1.6
        row.operator("mocap2d.send", icon='EXPORT')


class MOCAP2D_PT_pages(_Page, bpy.types.Panel):
    bl_label = "Draw over it"
    bl_options = {'DEFAULT_CLOSED'}

    def draw(self, context):
        s, layout = context.scene.mocap2d, self.layout
        _text(layout, context, "Paint each page on a new layer, hide the pale layer and save it as PNG under the same name. Then press \"Bring in my painted pages\" in Unity.")
        layout.prop(s, "pages", text="Folder")
        layout.operator("mocap2d.pages", icon='GREASEPENCIL')
        if s.pages_made and os.path.isdir(s.pages_made):
            layout.operator("mocap2d.open", icon='FILE_FOLDER')


_classes = (Settings, MOCAP2D_OT_starter, MOCAP2D_OT_fit, MOCAP2D_OT_look, MOCAP2D_OT_move, MOCAP2D_OT_send, MOCAP2D_OT_pages, MOCAP2D_OT_open,
            MOCAP2D_UL_moves, MOCAP2D_PT_character, MOCAP2D_PT_moves, MOCAP2D_PT_send, MOCAP2D_PT_pages)


def register():
    for c in _classes:
        bpy.utils.register_class(c)
    bpy.types.Scene.mocap2d = PointerProperty(type=Settings)
    bpy.types.Scene.mocap2d_move = IntProperty(options={'SKIP_SAVE'})
    bpy.types.Action.mocap2d_send = BoolProperty(name="Send it", default=True, description="Send this move to Unity")


def unregister():
    del bpy.types.Action.mocap2d_send, bpy.types.Scene.mocap2d_move, bpy.types.Scene.mocap2d
    for c in reversed(_classes):
        bpy.utils.unregister_class(c)
