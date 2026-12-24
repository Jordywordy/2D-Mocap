"""Makes the two files for Blender in the tool's Art folder: the add-on as a zip, and the starter file. Needs the bpy module; the oldest supported Blender makes a file all newer ones can open."""
import os, sys, zipfile
here = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
source, art = os.path.join(here, "..", "Blender", "mocap2d"), os.path.join(here, "..", "2D Mocap", "Art")
with zipfile.ZipFile(os.path.join(art, "2D Mocap for Blender.zip"), "w", zipfile.ZIP_DEFLATED) as z:
    for name in sorted(os.listdir(source)):
        if name.endswith((".py", ".toml")):
            z.writestr(zipfile.ZipInfo(name, (2024, 1, 1, 0, 0, 0)), open(os.path.join(source, name), "rb").read(), zipfile.ZIP_DEFLATED)
sys.path.insert(0, os.path.join(here, "..", "Blender"))
import bpy
import mocap2d
mocap2d.register()
bpy.ops.mocap2d.starter()
bpy.context.scene.mocap2d.said = ""
for screen in bpy.data.screens: # look through the side camera, with the add-on's page open
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            area.spaces.active.region_3d.view_perspective = 'CAMERA'
            area.spaces.active.show_region_ui = True
bpy.data.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(art, "Blender starter.bytes"), compress=True, check_existing=False)
print("Made with Blender", bpy.app.version_string, flush=True)
os._exit(0)
