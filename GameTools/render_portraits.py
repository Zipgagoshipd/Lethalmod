"""
Renders an old-fashioned head-and-shoulders portrait of every monster from its .blend
(blender -b -P GameTools/render_portraits.py). make_portraits.py then paints them.
"""
import math
import os

import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "GameTools", "out", "portraits")
WHO = {"jeong": "Jeongmonster", "yang": "Yangmonster", "pig": "Pigmonster", "chichi": "Chichimonster", "jw": "Jwmonster"}


def render(who, blend):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(ROOT, "Blender", "output", blend + ".blend"))
    sc = bpy.context.scene
    rig = bpy.data.objects.get("Rig")
    bpy.context.view_layer.update()
    head = rig.matrix_world @ rig.data.bones["head"].head_local if rig and "head" in rig.data.bones else Vector((0, 0, 1.25))
    face = head + Vector((0, 0, 0.07))
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 64
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 512, 640
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "AgX"
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.018, 0.015, 1)
    sc.world = world
    for o in list(bpy.data.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o)
    cam_d = bpy.data.cameras.new("cam")
    cam_d.lens = 85
    cam = bpy.data.objects.new("cam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    eye = face + Vector((0.07, -0.95, 0.0))
    cam.location = eye
    cam.rotation_euler = (face + Vector((0, 0, -0.11)) - eye).to_track_quat("-Z", "Y").to_euler()

    def light(name, loc, energy, color, size):
        ld = bpy.data.lights.new(name, "AREA")
        ld.energy = energy
        ld.color = color
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (face - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    light("key", face + Vector((-0.7, -0.8, 0.6)), 40, (1.0, 0.82, 0.62), 0.5)
    light("fill", face + Vector((0.9, -0.6, -0.1)), 6, (0.6, 0.7, 1.0), 0.8)
    light("rim", face + Vector((0.5, 0.8, 0.4)), 25, (1.0, 0.9, 0.8), 0.4)
    sc.render.filepath = os.path.join(OUT, who + ".png")
    bpy.ops.render.render(write_still=True)
    print("portrait", who)


for who, blend in WHO.items():
    render(who, blend)
