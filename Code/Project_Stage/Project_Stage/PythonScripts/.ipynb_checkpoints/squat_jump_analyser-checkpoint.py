{
 "cells": [
  {
   "cell_type": "code",
   "execution_count": 7,
   "id": "6cf93aa8-8be6-41e0-a576-d839debeddda",
   "metadata": {},
   "outputs": [
    {
     "name": "stdout",
     "output_type": "stream",
     "text": [
      "✅ Finished analysis.\n"
     ]
    }
   ],
   "source": [
    "import sys\n",
    "import cv2\n",
    "import json\n",
    "import time\n",
    "import mediapipe as mp\n",
    "from tensorflow.keras.models import load_model\n",
    "import numpy as np\n",
    "\n",
    "# Load model and scaler parameters\n",
    "model = load_model(\"squat_jump_model.keras\")\n",
    "scaler_mean = np.load(\"scaler_mean.npy\")\n",
    "scaler_scale = np.load(\"scaler_scale.npy\")\n",
    "\n",
    "# Mediapipe Pose\n",
    "mp_pose = mp.solutions.pose\n",
    "pose = mp_pose.Pose()\n",
    "\n",
    "# Class counters\n",
    "squat_count = 0\n",
    "jump_count = 0\n",
    "last_label = 0  # 0 = No Action\n",
    "\n",
    "def extract_features(landmarks):\n",
    "    return np.array([[lm.x, lm.y, lm.z, lm.visibility] for lm in landmarks.landmark]).flatten()\n",
    "\n",
    "# Video path from arguments\n",
    "video_path = sys.argv[1]\n",
    "cap = cv2.VideoCapture(video_path)\n",
    "\n",
    "while cap.isOpened():\n",
    "    ret, frame = cap.read()\n",
    "    if not ret:\n",
    "        break\n",
    "\n",
    "    rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)\n",
    "    result = pose.process(rgb)\n",
    "\n",
    "    if result.pose_landmarks:\n",
    "        # Extract and normalize features\n",
    "        features = extract_features(result.pose_landmarks)\n",
    "        normalized = (features - scaler_mean) / scaler_scale\n",
    "        input_data = np.expand_dims(normalized, axis=0)\n",
    "\n",
    "        # Predict\n",
    "        prediction = model.predict(input_data, verbose=0)\n",
    "        label = np.argmax(prediction)\n",
    "\n",
    "        # Count logic\n",
    "        if label == 1 and last_label != 1:  # Squat\n",
    "            squat_count += 1\n",
    "        elif label == 2 and last_label != 2:  # Jump\n",
    "            jump_count += 1\n",
    "        last_label = label\n",
    "\n",
    "    # Save current frame for WPF\n",
    "    cv2.imwrite(\"current_frame.jpg\", frame)\n",
    "\n",
    "    # Save updated counts\n",
    "    with open(\"current_counts.json\", \"w\") as f:\n",
    "        json.dump({\"squats\": squat_count, \"jumps\": jump_count}, f)\n",
    "\n",
    "    time.sleep(0.03)  # ~30 FPS\n",
    "\n",
    "cap.release()\n",
    "print(\"✅ Finished analysis.\")\n"
   ]
  },
  {
   "cell_type": "code",
   "execution_count": null,
   "id": "bb5410a7-ef17-4472-93b7-7ff927169c20",
   "metadata": {},
   "outputs": [],
   "source": []
  }
 ],
 "metadata": {
  "kernelspec": {
   "display_name": "Python 3 (ipykernel)",
   "language": "python",
   "name": "python3"
  },
  "language_info": {
   "codemirror_mode": {
    "name": "ipython",
    "version": 3
   },
   "file_extension": ".py",
   "mimetype": "text/x-python",
   "name": "python",
   "nbconvert_exporter": "python",
   "pygments_lexer": "ipython3",
   "version": "3.10.18"
  }
 },
 "nbformat": 4,
 "nbformat_minor": 5
}
