"""First-person check of the held-weapon poses without Unity: the same numbers and math as Player.HeldPose and
Shotgun.Pose / Hammer.Pose (Unity space; keep them in step), rendered in Blender from the game camera (72 degrees
vertical field of view). Unity (x, y, z) <-> Blender (x, z, y).

    blender -b -P GameTools/build_house.py -- --no-export --save          # once: GameTools/out/house.blend
    blender -b GameTools/out/house.blend -P GameTools/preview_weapon_poses.py [-- OUTDIR]
"""
import math, os, sys
import bpy
import numpy as np
from mathutils import Matrix

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "fp")
os.makedirs(OUT, exist_ok=True)


def aa(deg, axis):
    a = math.radians(deg) / 2
    ax = np.array(axis, float) / np.linalg.norm(axis)
    return np.array([math.cos(a), *(ax * math.sin(a))])


def qmul(a, b):
    w1, x1, y1, z1 = a; w2, x2, y2, z2 = b
    return np.array([w1*w2 - x1*x2 - y1*y2 - z1*z2, w1*x2 + x1*w2 + y1*z2 - z1*y2, w1*y2 - x1*z2 + y1*w2 + z1*x2, w1*z2 + x1*y2 - y1*x2 + z1*w2])


def qmat(q):
    w, x, y, z = q
    return np.array([[1-2*(y*y+z*z), 2*(x*y-w*z), 2*(x*z+w*y)], [2*(x*y+w*z), 1-2*(x*x+z*z), 2*(y*z-w*x)], [2*(x*z-w*y), 2*(y*z+w*x), 1-2*(x*x+y*y)]])


def euler(x, y, z):   # Unity: z, then x, then y
    return qmul(aa(y, (0, 1, 0)), qmul(aa(x, (1, 0, 0)), aa(z, (0, 0, 1))))


def look(f, u):
    z = np.array(f, float); z /= np.linalg.norm(z)
    x = np.cross(u, z); x /= np.linalg.norm(x)
    y = np.cross(z, x)
    return np.stack([x, y, z], 1)   # rotation matrix (columns)


R, U, F = (1, 0, 0), (0, 1, 0), (0, 0, 1)
P = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float)


def to_blender(Rm, t):
    M = np.eye(4)
    M[:3, :3] = P @ Rm @ P
    M[:3, 3] = P @ np.asarray(t, float)
    return Matrix(M.tolist())


def lerp(a, b, k):
    return np.asarray(a, float) + (np.asarray(b, float) - np.asarray(a, float)) * k


def smooth(k):
    k = min(1, max(0, k)); return k * k * (3 - 2 * k)


# ---------------------------------------------------------------- scene
gun = bpy.data.objects["item_shotgun_0"]
pump = bpy.data.objects["item_shotgun_0_pump"]
hammer = bpy.data.objects["item_hammer_0"]
keep = {gun, pump, hammer}
for o in list(bpy.data.objects):
    if o not in keep:
        bpy.data.objects.remove(o, do_unlink=True)
pump_rest = pump.location.copy()
sc = bpy.context.scene
cam_data = bpy.data.cameras.new("fp")
cam_data.sensor_fit = "VERTICAL"
cam_data.angle_y = math.radians(72)
cam_data.clip_start = 0.04
cam = bpy.data.objects.new("fp", cam_data)
sc.collection.objects.link(cam)
cam.rotation_euler = (math.pi / 2, 0, 0)
sc.camera = cam
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
sun.data.energy = 3.0
sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(30))
sc.collection.objects.link(sun)
fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", "POINT"))
fill.data.energy = 30
fill.location = (0.3, -0.2, 0.3)
sc.collection.objects.link(fill)
world = bpy.data.worlds.new("w"); world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.18, 0.17, 0.16, 1)
sc.world = world
sc.render.engine = "CYCLES"
sc.cycles.samples = 12
sc.render.resolution_x, sc.render.resolution_y = 640, 360
sc.view_settings.view_transform = "Standard"

shell_parts = []


