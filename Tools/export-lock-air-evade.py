"""
Retargets, exaggerates, and exports `SourceFBX/Aerial Evade.fbx` (Mixamo 30fps, exact frames 47..76)
into a stylized airborne follow-up dodge (`lock-air-evade.json`, 47f / 0.7667s @ 60fps, cancelFrame=34)
chained mid-air after `LockAirCorkscrew` on Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`).

Design (`Docs/animation-direction.md` — 45.71 deg orthographic gameplay-camera choreography):
  - Aligns the authentic B-Twist / Butterfly aerial spin travel trajectory (`m47..m76`) directly forward
    along `+X_g` (`state.RollDir` in Unity) so Niko rockets smoothly along the player's evade direction.
  - Neutral airborne Hips Y (`0.52` model units = `1.12m` world) matches `LockAirCorkscrew` cleanly so
    real Unity ballistic gravity drives `root.position.y` with zero vertical snap or double-lift.
  - 4-phase anime choreography with exaggerated poses & deliberate limb roles:
      1. `f00..f09` (src `m47..m53`): Aerial mid-flight whip-open (replaces grounded floor-pushoff knee
         extension with a dynamic airborne tucked spring-open, arched spine, leading open-palm reach &
         clenched trailing hikite torque pull).
      2. `f10..f28` (src `m53..m65`): Blazing horizontal 360-deg B-Twist barrel roll — deepened horizontal
         plane for dramatic 45.71-deg orthographic silhouette, razor-straight darting Left leg with pointed
         toes, high-pumped tucked Right knee, tight clenched chest-wrap Left arm.
      3. `f29..f39` (src `m65..m72`): Dramatic anime aerial whip-out — Right leg whips sky-high into a
         long diagonal lance while Left leg drops underneath to spot landing; asymmetric counterbalance
         arms (high bent-elbow Right guard + low open-palm Left floor-spotter, zero symmetrical flapping).
      4. `f40..f46` (src `m72..m76`): Poised aerial landing-gather — rights torso cleanly out of horizontal
         pitch into an athletic forward-angled landing tuck with head up spotting target, ready for
         ballistic touchdown cushion or ground landing transition.

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lock-air-evade.py
"""
import importlib.util
import math
import os
from mathutils import Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "Aerial Evade.fbx")
OUT_JSON = os.path.join(LOCAL_DATA, "lock-air-evade.json")

