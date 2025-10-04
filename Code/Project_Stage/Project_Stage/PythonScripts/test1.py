import io

path = r"C:\Users\hp\Desktop\Projet Stage UXVCenter\AI-based-Analysis-of-Plyometric-Training-in-Football\Code\Project_Stage\Project_Stage\PythonScripts\lateral_bounds_stream.py"

with io.open(path, "r", encoding="utf-8-sig") as f:
    content = f.read()

with io.open(path, "w", encoding="utf-8") as f:
    f.write(content)

print("BOM removed ✅")