def shell(Mcam, local_pos, roll):
    """Two cylinders like Weapons.MakeShell, at the shell's Unity matrix (gun-camera ∘ local)."""
    for o in shell_parts:
        bpy.data.objects.remove(o, do_unlink=True)
    shell_parts.clear()
    if Mcam is None:
        return
    Rg, tg = Mcam
    Rs = Rg @ qmat(euler(0, 0, roll))
    ts = Rg @ np.asarray(local_pos, float) + tg
    for pos, dia, length, col in (((0.007, 0, 0), 0.0185, 0.052, (0.5, 0.05, 0.04, 1)), ((-0.025, 0, 0), 0.0198, 0.014, (0.8, 0.62, 0.28, 1))):
        bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=dia / 2, depth=length)
        o = bpy.context.active_object
        mat = bpy.data.materials.new("m"); mat.diffuse_color = col
        mat.use_nodes = True; mat.node_tree.nodes["Principled BSDF"].inputs[0].default_value = col
        o.data.materials.append(mat)
        # blender cylinder axis z; in unity the shell part's axis is x: rotate z->x in unity terms
        Rpart = Rs @ qmat(euler(0, 90, 0))   # unity: z -> x
        tpart = Rs @ np.asarray(pos, float) + ts
        # the blender primitive's own axis is blender z = unity y... build directly: map unity part frame to blender
        Mb = to_blender(Rpart, tpart)
        o.matrix_world = Mb @ Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
        shell_parts.append(o)


def place(obj, Rm, t):
    obj.matrix_world = to_blender(Rm, t)


def render(name):
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------- shotgun (Player.HeldPose + Shotgun.Pose)
hand_pos = np.array([0.13, -0.2, 0.3])
hand_rot = qmat(euler(0, -91, 0))


def gun_pose(k=0.0, r=0.0, pump_c=0.0, bump=0.0):
    dp = np.array([-0.06 * r, 0.06 * r + 0.015 * k - 0.012 * pump_c - 0.006 * bump, 0.02 * r - 0.07 * k - 0.03 * pump_c + 0.008 * bump])
    dr = qmul(qmul(aa(-9 * k - 12 * r + 4 * pump_c + 2 * bump, R), aa(-55 * r, F)), aa(-8 * r, U))
    return qmat(dr) @ hand_rot, hand_pos + dp


hammer.hide_render = True
frames = []
for name, kw, shell_t in (("gun_rest", {}, None), ("gun_kick", dict(k=1.0), None), ("gun_pump", dict(pump_c=1.0), None),
                          ("gun_reload_a", dict(r=1.0), 0.04), ("gun_reload_b", dict(r=1.0), 0.24), ("gun_reload_c", dict(r=1.0, bump=0.8), 0.33)):
    Rm, t = gun_pose(**kw)
    place(gun, Rm, t)
    pump.location = pump_rest
    pump.location.x = pump_rest.x - 0.075 * kw.get("pump_c", 0.0)
    if shell_t is not None:
        up = smooth((shell_t - 0.04) / 0.2)
        push = min(1, max(0, (shell_t - 0.24) / (0.34 + 0.05 - 0.24))) ** 2
        pos = lerp(lerp((-0.005, -0.08, 0.03), (0.0, -0.017, 0.0), up), (0.095, 0.006, 0.0), push)
        shell((Rm, t), pos, 35 + (0 - 35) * up)
    else:
        shell(None, None, None)
    render(name)
    frames.append(name)
shell(None, None, None)

# ---------------------------------------------------------------- hammer (Player.HeldPose + Hammer.Pose)
gun.hide_render = True
pump.hide_render = True
hammer.hide_render = False
h_pos = np.array([0.2, -0.27, 0.38])
h_rot = look((1, 0, 0), (0, -0.6, 0.8))
back, hit = np.array([0.05, 0.06, -0.05]), np.array([-0.08, 0.04, 0.16])
for name, a, yaw, p in (("hammer_rest", 0.0, 0.0, np.zeros(3)), ("hammer_windup", -35.0, 0.0, back), ("hammer_strike", 40.0, -12.0, hit)):
    dr = qmul(aa(yaw, U), qmul(aa(a, R), aa(-a * 0.2, F)))
    place(hammer, qmat(dr) @ h_rot, h_pos + p)
    render(name)
print("rendered", frames)