_spec = importlib.util.spec_from_file_location("block_step_helpers", os.path.join(SCRIPT_DIR, "export-block-and-step.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS  # 60.0
AX_YAW = _mod.AX_YAW
clamp = _mod.clamp
make_euler_gltf = _mod.make_euler_gltf
sample_cubic_so3 = _mod.sample_cubic_so3
load_rest_pose = _mod.load_rest_pose
extract_mixamo_fbx = _mod.extract_mixamo_fbx
build_hand_finger_deltas = _mod.build_hand_finger_deltas
write_clip_json = _mod.write_clip_json


def smoothstep01(t):
    u = clamp(t, 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)

SRC_START_F = 47.0
SRC_END_F = 76.0
TOTAL_FRAMES = 47       # 46 intervals / 60fps = 0.7667s
CANCEL_FRAME = 34       # Opens early cancel after aerial whip-out & touchdown gather
AIR_HIPS_MODEL_Y = 0.52 # 0.52 * 2.155 = 1.12m world (matches LockAirCorkscrew!)


def apply_local_overlays(q_local, local_overlays):
    out = dict(q_local)
    for bn, dq in local_overlays.items():
        if bn in out:
            out[bn] = (out[bn] @ dq).normalized()
    return out


def apply_world_overlays(q_local, order, parents, world_overlays):
    w = {}
    for bn in order:
        p = parents[bn]
        w[bn] = (w[p] @ q_local[bn]).normalized() if (p and p in w) else q_local[bn].copy()
    acc = {}
    w_out = {}
    for bn in order:
        p = parents[bn]
        pa = acc[p] if (p and p in acc) else Quaternion((1.0, 0.0, 0.0, 0.0))
        d = world_overlays.get(bn, Quaternion((1.0, 0.0, 0.0, 0.0)))
        a = (pa @ d).normalized()
        acc[bn] = a
        w_out[bn] = (a @ w[bn]).normalized()
    out = {}
    for bn in order:
        p = parents[bn]
        out[bn] = (w_out[p].inverted() @ w_out[bn]).normalized() if (p and p in w_out) else w_out[bn].copy()
    return out


def blend_finger_pose(q_local, rest_local, order, parents, side, fist_w, spread_w=0.0, blend=1.0):
    wd = build_hand_finger_deltas(side, fist_w=fist_w, spread_w=spread_w)
    # Build target local quats from rest + finger deltas
    rest_with_fingers = apply_world_overlays(rest_local, order, parents, wd)
    out = dict(q_local)
    b = clamp(blend, 0.0, 1.0)
    for bn in wd:
        if bn in out and bn in rest_with_fingers:
            qa = out[bn].normalized()
            qb = rest_with_fingers[bn].normalized()
            if qa.dot(qb) < 0.0:
                qb = -qb
            out[bn] = qa.slerp(qb, b).normalized()
    return out


def right_hips_towards_athletic_gather(q_hips, rest_hips_q, upright_blend, target_pitch_deg=24.0):
    """
    Smoothly brings the horizontal B-Twist hips pitch back toward an athletic FORWARD-leaning
    mid-air superhero landing-readiness pose (in glTF space, +pitch leans chest forward over knees)
    across the final gather frames `f38..f46`, facing squarely along the flight direction (+X_g).
    """
    b = clamp(upright_blend, 0.0, 1.0)
    if b <= 1e-5:
        return q_hips.copy()
    target_d = make_euler_gltf(pitch_deg=target_pitch_deg, yaw_deg=0.0, roll_deg=0.0)
    target_q = (target_d @ rest_hips_q).normalized()
    qa = q_hips.normalized()
    qb = target_q
    if qa.dot(qb) < 0.0:
        qb = -qb
    return qa.slerp(qb, b).normalized()


def build_pose_from_deltas(rest_local, order, parents, wd, hips_d=None):
    q_base = dict(rest_local)
    if hips_d is not None:
        q_base["Hips"] = (hips_d @ rest_local["Hips"]).normalized()
    return apply_world_overlays(q_base, order, parents, wd)


def slerp_pose(pose_a, pose_b, order, t):
    u = clamp(t, 0.0, 1.0)
    out = {}
    for bn in order:
        qa = pose_a[bn].normalized()
        qb = pose_b[bn].normalized()
        if qa.dot(qb) < 0.0:
            qb = -qb
        out[bn] = qa.slerp(qb, u).normalized()
    return out


def make_aerial_entry_pose(rest_local, order, parents, entry_yaw_deg=0.0):
    """
    Mid-air coiled Butterfly-whip entry pose (replaces grounded crouch m47 so chaining straight
    out of the airborne Corkscrew Drill looks 100% mid-flight, never standing on an invisible floor!).
    Verified glTF signs: -pitch leans chest forward, +pitch raises thigh forward, -pitch bends knee,
    -pitch points foot/toes, +pitch lifts head up.
    """
    hips_d = make_euler_gltf(pitch_deg=-30.0, yaw_deg=entry_yaw_deg, roll_deg=-18.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-8.0, roll_deg=-6.0),
        "Spine1": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-10.0, roll_deg=-6.0),
        "Spine2": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-8.0, roll_deg=-4.0),
        "Neck": make_euler_gltf(pitch_deg=18.0, yaw_deg=14.0),
        "Head": make_euler_gltf(pitch_deg=20.0, yaw_deg=16.0),
        # Airborne split tuck: Right thigh high-forward, Left thigh swept back-out, pointed toes
        "RightUpLeg": make_euler_gltf(pitch_deg=64.0, yaw_deg=-12.0, roll_deg=-18.0),
        "RightLeg": make_euler_gltf(pitch_deg=-94.0),
        "RightFoot": make_euler_gltf(pitch_deg=-32.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-26.0, yaw_deg=14.0, roll_deg=18.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-68.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-34.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        # Purposeful asymmetric martial arms: Right arm sweeping forward-out along flight, Left clenched hikite torque pull
        "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=14.0),
        "RightArm": make_euler_gltf(pitch_deg=56.0, yaw_deg=32.0, roll_deg=26.0),
        "RightForeArm": make_euler_gltf(pitch_deg=14.0, yaw_deg=48.0, roll_deg=-10.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-14.0),
        "LeftArm": make_euler_gltf(pitch_deg=-24.0, yaw_deg=-36.0, roll_deg=-48.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-88.0, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.20, spread_w=0.80))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.95, spread_w=0.0))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_aerial_gather_pose(rest_local, order, parents, exit_yaw_deg=0.0):
    """
    Heroic forward-leaning mid-air landing-spot pose at clip end (`f46`):
    Chest angled athletically forward (-24 deg pitch) over coiled bent knees underneath,
    head up spotting the landing/target, Left open palm reaching low-forward ready to brace,
    Right arm swept back-up as a compact bent-elbow balance wing!
    """
    hips_d = make_euler_gltf(pitch_deg=-24.0, yaw_deg=exit_yaw_deg, roll_deg=4.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-11.0, yaw_deg=-5.0),
        "Spine1": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-5.0),
        "Spine2": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-4.0),
        "Neck": make_euler_gltf(pitch_deg=20.0, yaw_deg=8.0),
        "Head": make_euler_gltf(pitch_deg=22.0, yaw_deg=10.0),
        # Coiled athletic superhero landing tuck: Left lead leg ready to catch, Right leg tucked dynamically behind
        "LeftUpLeg": make_euler_gltf(pitch_deg=64.0, yaw_deg=10.0, roll_deg=14.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-80.0),
        "LeftFoot": make_euler_gltf(pitch_deg=14.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=6.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=20.0, yaw_deg=-14.0, roll_deg=-16.0),
        "RightLeg": make_euler_gltf(pitch_deg=-90.0),
        "RightFoot": make_euler_gltf(pitch_deg=-22.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-8.0),
        # Asymmetric superhero landing arms: Left low open-palm floor spotter, Right high compact counterweight wing
        "LeftShoulder": make_euler_gltf(pitch_deg=12.0, yaw_deg=-12.0),
        "LeftArm": make_euler_gltf(pitch_deg=54.0, yaw_deg=-20.0, roll_deg=-30.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=-30.0),
        "RightShoulder": make_euler_gltf(pitch_deg=-12.0, yaw_deg=18.0),
        "RightArm": make_euler_gltf(pitch_deg=-30.0, yaw_deg=38.0, roll_deg=44.0),
        "RightForeArm": make_euler_gltf(pitch_deg=-12.0, yaw_deg=62.0),
    }
    wd.update(build_hand_finger_deltas("Left", fist_w=0.05, spread_w=0.92))
    wd.update(build_hand_finger_deltas("Right", fist_w=0.88, spread_w=0.0))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def extract_yaw_deg(q_hips, rest_hips_q):
    d = (q_hips @ rest_hips_q.inverted()).normalized()
    fwd = d @ Vector((1.0, 0.0, 0.0))
    return math.degrees(math.atan2(-fwd.z, fwd.x))


