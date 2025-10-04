import sys, os, socket, struct, argparse, json
import numpy as np

HOST = "127.0.0.1"
DEFAULT_PORT = 5051

# ---------------- args ----------------
def pos_int(s: str) -> int:
    try:
        v = int(s)
        if v <= 0:
            raise ValueError
        return v
    except Exception:
        raise argparse.ArgumentTypeError(f"Port must be a positive integer, got {s!r}")

# ---------------- args ----------------
ap = argparse.ArgumentParser(description="Lateral bounds streamer (Jump + Direction with separate NoJump conf)")
ap.add_argument("source", help="Video path or '0' for webcam")
ap.add_argument("port", nargs="?", type=pos_int, default=DEFAULT_PORT)
ap.add_argument("--athlete_height_cm", type=float, default=175.0, help="used for cm/px estimate")

# two thresholds
ap.add_argument("--conf", type=float, default=0.40,
                help="threshold for Jump and Direction (>conf)")
ap.add_argument("--conf_nojump", type=float, default=0.30,
                help="threshold for NoJump (>=conf_nojump)")

ap.add_argument("--reset_frames", type=int, default=3,
                help="frames below conf to re-arm (prevents double-count)")
ap.add_argument("--min_disp_cm", type=float, default=0.0,
                help="drop reps with lateral < this (0 disables)")
args, _ = ap.parse_known_args()

SRC, PORT = args.source, args.port
ATH_CM = float(args.athlete_height_cm)
CONF_T = float(args.conf)
CONF_NOJUMP = float(args.conf_nojump)   # NEW
RESET_N = max(0, int(args.reset_frames))
MIN_DISP_CM = float(args.min_disp_cm)


# ---------------- socket first ----------------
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

# ---------------- model & scaler ----------------
base_dir = os.path.dirname(os.path.abspath(__file__))
model_path = os.path.join(base_dir, "lateral_bounds_model_4class.keras")
if not os.path.exists(model_path):
    print("[ERROR] Model not found next to script", flush=True)
    try: conn.close()
    except: pass
    srv.close(); sys.exit(1)

def load_scaler():
    jb = os.path.join(base_dir, "scaler_lateral_bounds.joblib")
    m1 = os.path.join(base_dir, "scaler_mean1.npy")
    s2 = os.path.join(base_dir, "scaler_scale2.npy")
    if os.path.exists(jb): return "joblib", joblib.load(jb)
    if os.path.exists(m1) and os.path.exists(s2): return "arrays", (np.load(m1), np.load(s2))
    raise FileNotFoundError("Missing scaler_lateral_bounds.joblib OR (scaler_mean1.npy + scaler_scale2.npy)")

try:
    model = load_model(model_path)
    scaler_type, scaler_obj = load_scaler()
except Exception as e:
    print(f"[ERROR] Model/scaler load failed: {e}", flush=True)
    try: conn.close()
    except: pass
    srv.close(); sys.exit(1)

def scale_feats(x: np.ndarray) -> np.ndarray:
    if scaler_type == "joblib": return scaler_obj.transform(x)
    mean, scale = scaler_obj; return (x - mean) / scale

# ---------------- mediapipe ----------------
mp_pose = mp.solutions.pose
pose = mp_pose.Pose(static_image_mode=False, model_complexity=1, enable_segmentation=False)
draw = mp.solutions.drawing_utils
Pl = mp_pose.PoseLandmark

# ---------------- helpers ----------------
EMA_ALPHA_POS   = 0.2
EMA_ALPHA_SCALE = 0.1
BASELINE_BETA   = 0.02  # for person-height smoothing only

class Ema:
    def __init__(self, a, init=None): self.a=a; self.v=init
    def update(self, x):
        self.v = x if self.v is None else (self.a*x + (1-self.a)*self.v); return self.v

def get_xy(lmks, idx, w, h):
    lm = lmks[idx]; return float(lm.x*w), float(lm.y*h), float(lm.visibility)

def hip_mid(lmks, w, h):
    lx, ly,_ = get_xy(lmks, Pl.LEFT_HIP.value, w, h)
    rx, ry,_ = get_xy(lmks, Pl.RIGHT_HIP.value, w, h)
    return (lx+rx)*0.5, (ly+ry)*0.5

def person_px_h(lmks, h):
    top = min(lmks[Pl.NOSE.value].y, lmks[Pl.LEFT_SHOULDER.value].y, lmks[Pl.RIGHT_SHOULDER.value].y) * h
    bot = max(lmks[Pl.LEFT_HEEL.value].y, lmks[Pl.RIGHT_HEEL.value].y, lmks[Pl.LEFT_FOOT_INDEX.value].y, lmks[Pl.RIGHT_FOOT_INDEX.value].y) * h
    return max(1.0, bot - top)

def feats_132(lmks):
    return np.array([[p.x, p.y, p.z, p.visibility] for p in lmks], dtype=np.float32).flatten()

