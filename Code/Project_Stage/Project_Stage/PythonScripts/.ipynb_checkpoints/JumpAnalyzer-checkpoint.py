import json
import sys
import cv2
import mediapipe as mp
import numpy as np
import ctypes

# Screen size for display
user32 = ctypes.windll.user32
screen_width, screen_height = user32.GetSystemMetrics(0), user32.GetSystemMetrics(1)

# Mediapipe modules
mp_drawing = mp.solutions.drawing_utils
mp_pose = mp.solutions.pose

def calculate_angle(a, b, c):
    a, b, c = np.array(a), np.array(b), np.array(c)
    ba = a - b
    bc = c - b
    cosine = np.dot(ba, bc) / (np.linalg.norm(ba) * np.linalg.norm(bc))
    return np.degrees(np.arccos(np.clip(cosine, -1.0, 1.0)))

# 🔹 Get video path from WPF (via args)
if len(sys.argv) < 2:
    print(json.dumps({"error": "No video path provided."}))
    sys.exit(1)


video_path = sys.argv[1]
cap = cv2.VideoCapture(0 if video_path == "0" else video_path)

if not cap.isOpened():
    print(json.dumps({"error": "Cannot open video."}))
    sys.exit(1)

# State vars
left_up = right_up = False
left_count = right_count = 0

# 🧠 Pose estimation
with mp_pose.Pose(min_detection_confidence=0.5, min_tracking_confidence=0.5) as pose:
    while cap.isOpened():
        ret, frame = cap.read()
        if not ret:
            break

        # 🔄 Convert and process frame
        image_rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        image_rgb.flags.writeable = False
        results = pose.process(image_rgb)
        image_rgb.flags.writeable = True
        image = cv2.cvtColor(image_rgb, cv2.COLOR_RGB2BGR)

        # 🔍 Resize frame to screen
        frame_height, frame_width = image.shape[:2]
        scale = min(screen_width / frame_width, screen_height / frame_height)
        new_size = (int(frame_width * scale), int(frame_height * scale))
        image = cv2.resize(image, new_size)

        # 📍 Detect and compute jump logic
        if results.pose_landmarks:
            lm = results.pose_landmarks.landmark

            # Get keypoints
            l_hip = [lm[mp_pose.PoseLandmark.LEFT_HIP.value].x, lm[mp_pose.PoseLandmark.LEFT_HIP.value].y]
            l_knee = [lm[mp_pose.PoseLandmark.LEFT_KNEE.value].x, lm[mp_pose.PoseLandmark.LEFT_KNEE.value].y]
            l_ankle = [lm[mp_pose.PoseLandmark.LEFT_ANKLE.value].x, lm[mp_pose.PoseLandmark.LEFT_ANKLE.value].y]

            r_hip = [lm[mp_pose.PoseLandmark.RIGHT_HIP.value].x, lm[mp_pose.PoseLandmark.RIGHT_HIP.value].y]
            r_knee = [lm[mp_pose.PoseLandmark.RIGHT_KNEE.value].x, lm[mp_pose.PoseLandmark.RIGHT_KNEE.value].y]
            r_ankle = [lm[mp_pose.PoseLandmark.RIGHT_ANKLE.value].x, lm[mp_pose.PoseLandmark.RIGHT_ANKLE.value].y]

            # Angles
            l_angle = calculate_angle(l_hip, l_knee, l_ankle)
            r_angle = calculate_angle(r_hip, r_knee, r_ankle)

            # Left jump detection
            if l_angle < 100 and not left_up:
                left_up = True
                left_count += 1
            elif l_angle >= 100 and left_up:
                left_up = False

            # Right jump detection
            if r_angle < 100 and not right_up:
                right_up = True
                right_count += 1
                
            elif r_angle >= 100 and right_up:
                right_up = False

            # Display angles
            status = f"L: {int(l_angle)}° | R: {int(r_angle)}°"
            cv2.putText(image, status, (10, 100),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)

        # 📈 Update JSON data for WPF
        sys.stdout.write(json.dumps({"left_jumps": left_count, "right_jumps": right_count}) + "\n")
        sys.stdout.flush()

        # 🧍‍♂️ Draw UI
        mp_drawing.draw_landmarks(image, results.pose_landmarks, mp_pose.POSE_CONNECTIONS)
        cv2.rectangle(image, (0, 0), (350, 60), (0, 0, 0), -1)
        cv2.putText(image, f"Left: {left_count}", (10, 25),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 0), 2)
        cv2.putText(image, f"Right: {right_count}", (10, 50),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 0), 2)

        # 🖥️ Show live
        cv2.imshow("Warm-up – High Knees", image)

        # ❌ Quit with Q
        if cv2.waitKey(33) & 0xFF == ord('q'):
            break

cap.release()
cv2.destroyAllWindows()
