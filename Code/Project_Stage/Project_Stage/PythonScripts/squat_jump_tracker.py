# stream_squat_jump_airborne.py
import sys, os, socket, struct, argparse, json, threading, time
import numpy as np
from collections import deque

HOST = "127.0.0.1"
DEFAULT_PORT = 5061
DEFAULT_CTRL_PORT = 5062

# ---------------- args ----------------
def pos_int(s: str) -> int:
    try:
        v = int(s)
        if v <= 0:
            raise ValueError
        return v
    except Exception:
        raise argparse.ArgumentTypeError(f"Port must be a positive integer, got {s!r}")

ap = argparse.ArgumentParser(description="Squat & Jump streamer (adaptive thresholds, 3D knee, airborne-gated jumps)")
ap.add_argument("source", help="Video path or '0' for webcam")
ap.add_argument("port", nargs="?", type=pos_int, default=DEFAULT_PORT)
ap.add_argument("--ctrl_port", type=pos_int, default=DEFAULT_CTRL_PORT)

# model/scaler + labeling (telemetry only)
ap.add_argument("--model", default=None, help="override model path (.keras)")
ap.add_argument("--conf", type=float, default=0.65, help="prob threshold for model labels (not used for gating)")

# physics/scale
ap.add_argument("--athlete_height_cm", type=float, default=175.0, help="used for cm/px estimate")

# squat/jump quality filters
ap.add_argument("--min_squat_depth_cm", type=float, default=8.0, help="drop squat reps shallower than this")
ap.add_argument("--min_jump_height_cm", type=float, default=5.0, help="drop jumps lower than this (apex delta)")

# airborne gating
ap.add_argument("--clearance_cm", type=float, default=3.0, help="feet must clear ground baseline by this much")
ap.add_argument("--min_air_frames", type=int, default=3, help="consecutive frames off ground to accept takeoff")

# jump precondition
ap.add_argument("--need_squat_before_jump", type=int, default=1, help="1=require a squat before a jump, 0=off")

# legacy
ap.add_argument("--squat_knee_deg", type=float, default=145.0, help="legacy threshold (not used for gating)")

# ---- NEW: adaptive squat thresholds ----
ap.add_argument("--auto_calibrate", type=int, default=1, help="1=learn thresholds per video, 0=use fixed values")
ap.add_argument("--calib_seconds", type=float, default=4.0, help="duration to learn standing angle opportunistically")
ap.add_argument("--target_delta_deg", type=float, default=65.0, help="target = stand_angle - delta (clamped)")
ap.add_argument("--release_delta_deg", type=float, default=25.0, help="release = stand_angle - delta (clamped)")

# Fixed (used when auto_calibrate=0)
ap.add_argument("--squat_target_deg", type=float, default=100.0, help="fixed target knee angle (deg)")
ap.add_argument("--squat_release_deg", type=float, default=150.0, help="fixed release knee angle (deg)")

# Time-based debounces (robust across FPS)
ap.add_argument("--hold_ms", type=int, default=60, help="hold at/under target for this many ms to count")
ap.add_argument("--release_ms", type=int, default=150, help="need this many ms above release to re-arm")
ap.add_argument("--refractory_ms", type=int, default=120, help="extra cooldown after release (prevents bounce)")

# Visibility / world landmarks / ground bootstrap
ap.add_argument("--min_knee_vis", type=float, default=0.30, help="min vis per joint to trust a knee angle")
ap.add_argument("--foot_min_vis", type=float, default=0.50, help="min vis per foot to gate airborne")
ap.add_argument("--floor_init_frames", type=int, default=6, help="grounded frames needed to trust baseline")
ap.add_argument("--floor_bootstrap_frames", type=int, default=30, help="frames to bootstrap ground if not standing")
ap.add_argument("--use_world", type=int, default=1, help="1=use 3D world landmarks for knee angle when available")

# Debug
ap.add_argument("--debug_overlay", type=int, default=0, help="1=draw debug text")
ap.add_argument("--debug_log", type=int, default=0, help="1=print squat/jump events")