def remap_source_frame(f_idx):
    """
    Non-uniform anime timing curve over exact Mixamo frames `m47..m76`:
      - f00..f09 (0.00..0.15s): Snappy aerial whip-open (m47.0 -> m53.0)
      - f09..f28 (0.15..0.47s): Explosive 360-deg horizontal B-Twist spin (m53.0 -> m65.5)
      - f28..f39 (0.47..0.65s): Expressive hang-time aerial leg whip-out (m65.5 -> m71.8)
      - f39..f46 (0.65..0.77s): Crisp athletic landing-gather (m71.8 -> m76.0)
    """
    knots = [
        (0.0,  47.0),
        (4.0,  49.8),
        (9.0,  53.0),
        (16.0, 57.8),
        (22.0, 61.8),
        (28.0, 65.5),
        (34.0, 68.8),
        (39.0, 71.8),
        (46.0, 76.0),
    ]
    x = float(f_idx)
    if x <= knots[0][0]:
        return knots[0][1]
    for i in range(len(knots) - 1):
        x0, y0 = knots[i]
        x1, y1 = knots[i + 1]
        if x <= x1:
            u = (x - x0) / max(1e-6, x1 - x0)
            return y0 + (y1 - y0) * u
    return knots[-1][1]


def bell(f, center, half_width):
    d = abs(f - center) / max(1e-6, half_width)
    if d >= 1.0:
        return 0.0
    return 0.5 * (1.0 + math.cos(math.pi * d))


