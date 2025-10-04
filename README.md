
# AI-based-Analysis-of-Plyometric-Training-in-Football

## 📌 Overview
**Project_Stage** is a WPF desktop application integrated with Python (OpenCV + Mediapipe) to provide real-time exercise analysis.  
It tracks player performance (jumps, squats, lateral bounds, etc.), displays metrics (flight time, ground contact time, height, counts), and provides visual + textual feedback.  

The app is designed for **sports science, physiotherapy, and fitness coaching**.

---

## 🚀 Features
- 🎥 Real-time video processing with OpenCV + Mediapipe  
- 📊 LiveCharts integration for dynamic visual feedback  
- 👤 Player management system (details, positions, birth date, etc.)  
- 📋 Modern UI with WPF (dark theme, custom styles, dropdowns)  
- 🎯 Performance metrics:  
  - Jump height  
  - Flight time  
  - Ground contact time  
  - Lateral movement analysis  
- 🗣 Feedback system: text prompts and voice alerts  

---

## 🛠️ Tech Stack
- **Frontend/UI**: WPF (.NET 6 / .NET Framework)  
- **Backend**: C#  
- **Data Visualization**: LiveCharts  
- **AI/ML Processing**: Python + OpenCV + Mediapipe (via Anaconda)  
- **Database**: MySQL (XAMPP)  
- **Version Control**: Git  

---

## 🎥 Demo
This demo shows the **Lateral Bounds analysis page** of the application.  
It loads a video (or live webcam), runs real-time analysis using a Python model, and displays:

- **Live video feed** with pose detection  
- **Repetition counters** (left and right jumps)  
- **Charts** for lateral distance, flight time, and ground contact time  
- **Instant per-rep feedback** with color cues and speech synthesis  

![alt text](lateral_bounds.gif)

- **Detailed full session feedback** summarizing strengths, weaknesses, and improvement advice  

![alt text](FullFeedback.gif)

---

## 📂 Project Structure
```
AI-based-Analysis-of-Plyometric-Training-in-Football/
│── Code/Project_Stage/        # Main WPF solution
│   ├── Views/                 # XAML Windows & UserControls
│   ├── Models/                # Data Models (Player, Exercise, Stats)
│   ├── DataSet/               # EF Core / DB Context
│   └── Scripts/               # Python scripts (exercise analysis)
│
│── Database/                  # MySQL .sql exports
│── .gitignore                 # Ignore temp/build/.vs files
│── README.md                  # Project documentation
```

---

## ⚙️ Installation & Setup

### 1️⃣ Clone repository
```bash
git clone <repo-url>
```

### 2️⃣ Setup MySQL Database with XAMPP
1. Install XAMPP: [Download here](https://www.apachefriends.org/download.html)  
2. Start **Apache** and **MySQL** from the XAMPP control panel  
3. Open phpMyAdmin at [http://localhost/phpmyadmin](http://localhost/phpmyadmin)  
4. Create a database:  
   ```sql
   CREATE DATABASE plyometric_db;
   ```
5. Import the `.sql` file:  
   - Go to **Import** tab in phpMyAdmin  
   - Select `Database/plyometric_db.sql`  
   - Click **Go**  

---

### 3️⃣ Setup Anaconda Environment
Follow these steps to create and configure the Python environment for this project.

**Step 1: Install Anaconda**
- Download from [Anaconda official site](https://www.anaconda.com/products/distribution)  
- Install using default settings  

**Step 2: Open Anaconda Prompt**
- Windows: Search *Anaconda Prompt* in Start menu  
- Mac/Linux: Use terminal  

**Step 3: Create a New Environment**
```bash
conda create -n plyometric-env python=3.11
```

**Step 4: Activate the Environment**
```bash
conda activate plyometric-env
```

**Step 5: Install Project Dependencies**
```bash
cd AI-based-Analysis-of-Plyometric-Training-in-Football/Code
pip install -r requirements.txt
```

---

### 4️⃣ Configure Python & Script Paths in C# Files
After setting up the environment, configure your C# files to point to Python.

**Step 1: Locate Python Executable**
```bash
where python
```
Example output:  
`C:anaconda\envs\plyometric-env\python.exe`

Copy this path → this is your **pythonPath**.

**Step 2: Get Full Script Paths**
Navigate to:
```
Code/Project_Stage/Project_Stage/PythonScripts/
```
Right-click each file → **Copy full path**:
- `lateral_bounds_stream.py`
- `squat_jump_tracker.py`

**Step 3: Update `Lateral_bounds.cs`**
```csharp
string pythonPath = @"C:anaconda\envs\plyometric-env\python.exe";
string scriptPath = @"<full_path_to_lateral_bounds_stream.py>";
```

**Step 4: Update `squat_jump.cs`**
```csharp
string pythonPath = @"C:anaconda\envs\plyometric-env\python.exe";
string scriptPath = @"<full_path_to_squat_jump_tracker.py>";
```

---

### 5️⃣ Run WPF App
1. Open `Project_Stage.sln` in Visual Studio  
2. Build solution  
3. Run the app 🚀  

---