args, _ = ap.parse_known_args()

SRC, PORT, CTRL_PORT = args.source, args.port, args.ctrl_port
ATH_CM = float(args.athlete_height_cm)
CONF_T = float(args.conf)

MIN_SQUAT_CM = float(args.min_squat_depth_cm)
MIN_JUMP_CM  = float(args.min_jump_height_cm)

CLEARANCE_CM   = float(args.clearance_cm)
MIN_AIR_FRAMES = max(1, int(args.min_air_frames))

NEED_SQUAT_BEFORE_JUMP = bool(int(args.need_squat_before_jump))

AUTO_CAL = bool(int(args.auto_calibrate))
CALIB_SEC = float(args.calib_seconds)
TARGET_DELTA = float(args.target_delta_deg)
RELEASE_DELTA = float(args.release_delta_deg)

FIX_TARGET_DEG = float(args.squat_target_deg)
FIX_RELEASE_DEG = float(args.squat_release_deg)

HOLD_MS = max(1, int(args.hold_ms))
RELEASE_MS = max(1, int(args.release_ms))
REFRACT_MS = max(1, int(args.refractory_ms))

MIN_KNEE_VIS = float(args.min_knee_vis)
FOOT_MIN_VIS = float(args.foot_min_vis)
FLOOR_INIT_FRAMES = max(1, int(args.floor_init_frames))
FLOOR_BOOTSTRAP_FRAMES = max(5, int(args.floor_bootstrap_frames))
USE_WORLD = bool(int(args.use_world))

DEBUG_OVERLAY = bool(int(args.debug_overlay))
DEBUG_LOG = bool(int(args.debug_log))

# ---------------- ctrl server ----------------
_stop_flag = threading.Event()
def ctrl_server():
    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    try:
        srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        srv.bind((HOST, CTRL_PORT)); srv.listen(1)
        while not _stop_flag.is_set():
            srv.settimeout(0.5)
            try:
                c, _ = srv.accept()
            except socket.timeout:
                continue
            with c:
                try:
                    data = c.recv(1024)
                    if data and b"STOP" in data.upper():
                        _stop_flag.set()
                        break
                except:
                    pass
    finally:
        try: srv.close()
        except: pass

threading.Thread(target=ctrl_server, daemon=True).start()

# ---------------- socket main ----------------
srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
try:
    srv.bind((HOST, PORT)); srv.listen(1)
    print(f"[INFO] Waiting for WPF on {HOST}:{PORT}", flush=True)
    conn, addr = srv.accept()
    conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    print(f"[INFO] Connected: {addr}", flush=True)
except Exception as e:
    print(f"[ERROR] Socket error: {e}", flush=True)
    try: srv.close()
    except: pass
    sys.exit(1)

# ---------------- heavy deps ----------------
try:
    import cv2, mediapipe as mp
    from tensorflow.keras.models import load_model
    import joblib
except Exception as e:
    print(f"[ERROR] Import failed: {e}", flush=True)
    try: conn.close()
    except: pass
    srv.close(); sys.exit(1)

# ---------------- paths ----------------
base_dir = os.path.dirname(os.path.abspath(__file__))
model_path_candidates = [
    args.model,
    os.path.join(base_dir, "squat_jump_best.keras"),
    os.path.join(base_dir, "squat_jump_model.keras"),
]
model_path_candidates = [p for p in model_path_candidates if p]

scaler_path_joblib = os.path.join(base_dir, "squat_jump_baseline.joblib")  # optional
scaler_arrays_mean = os.path.join(base_dir, "scaler_mean.npy")
scaler_arrays_scale = os.path.join(base_dir, "scaler_scale.npy")

# ---------------- model/scaler ----------------
_use_model = False
_model = None
_in_dim = None
_scaler_type = None
_scaler_obj = None

