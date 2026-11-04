import sys
import UnityPy

GAME = r"D:\Program Files\Steam\steamapps\common\Subnautica\Subnautica_Data"
path = sys.argv[1] if len(sys.argv) > 1 else GAME + r"\globalgamemanagers"

env = UnityPy.load(path)
print("Unity version:", env.files[list(env.files)[0]].unity_version if env.files else "?")

counts = {}
names = []
for obj in env.objects:
    counts[obj.type.name] = counts.get(obj.type.name, 0) + 1
    if obj.type.name in ("GameObject", "Mesh", "Material", "Texture2D", "Animator", "AnimationClip", "SkinnedMeshRenderer", "Avatar"):
        try:
            data = obj.read()
            name = getattr(data, "m_Name", "")
            if name:
                names.append((obj.type.name, name))
        except Exception:
            pass

print("Object counts:")
for k, v in sorted(counts.items(), key=lambda x: -x[1]):
    print(f"  {k}: {v}")

print("\n--- names containing 'player' ---")
for t, n in names:
    if "player" in n.lower():
        print(f"  {t}: {n}")

print("\n--- all Mesh names (first 100) ---")
meshes = [n for t, n in names if t == "Mesh"]
for n in meshes[:100]:
    print("  ", n)