def band(f, lo, hi, fade=3.0):
    if f <= lo - fade or f >= hi + fade:
        return 0.0
    if f < lo:
        return smoothstep01((f - (lo - fade)) / max(1e-6, fade))
    if f > hi:
        return smoothstep01(((hi + fade) - f) / max(1e-6, fade))
    return 1.0


def bl_vec_to_gltf(v_bl):
    # Blender Niko_Body space: -Y = forward, -X = right, +Z = up
    # glTF space:              +X = forward, +Z = right, +Y = up
    return Vector((-v_bl.y, v_bl.z, -v_bl.x))


def export_lock_air_evade():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()

    # Probe unrotated Mixamo travel vector across m47..m76 in glTF space so flight aligns dead-on +X_g!
    f_start, _, raw_hp0_bl, _ = extract_mixamo_fbx(SRC_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    i47 = int(SRC_START_F) - f_start
    i76 = int(SRC_END_F) - f_start
    p47_g = bl_vec_to_gltf(raw_hp0_bl[i47])
    p76_g = bl_vec_to_gltf(raw_hp0_bl[i76])
    travel_g = Vector((p76_g.x - p47_g.x, 0.0, p76_g.z - p47_g.z))
    # Quaternion((0,1,0), a) maps (x, 0, z) -> (x*cos(a) + z*sin(a), 0, -x*sin(a) + z*cos(a)).
    # Aligning travel_g onto (+|travel|, 0) requires a = atan2(travel_g.z, travel_g.x).
    yaw_align_deg = math.degrees(math.atan2(travel_g.z, travel_g.x))
    yaw_align_q = make_euler_gltf(yaw_deg=yaw_align_deg)
    print(f"Aerial Evade m47..m76 glTF travel=({travel_g.x:.3f}, {travel_g.z:.3f}) len={travel_g.length:.3f}m -> yaw_align={yaw_align_deg:.1f} deg")

    f_start, raw_q, raw_hp_bl, _ = extract_mixamo_fbx(SRC_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=yaw_align_deg)
    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    raw_hp_g = [yaw_align_q @ (bl_vec_to_gltf(p) - p47_g) for p in raw_hp_bl]
    print(f"Aligned flight delta m47->m76: fwd={raw_hp_g[i76].x:.3f}m, right={raw_hp_g[i76].z:.3f}m")

    entry_yaw = extract_yaw_deg(raw_q[i47]["Hips"], rest_local["Hips"])
    # Check m73..m76 natural heading so gather rights pitch cleanly without snapping yaw 180 deg!
    exit_yaw = extract_yaw_deg(raw_q[i76]["Hips"], rest_local["Hips"])
    print(f"Aligned m47 yaw={entry_yaw:.1f} deg, m76 yaw={exit_yaw:.1f} deg")
    q_entry_pose = make_aerial_entry_pose(rest_local, order, parents, entry_yaw_deg=entry_yaw)
    q_gather_pose = make_aerial_gather_pose(rest_local, order, parents, exit_yaw_deg=exit_yaw)

    frames_q = []
    frames_hips_pos = []
    frames_root = []

    for f in range(TOTAL_FRAMES):
        src_f = remap_source_frame(f)
        t_idx = src_f - float(f_start)

        # C1 cubic SO(3) quaternion sampling from authentic Mixamo frames m47..m76
        q_pose = {bn: sample_cubic_so3(per_bone[bn], t_idx) for bn in order}

        # Sample aligned horizontal root delta (metadata; MoveRollController drives ballistic glide)
        i0 = max(0, min(len(raw_hp_g) - 2, int(math.floor(t_idx))))
        u = clamp(t_idx - i0, 0.0, 1.0)
        hp_s = raw_hp_g[i0].lerp(raw_hp_g[i0 + 1], u)
        frames_root.append([round(hp_s.x, 4), round(hp_s.z, 4)])

        # -----------------------------------------------------------------------
        # Stylized Anime Exaggeration & Aerial Adaptation (45.71 deg Ortho Readability)
        # -----------------------------------------------------------------------
        w_entry = smoothstep01(1.0 - f / 7.5) if f < 8 else 0.0
        w_spin = band(f, 12.0, 26.0, fade=4.0)
        w_whip = bell(f, 34.0, 6.0)
        w_gather = smoothstep01((f - 39.0) / 7.0) if f >= 40 else 0.0

        # Apply subtle local-space anatomical exaggerations across the authentic B-Twist & whip-out!
        loc = {}

        # Spine athletic arch during horizontal B-Twist & whip-out (+pitch = arch back/open chest)
        spine_arch = 7.0 * w_spin + 5.0 * w_whip
        loc["Spine"] = make_euler_gltf(pitch_deg=spine_arch * 0.45)
        loc["Spine1"] = make_euler_gltf(pitch_deg=spine_arch * 0.55)
        loc["Spine2"] = make_euler_gltf(pitch_deg=spine_arch * 0.45)

        # Legs:
        # - Spin (f12..f26): Left leg razor-straight dart with pointed toes; Right knee pumps tighter!
        # - Whip-out (f28..f38): Right leg whips even higher into a dramatic diagonal lance with pointed toes!
        loc["LeftUpLeg"] = make_euler_gltf(pitch_deg=-12.0 * w_spin)
        loc["LeftLeg"] = make_euler_gltf(pitch_deg=16.0 * w_spin)
        loc["LeftFoot"] = make_euler_gltf(pitch_deg=-26.0 * w_spin - 14.0 * w_whip)
        loc["LeftToeBase"] = make_euler_gltf(pitch_deg=-12.0 * (w_spin + w_whip))

        loc["RightUpLeg"] = make_euler_gltf(pitch_deg=14.0 * w_spin - 20.0 * w_whip)
        loc["RightLeg"] = make_euler_gltf(pitch_deg=-16.0 * w_spin + 18.0 * w_whip)
        loc["RightFoot"] = make_euler_gltf(pitch_deg=-24.0 * w_spin - 28.0 * w_whip)
        loc["RightToeBase"] = make_euler_gltf(pitch_deg=-14.0 * (w_spin + w_whip))

        # Tighter martial elbows during launch/spin so arms never look like wide straight-out flapping
        w_launch_arm = bell(f, 9.5, 4.5)
        loc["LeftForeArm"] = make_euler_gltf(yaw_deg=-30.0 * w_launch_arm - 14.0 * w_spin)
        loc["RightForeArm"] = make_euler_gltf(yaw_deg=14.0 * w_spin + 10.0 * w_whip)

        q_pose = apply_local_overlays(q_pose, loc)

        # Purposeful anime finger poses across authentic Mixamo frames
        l_fist = clamp(0.92 * w_spin + 0.10 * w_whip + 0.35 * w_launch_arm, 0.0, 1.0)
        l_spread = clamp(0.85 * w_whip + 0.55 * w_launch_arm, 0.0, 1.0)
        r_fist = clamp(0.95 * w_spin + 0.85 * w_whip + 0.65 * w_launch_arm, 0.0, 1.0)
        r_spread = clamp(0.35 * w_launch_arm, 0.0, 1.0)
        q_pose = blend_finger_pose(q_pose, rest_local, order, parents, "Left", fist_w=l_fist, spread_w=l_spread, blend=0.92)
        q_pose = blend_finger_pose(q_pose, rest_local, order, parents, "Right", fist_w=r_fist, spread_w=r_spread, blend=0.92)

        # Blend mid-air coiled entry (f00..f07) and forward-leaning superhero landing gather (f40..f46)
        if w_entry > 0.0:
            q_pose = slerp_pose(q_pose, q_entry_pose, order, w_entry)
        if w_gather > 0.0:
            q_pose = slerp_pose(q_pose, q_gather_pose, order, w_gather)

        frames_q.append(q_pose)
        # Keep airborne Hips Y neutral at 0.52 (1.12m world, matching LockAirCorkscrew), dipping subtly into landing gather
        hips_y = AIR_HIPS_MODEL_Y - 0.05 * w_gather
        frames_hips_pos.append(Vector((0.0, hips_y, 0.0)))

    write_clip_json(
        OUT_JSON,
        "Niko_LockAirEvade",
        order,
        frames_q,
        frames_hips_pos,
        frames_root,
        cancel_frame=CANCEL_FRAME,
    )
    print(f"Done! Exported {OUT_JSON} ({TOTAL_FRAMES}f / {(TOTAL_FRAMES - 1) / FPS:.4f}s @ 60fps, cancelFrame={CANCEL_FRAME})")


if __name__ == "__main__":
    export_lock_air_evade()