def load_scaler():
    if os.path.exists(scaler_path_joblib):
        try:
            obj = joblib.load(scaler_path_joblib)
            if hasattr(obj, "transform"):
                return "joblib", obj
            if isinstance(obj, dict) and ("mean" in obj and "scale" in obj):
                mean = np.array(obj["mean"], dtype=np.float32)
                scale = np.array(obj["scale"], dtype=np.float32)
                return "arrays", (mean, scale)
        except Exception as e:
            print(f"[WARN] Failed to load joblib scaler: {e}", flush=True)
    if os.path.exists(scaler_arrays_mean) and os.path.exists(scaler_arrays_scale):
        try:
            mean = np.load(scaler_arrays_mean).astype(np.float32)
            scale = np.load(scaler_arrays_scale).astype(np.float32)
            return "arrays", (mean, scale)
        except Exception as e:
            print(f"[WARN] Failed to load scaler arrays: {e}", flush=True)
    return None, None

def scale_feats(x: np.ndarray) -> np.ndarray:
    try:
        if _scaler_type == "joblib" and hasattr(_scaler_obj, "transform"):
            return _scaler_obj.transform(x)
        if _scaler_type == "arrays":
            mean, scale = _scaler_obj
            n = min(x.shape[1], mean.size, scale.size)
            x2 = x.copy(); x2[:, :n] = (x[:, :n] - mean[:n]) / (scale[:n] + 1e-8)
            return x2
    except Exception as e:
        print(f"[WARN] Scaling failed, using raw features: {e}", flush=True)
    return x

def safe_softmax(v):
    v = np.asarray(v, dtype=np.float32).reshape(-1)
    v = v - np.max(v)
    e = np.exp(v); s = e.sum() + 1e-8
    return e / s

try:
    model_loaded = False
    for mpth in model_path_candidates:
        if mpth and os.path.exists(mpth):
            _model = load_model(mpth)
            model_loaded = True
            print(f"[INFO] Loaded model: {mpth}", flush=True)
            break
    if model_loaded:
        try: _in_dim = int(_model.inputs[0].shape[-1])
        except Exception: _in_dim = 20
        _scaler_type, _scaler_obj = load_scaler()
        _use_model = True
        print(f"[INFO] Model mode enabled. Input dim={_in_dim}", flush=True)
    else:
        print("[INFO] No model found; labeling will use heuristics only.", flush=True)
except Exception as e:
    print(f"[WARN] Model/scaler load failed: {e}\n[INFO] Falling back to heuristics.", flush=True)
    _use_model = False

# ---------------- mediapipe ----------------
mp_pose = mp.solutions.pose
pose = mp_pose.Pose(static_image_mode=False, model_complexity=1,
                    enable_segmentation=False, smooth_landmarks=True)
draw = mp.solutions.drawing_utils
Pl = mp_pose.PoseLandmark

# ---------------- helpers ----------------
EMA_ALPHA_POS   = 0.2
EMA_ALPHA_SCALE = 0.1
BASELINE_BETA   = 0.02
GRAVITY = 9.81
MAX_FLIGHT_SEC = 3.0

class Ema:
    def __init__(self, a, init=None): self.a=a; self.v=init
    def update(self, x):
        self.v = x if self.v is None else (self.a*x + (1-self.a)*self.v); return self.v

def get_xy(lmks, idx, w, h):
    lm = lmks[idx]; return float(lm.x*w), float(lm.y*h), float(lm.visibility)

def angle_from_pts(a, b, c):
    ba = a - b; bc = c - b
    denom = (np.linalg.norm(ba)*np.linalg.norm(bc) + 1e-8)
    cosv = float(np.clip(np.dot(ba, bc) / denom, -1.0, 1.0))
    return float(np.degrees(np.arccos(cosv)))