# ---------------- video ----------------
src = 0 if (isinstance(SRC, str) and SRC.isdigit() and len(SRC) < 4) else SRC
cap = cv2.VideoCapture(src)
if not cap.isOpened():
    print(f"[ERROR] Could not open video source: {SRC}", flush=True)
    try: conn.close()
    except: pass
    srv.close(); sys.exit(1)

fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
W = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH)); H = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))

# ---------------- protocol ----------------
HEADER_FMT = "!QiiII"  # [frame:uint64][left:int32][right:int32][jpg_len:uint32][json_len:uint32]

# ---------------- state ----------------
hipx_ema = Ema(EMA_ALPHA_POS); hipy_ema = Ema(EMA_ALPHA_POS)
cm_per_px_ema = Ema(EMA_ALPHA_SCALE, init=(1.0 / (ATH_CM if ATH_CM > 0 else 175.0)))
baseline_h_px = None  # for cm/px smoothing only

frame_idx = 0
left_count = 0; right_count = 0
reps = []

STATE = "IDLE"     # IDLE -> ARMED -> COOLDOWN -> IDLE
curr = None
below_conf_frames = 0
mid_no_frames = 0       # <--- NEW: counts consecutive frames with no Jump/Direction while ARMED
gct_update = None       # one-shot payload to push when previous-rep GCT becomes known

