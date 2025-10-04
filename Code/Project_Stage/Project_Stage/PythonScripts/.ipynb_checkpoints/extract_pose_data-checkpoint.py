# run_pose_extraction.py
import mediapipe as mp, cv2, json, os

def extract_pose(video_path, output_json):
    pose = mp.solutions.pose.Pose()
    cap = cv2.VideoCapture(video_path)
    result = []
    while cap.isOpened():
        ret, frame = cap.read()
        if not ret: break
        res = pose.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
        if res.pose_landmarks:
            result.append([[lm.x, lm.y, lm.z, lm.visibility] for lm in res.pose_landmarks.landmark])
    cap.release()
    with open(output_json, "w") as f: json.dump(result, f)

extract_pose("your_video.mp4", "video1.json")