def knee_angle_best(lmks, world, min_vis=0.30):
    # gather joints & vis
    idx = Pl
    hips  = [(idx.LEFT_HIP.value, idx.LEFT_KNEE.value, idx.LEFT_ANKLE.value),
             (idx.RIGHT_HIP.value, idx.RIGHT_KNEE.value, idx.RIGHT_ANKLE.value)]
    best = None
    for (h,k,a) in hips:
        hv = lmks[h].visibility; kv = lmks[k].visibility; av = lmks[a].visibility
        conf = min(hv, kv, av)
        if conf < min_vis: continue
        if USE_WORLD and world is not None:
            A = np.array([world[h].x, world[h].y, world[h].z], dtype=np.float32)
            B = np.array([world[k].x, world[k].y, world[k].z], dtype=np.float32)
            C = np.array([world[a].x, world[a].y, world[a].z], dtype=np.float32)
        else:
            A = np.array([lmks[h].x, lmks[h].y], dtype=np.float32)
            B = np.array([lmks[k].x, lmks[k].y], dtype=np.float32)
            C = np.array([lmks[a].x, lmks[a].y], dtype=np.float32)
        ang = angle_from_pts(A, B, C)
        if (best is None) or (conf > best[1]):
            best = (ang, conf)
    return (best if best is not None else (None, 0.0))

def hip_mid(lmks, w, h):
    lx, ly,_ = get_xy(lmks, Pl.LEFT_HIP.value, w, h)
    rx, ry,_ = get_xy(lmks, Pl.RIGHT_HIP.value, w, h)
    return (lx+rx)*0.5, (ly+ry)*0.5

def person_px_h(lmks, h):
    top = min(lmks[Pl.NOSE.value].y, lmks[Pl.LEFT_SHOULDER.value].y, lmks[Pl.RIGHT_SHOULDER.value].y) * h
    bot = max(lmks[Pl.LEFT_HEEL.value].y, lmks[Pl.RIGHT_HEEL.value].y, lmks[Pl.LEFT_FOOT_INDEX.value].y, lmks[Pl.RIGHT_FOOT_INDEX.value].y) * h
    return max(1.0, bot - top)

def foot_parts(lmks, H):
    Lh = lmks[Pl.LEFT_HEEL.value]; Li = lmks[Pl.LEFT_FOOT_INDEX.value]
    Rh = lmks[Pl.RIGHT_HEEL.value]; Ri = lmks[Pl.RIGHT_FOOT_INDEX.value]
    footL_y = max(Lh.y * H, Li.y * H)
    footR_y = max(Rh.y * H, Ri.y * H)
    visL = min(Lh.visibility, Li.visibility)
    visR = min(Rh.visibility, Ri.visibility)
    return float(footL_y), float(footR_y), float(visL), float(visR)

def ms_to_frames(ms, fps):
    return max(1, int(round(ms * fps / 1000.0)))

# ---------------- video ----------------
src = 0 if (isinstance(SRC, str) and SRC.isdigit() and len(SRC) < 4) else SRC
cap = cv2.VideoCapture(src)
if not cap.isOpened():
    print(f"[ERROR] Could not open video source: {SRC}", flush=True)
    try: conn.close()
    except: pass
    srv.close(); sys.exit(1)

fps = cap.get(cv2.CAP_PROP_FPS)
if not fps or fps <= 1 or fps > 240:
    fps = 30.0
W = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH)) or 640
H = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT)) or 480

try:
    cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)
except Exception:
    pass

# time-based thresholds in frames (respect fps)
HOLD_N       = ms_to_frames(HOLD_MS, fps)
RELEASE_N    = ms_to_frames(RELEASE_MS, fps)
REFRACTORY_N = ms_to_frames(REFRACT_MS, fps)

# ---------------- protocol ----------------
HEADER_FMT = "!QiiII"  # [frame:uint64][squats:int32][jumps:int32][jpg_len:uint32][json_len:uint32]

# ---------------- state ----------------
hipx_ema = Ema(EMA_ALPHA_POS); hipy_ema = Ema(EMA_ALPHA_POS)
cm_per_px_ema = Ema(EMA_ALPHA_SCALE, init=(1.0 / (ATH_CM if ATH_CM > 0 else 175.0)))
baseline_h_px = None