try:
    while True:
        ok, frame = cap.read()
        if not ok: break
        frame_idx += 1
        t = frame_idx / fps

        rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        res = pose.process(rgb)

        if res.pose_landmarks:
            lmks = res.pose_landmarks.landmark

            # --- predict ---
            x = feats_132(lmks).reshape(1, -1)
            x = scale_feats(x)
            probs = model.predict(x, verbose=0)[0]
            p0, p1, p2, p3 = map(float, probs)  # 0:No Jump, 1:Jump, 2:L→R, 3:R→L

            # --- cm/px (from person height) ---
            pph = person_px_h(lmks, H)
            if baseline_h_px is None: baseline_h_px = pph
            baseline_h_px = (1-BASELINE_BETA)*baseline_h_px + BASELINE_BETA*pph
            if baseline_h_px > 1: cm_per_px = cm_per_px_ema.update(ATH_CM / baseline_h_px)
            else: cm_per_px = cm_per_px_ema.v

            # --- hip pos ---
            hx, hy = hip_mid(lmks, W, H)
            hipx = hipx_ema.update(hx); hipy = hipy_ema.update(hy)

            # draw (keep pose)
            draw.draw_landmarks(frame, res.pose_landmarks, mp_pose.POSE_CONNECTIONS)

            # ------------ FSM with NoJump-ignored-in-middle ------------
            
            # ------------ FSM (pure model-driven, no COOLDOWN lock) ------------
        if STATE == "IDLE":
            # Arm only when model says Jump (> CONF_T)
            if p1 > CONF_T and hipx is not None and hipy is not None:
                STATE = "ARMED"
                curr = {
                    "takeoff_t": t, "takeoff_f": frame_idx,
                    "takeoff_x": hipx, "takeoff_y": hipy,
                    "apex_y": hipy, "gct_ms": None
                }
                below_conf_frames = 0
                mid_no_frames = 0

                # previous rep GCT becomes known at new takeoff
                if reps and reps[-1].get("gct_ms") is None and "landing_t" in reps[-1]:
                    reps[-1]["gct_ms"] = max(0.0, (t - reps[-1]["landing_t"]) * 1000.0)
                    gct_update = {
                        "landing_f": int(reps[-1]["landing_f"]),
                        "gct_ms": float(reps[-1]["gct_ms"])
                    }

        elif STATE == "ARMED":
    # Track apex (min hip y while airborne)
            if hipy is not None and curr is not None and hipy < curr["apex_y"]:
                curr["apex_y"] = hipy

            # Count purely when model direction fires after Jump arming
            fired_dir = 2 if p2 > CONF_T else (3 if p3 > CONF_T else None)
            if fired_dir is not None and curr is not None and hipx is not None:
                # Treat the direction frame as rep completion
                landing_t = t
                landing_f = frame_idx
                landing_x = hipx

                # --- compute metrics (no longer zeros) ---
                flight_ms = max(0.0, (landing_t - curr["takeoff_t"]) * 1000.0)
                dx_px = landing_x - curr["takeoff_x"]
                lateral_cm = abs(dx_px) * cm_per_px
                height_cm = max(0.0, (curr["takeoff_y"] - curr["apex_y"]) * cm_per_px)
                lat_vel = (lateral_cm / (flight_ms/1000.0)) if flight_ms > 0 else 0.0

                # direction + counts
                if lateral_cm >= MIN_DISP_CM:
                    if fired_dir == 2:
                        left_count += 1      # L→R
                        direction = "L→R"
                    else:
                        right_count += 1     # R→L
                        direction = "R→L"

                    reps.append({
                        "direction":  direction,
                        "lateral_cm": float(lateral_cm),
                        "height_cm":  float(height_cm),
                        "flight_ms":  float(flight_ms),
                        "gct_ms":     None,      # resolved at next takeoff (unchanged)
                        "takeoff_f":  int(curr["takeoff_f"]),
                        "landing_f":  int(landing_f),
                        "lat_vel":    float(lat_vel),
                        "landing_t":  float(landing_t)
                    })

                # Cooldown (prevents double-counting that same jump)
                STATE = "COOLDOWN"
                curr = None
                below_conf_frames = 0
                mid_no_frames = 0

            else:
                # No direction yet. Ignore NoJump spikes; cancel only after RESET_N frames with no Jump/Dir evidence
                no_evidence = (p1 <= CONF_T and p2 <= CONF_T and p3 <= CONF_T)
                # if you added CONF_NOJUMP, you can additionally require p0 >= CONF_NOJUMP
                if no_evidence:
                    mid_no_frames += 1
                else:
                    mid_no_frames = 0

                if mid_no_frames >= RESET_N:
                    STATE = "IDLE"
                    curr = None
                    mid_no_frames = 0
                    below_conf_frames = 0


        elif STATE == "COOLDOWN":
            # ✅ IMPORTANT: allow immediate re-arming if the model fires Jump again
            if p1 > CONF_T and hipx is not None and hipy is not None:
                STATE = "ARMED"
                curr = {
                    "takeoff_t": t, "takeoff_f": frame_idx,
                    "takeoff_x": hipx, "takeoff_y": hipy,
                    "apex_y": hipy, "gct_ms": None
                }
                below_conf_frames = 0
                mid_no_frames = 0

                # previous rep GCT becomes known at new takeoff
                if reps and reps[-1].get("gct_ms") is None and "landing_t" in reps[-1]:
                    reps[-1]["gct_ms"] = max(0.0, (t - reps[-1]["landing_t"]) * 1000.0)
                    gct_update = {
                        "landing_f": int(reps[-1]["landing_f"]),
                        "gct_ms": float(reps[-1]["gct_ms"])
                    }

            else:
                # Otherwise wait for calm before returning to IDLE
                calm_jump_dir = (p1 <= CONF_T and p2 <= CONF_T and p3 <= CONF_T)
                calm_nojump = (p0 >= CONF_NOJUMP)
                if calm_jump_dir or calm_nojump:
                    below_conf_frames += 1
                else:
                    below_conf_frames = 0

                if below_conf_frames >= RESET_N:
                    STATE = "IDLE"
                    below_conf_frames = 0


            # overlay
            pred_idx = int(np.argmax(probs))
            conf = float(probs[pred_idx])

            if pred_idx == 0:  # No Jump
                valid = conf >= CONF_NOJUMP
            else:              # Jump or Directions
                valid = conf > CONF_T

            label = {0:"No Jump",1:"Jump",2:"L→R",3:"R→L"}[pred_idx]
            color = (0,255,0) if valid else (0,0,255)

            cv2.putText(frame, f"{label} ({conf:.2f})",
                        (10,28), cv2.FONT_HERSHEY_SIMPLEX, 0.8, color, 2)

            cv2.putText(frame, f"State:{STATE}  reset:{below_conf_frames}/{RESET_N}  mid_no:{mid_no_frames}", (10,54),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0,255,255), 2)
            cv2.putText(frame, f"L→R:{left_count}  R→L:{right_count}", (10,80),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255,255,255), 2)

        # -------- averages & JSON --------
        valid = [r for r in reps if r.get("lateral_cm",0.0) >= MIN_DISP_CM]
        avg_lat = float(np.mean([r["lateral_cm"] for r in valid])) if valid else 0.0
        avg_hgt = float(np.mean([r["height_cm"]  for r in valid])) if valid else 0.0
        avg_flt = float(np.mean([r["flight_ms"]  for r in valid])) if valid else 0.0
        gcts    = [r["gct_ms"] for r in valid if r["gct_ms"] is not None]
        avg_gct = float(np.mean(gcts)) if gcts else 0.0
        last_rep = valid[-1] if valid else None

        metrics = {
            "counts": {"left": left_count, "right": right_count},
            "avg":    {"lat_cm": avg_lat, "hgt_cm": avg_hgt, "flt_ms": avg_flt, "gct_ms": avg_gct, "reps": len(valid)},
            "last":   (last_rep or {}),
            "last_id": (last_rep["landing_f"] if last_rep else None),
            "gct_update": gct_update   # one-shot
        }
        metrics_bytes = json.dumps(metrics, separators=(",", ":")).encode("utf-8")
        gct_update = None  # consume the one-shot payload

        # -------- send frame + json --------
        ok, buf = cv2.imencode(".jpg", frame, [int(cv2.IMWRITE_JPEG_QUALITY), 80])
        if not ok: break
        jpg = buf.tobytes()

        header = struct.pack(HEADER_FMT, frame_idx, left_count, right_count, len(jpg), len(metrics_bytes))
        try:
            conn.sendall(header); conn.sendall(jpg); conn.sendall(metrics_bytes)
        except (BrokenPipeError, ConnectionResetError):
            break

except Exception as e:
    print(f"[ERROR] Loop: {e}", flush=True)
finally:
    try: conn.close()
    except: pass
    cap.release()
    srv.close()