import mediapipe as mp
import cv2
import json
import os

def extract_pose(video_path, output_json):
    mp_pose = mp.solutions.pose
    pose = mp_pose.Pose()
    cap = cv2.VideoCapture(video_path)
    results = []
    frame_id = 0

    while cap.isOpened():
        ret, frame = cap.read()
        if not ret:
            break
        rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
        res = pose.process(rgb)
        if res.pose_landmarks:
            frame_data = [[lm.x, lm.y, lm.z, lm.visibility] for lm in res.pose_landmarks.landmark]
            results.append({"frame": frame_id, "landmarks": frame_data})
        frame_id += 1

    cap.release()
    pose.close()

    with open(output_json, "w") as f:
        json.dump(results, f)
    print(f"✅ Extracted {len(results)} frames → {output_json}")