groundL_ema = Ema(0.15)
groundR_ema = Ema(0.15)
ground_inited = False
ground_init_count = 0

# floor bootstrap buffers
bootL = deque(maxlen=FLOOR_BOOTSTRAP_FRAMES)
bootR = deque(maxlen=FLOOR_BOOTSTRAP_FRAMES)

frame_idx = 0
squat_count = 0
jump_count = 0
reps = []

# Jump FSM
in_flight = False
air_frames = 0
land_frames = 0
takeoff_frame = None
last_landing_frame = None
apex_y = None
active_jump_idx = None

# Squat FSM robust
SSTATE = "IDLE"  # IDLE -> DESCENT_ARMED -> COUNTED_WAIT_RELEASE -> REFRACTORY -> IDLE
squat_curr = None
active_squat_idx = None
recent_squat_seen = False
hold_frames = 0
release_frames = 0

# hip velocity for landing fallback
hipy_prev = None
hip_vel_ema = Ema(0.4, 0.0)

# auto-calibration
stand_angle_ema = Ema(0.05, 175.0)  # start near 175
calib_frames_target = int(round(CALIB_SEC * fps))
calib_frames_seen = 0

def get_thresholds():
    if not AUTO_CAL:
        return FIX_TARGET_DEG, FIX_RELEASE_DEG
    stand = stand_angle_ema.v if stand_angle_ema.v is not None else 175.0
    target = max(90.0, min(120.0, stand - TARGET_DELTA))
    release = max(target + 15.0, min(180.0, stand - RELEASE_DELTA))
    # guarantee ordering
    if release <= target + 10.0:
        release = target + 12.0
    return float(target), float(release)

try:
    while not _stop_flag.is_set():
        ok, frame = cap.read()
        if not ok:
            break
        frame_idx += 1
        t = frame_idx / fps

        rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        res = pose.process(rgb)

        p0=p1=p2=None  # optional model telemetry
        if res.pose_landmarks:
            lmks = res.pose_landmarks.landmark
            world = res.pose_world_landmarks.landmark if (USE_WORLD and res.pose_world_landmarks is not None) else None

            # scale (cm/px from person height)
            pph = person_px_h(lmks, H)
            if baseline_h_px is None: baseline_h_px = pph
            baseline_h_px = (1-BASELINE_BETA)*baseline_h_px + BASELINE_BETA*pph
            cm_per_px = cm_per_px_ema.update(ATH_CM / max(baseline_h_px, 1.0))

            # clearance in px (clamped)
            clearance_px = CLEARANCE_CM / max(cm_per_px, 1e-6)
            clearance_px = float(np.clip(clearance_px, 2.0, 25.0))
            ground_band_tol = clearance_px * 0.6 + 5.0

            # hip pos + velocity
            hx, hy = hip_mid(lmks, W, H)
            hipx = hipx_ema.update(hx); hipy = hipy_ema.update(hy)
            if hipy_prev is None: hipy_prev = hipy
            hip_vel_ema.update(hipy - hipy_prev)
            hipy_prev = hipy

            # best knee angle (3D when available)
            knee_min, knee_conf = knee_angle_best(lmks, world, MIN_KNEE_VIS)

            # auto-calibration of standing angle (when clearly extended & feet present)
            footL_y, footR_y, visL, visR = foot_parts(lmks, H)
            feet_visible = (visL >= FOOT_MIN_VIS) and (visR >= FOOT_MIN_VIS)

            if knee_min is not None and feet_visible and knee_min >= 165.0 and calib_frames_seen < calib_frames_target:
                stand_angle_ema.update(knee_min)
                calib_frames_seen += 1

            TARGET_DEG, RELEASE_DEG = get_thresholds()

            # floor bootstrap (works even if we don't see clean standing yet)
            if feet_visible:
                bootL.append(footL_y); bootR.append(footR_y)
                if not ground_inited:
                    if len(bootL) >= FLOOR_BOOTSTRAP_FRAMES//2 and len(bootR) >= FLOOR_BOOTSTRAP_FRAMES//2:
                        # bootstrap to 80th percentile (near-ground)
                        gL = float(np.percentile(np.array(bootL), 80))
                        gR = float(np.percentile(np.array(bootR), 80))
                        groundL_ema.v = gL; groundR_ema.v = gR
                        ground_inited = True
                        ground_init_count = 1

            # update ground when clearly grounded (improves baseline)
            on_ground_cand = feet_visible and (knee_min is not None and knee_min > 150.0)
            if on_ground_cand:
                groundL_ema.update(footL_y); groundR_ema.update(footR_y)
                ground_init_count = min(FLOOR_INIT_FRAMES, ground_init_count + 1)
            elif ground_inited and feet_visible and ground_init_count == 0:
                ground_init_count = 1

            groundL = groundL_ema.v if ground_inited else H-5
            groundR = groundR_ema.v if ground_inited else H-5

            # contact tests
            contactL = feet_visible and ((groundL - footL_y) <= (0.5 * clearance_px))
            contactR = feet_visible and ((groundR - footR_y) <= (0.5 * clearance_px))
            both_on   = contactL and contactR
            either_on = contactL or contactR
            both_off  = feet_visible and ((groundL - footL_y) > clearance_px) and ((groundR - footR_y) > clearance_px)
            either_off= feet_visible and (((groundL - footL_y) > clearance_px) or ((groundR - footR_y) > clearance_px))

            # ---------------- Squat FSM (robust, adaptive) ----------------
            if knee_min is None:
                # If knee angle unusable this frame, keep state but don't update holds/releases
                pass
            else:
                if SSTATE == "IDLE":
                    hold_frames = 0; release_frames = 0; active_squat_idx = None; squat_curr = None
                    if knee_min < max(TARGET_DEG + 30.0, RELEASE_DEG - 10.0):  # enter/arm on clear descent
                        SSTATE = "DESCENT_ARMED"
                        squat_curr = {"start_t": t, "start_f": frame_idx, "start_y": hipy, "min_y": hipy}
                        active_squat_idx = len(reps)
                        reps.append({"type":"squat","depth_cm":0.0,"start_f":int(frame_idx),"end_f":None})
                        if DEBUG_LOG:
                            print(f"[DBG] squat ARM f={frame_idx} knee={knee_min:.1f} tgt={TARGET_DEG:.1f}", flush=True)

                elif SSTATE == "DESCENT_ARMED":
                    if hipy is not None:
                        squat_curr["min_y"] = max(squat_curr["min_y"], hipy)
                    if knee_min <= TARGET_DEG:
                        hold_frames += 1
                    elif knee_min > (TARGET_DEG + 5.0):
                        hold_frames = max(0, hold_frames - 1)  # soft decay instead of instant reset

                    if hold_frames >= HOLD_N and baseline_h_px and baseline_h_px > 1 and active_squat_idx is not None:
                        depth_cm = max(0.0, (squat_curr["min_y"] - squat_curr["start_y"]) * (ATH_CM / baseline_h_px))
                        reps[active_squat_idx]["depth_cm"] = float(depth_cm)
                        reps[active_squat_idx]["end_f"] = int(frame_idx)

                        if depth_cm >= MIN_SQUAT_CM:
                            squat_count += 1
                            recent_squat_seen = True
                            SSTATE = "COUNTED_WAIT_RELEASE"
                            release_frames = 0
                            if DEBUG_LOG:
                                print(f"[DBG] squat COUNT f={frame_idx} depth_cm={depth_cm:.1f}", flush=True)
                        else:
                            if DEBUG_LOG:
                                print(f"[DBG] squat REJECT depth={depth_cm:.1f} (<{MIN_SQUAT_CM}) f={frame_idx}", flush=True)
                            # stay armed; allow deeper descent later

                elif SSTATE == "COUNTED_WAIT_RELEASE":
                    if knee_min > RELEASE_DEG:
                        release_frames += 1
                    else:
                        release_frames = 0
                    if release_frames >= RELEASE_N:
                        SSTATE = "REFRACTORY"
                        release_frames = 0
                        if DEBUG_LOG:
                            print(f"[DBG] squat RELEASED -> REFRACTORY f={frame_idx}", flush=True)

                elif SSTATE == "REFRACTORY":
                    release_frames += 1
                    if release_frames >= REFRACTORY_N:
                        SSTATE = "IDLE"
                        release_frames = 0
                        if DEBUG_LOG:
                            print(f"[DBG] squat REFRACTORY -> IDLE f={frame_idx}", flush=True)

            # ---------------- Jump FSM ----------------
            can_arm_jump = ground_inited and (ground_init_count >= FLOOR_INIT_FRAMES) and feet_visible

            if not in_flight:
                pre_ok = (not NEED_SQUAT_BEFORE_JUMP) or recent_squat_seen or (knee_min is not None and knee_min < TARGET_DEG)
                if pre_ok and can_arm_jump and (both_off or (either_off and air_frames >= MIN_AIR_FRAMES)):
                    air_frames += 1
                    if air_frames >= MIN_AIR_FRAMES:
                        in_flight = True
                        takeoff_frame = frame_idx - MIN_AIR_FRAMES + 1
                        apex_y = hipy
                        land_frames = 0

                        jump_count += 1
                        active_jump_idx = len(reps)
                        reps.append({
                            "type":"jump",
                            "hgt_cm": 0.0,
                            "flight_ms": 0.0,
                            "gct_ms": None if last_landing_frame is None else float((takeoff_frame - last_landing_frame) * 1000.0 / fps),
                            "takeoff_f": int(takeoff_frame),
                            "landing_f": None,
                            "landing_t": None,
                            "hgt_cm_ballistic": 0.0
                        })
                        if DEBUG_LOG:
                            print(f"[DBG] jump TAKEOFF f={takeoff_frame}", flush=True)
                        if last_landing_frame is not None:
                            for i in range(len(reps)-2, -1, -1):
                                r = reps[i]
                                if r.get("type")=="jump" and r.get("landing_f") is not None and r.get("gct_ms") is None:
                                    r["gct_ms"] = float((takeoff_frame - r["landing_f"]) * 1000.0 / fps)
                                    break
                        recent_squat_seen = False
                else:
                    air_frames = 0
            else:
                if (frame_idx - (takeoff_frame or frame_idx)) > int(MAX_FLIGHT_SEC * fps):
                    in_flight = False
                    active_jump_idx = None
                    air_frames = 0
                    land_frames = 0
                    apex_y = None
                    if DEBUG_LOG:
                        print(f"[DBG] jump TIMEOUT f={frame_idx}", flush=True)

                if hipy is not None and (apex_y is None or hipy < apex_y):
                    apex_y = hipy

                landed = False
                if feet_visible and (either_on or both_on):
                    land_frames += 1
                    landed = land_frames >= max(2, 2)  # small debounce
                else:
                    land_frames = 0
                    if ground_inited and (knee_min is not None and knee_min > 160.0):
                        band_y = 0.5 * (groundL + groundR)
                        if (hipy - band_y) >= -ground_band_tol and hip_vel_ema.v > 0.0:
                            landed = True

                if landed:
                    landing_frame = frame_idx
                    flight_ms = max(0.0, (landing_frame - takeoff_frame + 1) * 1000.0 / fps)
                    if baseline_h_px and baseline_h_px > 1:
                        hgt_cm = max(0.0, (hipy_ema.v - (apex_y if apex_y is not None else hipy_ema.v)) * (ATH_CM / baseline_h_px))
                    else:
                        hgt_cm = 0.0
                    height_m  = GRAVITY * ((flight_ms/1000.0) ** 2) / 8.0
                    height_cm_ballistic = height_m * 100.0

                    if active_jump_idx is not None:
                        reps[active_jump_idx]["hgt_cm"] = float(hgt_cm)
                        reps[active_jump_idx]["flight_ms"] = float(flight_ms)
                        reps[active_jump_idx]["landing_f"] = int(landing_frame)
                        reps[active_jump_idx]["landing_t"] = float(landing_frame / fps)
                        reps[active_jump_idx]["hgt_cm_ballistic"] = float(height_cm_ballistic)
                        if DEBUG_LOG:
                            print(f"[DBG] jump LAND f={landing_frame} h={hgt_cm:.1f} flt={flight_ms:.0f}", flush=True)

                    last_landing_frame = landing_frame
                    in_flight = False
                    active_jump_idx = None
                    air_frames = 0
                    land_frames = 0
                    apex_y = None

            # draw pose + optional debug text
            try:
                draw.draw_landmarks(frame, res.pose_landmarks, mp_pose.POSE_CONNECTIONS)
                if DEBUG_OVERLAY:
                    tgt, rel = TARGET_DEG, RELEASE_DEG
                    kn_txt = "nan" if knee_min is None else f"{knee_min:.1f}"
                    txt = f"knee:{kn_txt} (tgt:{tgt:.0f}/rel:{rel:.0f})  state:{SSTATE}  hold:{hold_frames} relc:{release_frames}  sq:{squat_count} jp:{jump_count}"
                    cv2.putText(frame, txt, (10, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (255,255,255), 1, cv2.LINE_AA)
            except Exception:
                pass

        # -------- averages & JSON --------
        squat_reps = [r for r in reps if r.get("type") == "squat"]
        jump_reps  = [r for r in reps if r.get("type") == "jump"]

        avg_depth = float(np.mean([r["depth_cm"] for r in squat_reps if r.get("depth_cm") is not None])) if squat_reps else 0.0
        avg_hgt   = float(np.mean([r["hgt_cm"]   for r in jump_reps  if r.get("hgt_cm")   is not None])) if jump_reps else 0.0
        avg_flt   = float(np.mean([r["flight_ms"] for r in jump_reps if r.get("flight_ms") is not None])) if jump_reps else 0.0
        gcts      = [r["gct_ms"] for r in jump_reps if r.get("gct_ms") is not None]
        avg_gct   = float(np.mean(gcts)) if gcts else 0.0

        last_rep = reps[-1] if reps else None
        last_payload = {}
        if last_rep:
            if last_rep["type"] == "squat":
                last_payload = {"landing_f": last_rep.get("end_f", None), "depth_cm": last_rep.get("depth_cm", 0.0)}
            else:
                last_payload = {
                    "landing_f": last_rep.get("landing_f", None),
                    "hgt_cm":    last_rep.get("hgt_cm", 0.0),
                    "flight_ms": last_rep.get("flight_ms", 0.0),
                    "gct_ms":    last_rep.get("gct_ms", None)
                }

        metrics = {
            "counts": {"squats": squat_count, "jumps": jump_count},
            "avg":    {"depth_cm": avg_depth, "hgt_cm": avg_hgt, "flt_ms": avg_flt, "gct_ms": avg_gct, "reps": len(reps)},
            "last":   last_payload,
            "last_id": (last_payload.get("landing_f") if last_payload else None),
            "gct_update": {}
        }
        metrics_bytes = json.dumps(metrics, separators=(",", ":")).encode("utf-8")

        ok, buf = cv2.imencode(".jpg", frame, [int(cv2.IMWRITE_JPEG_QUALITY), 80])
        if not ok:
            break
        jpg = buf.tobytes()

        header = struct.pack(HEADER_FMT, frame_idx, squat_count, jump_count, len(jpg), len(metrics_bytes))
        try:
            conn.sendall(header); conn.sendall(jpg); conn.sendall(metrics_bytes)
        except (BrokenPipeError, ConnectionResetError):
            break

        if isinstance(src, int):
            time.sleep(0.001)

except Exception as e:
    print(f"[ERROR] Loop: {e}", flush=True)
finally:
    try: conn.close()
    except: pass
    try: cap.release()
    except: pass
    try: srv.close()
    except: pass
    _stop_flag.set()
