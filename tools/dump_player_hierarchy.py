import UnityPy, sys, json

BUNDLE = r"D:\Program Files\Steam\steamapps\common\Subnautica\Subnautica_Data\StreamingAssets\aa\StandaloneWindows64\main.unity_014092a6d84dd5b6d09accbdc07c4c27.bundle"
env = UnityPy.load(BUNDLE)

objs = list(env.objects)
print("objects", len(objs))

# map path_id -> object
by_id = {o.path_id: o for o in objs}

GAMEOBJ = {}
TRANSFORM = {}
for o in objs:
    if o.type.name == "GameObject":
        try:
            d = o.read()
            GAMEOBJ[o.path_id] = d
        except Exception:
            pass

def go_name(go):
    try:
        return go.m_Name
    except Exception:
        return "?"

# find candidate gameobjects
cands = []
for pid, go in GAMEOBJ.items():
    n = go_name(go)
    if any(k in n.lower() for k in ["player", "male", "geo", "avatar", "skeleton"]):
        cands.append((pid, n))
print("candidates:")
for pid, n in cands[:200]:
    print(" ", pid, n)

# build transform parent/children map
transforms = {}
for o in objs:
    if o.type.name in ("Transform", "RectTransform"):
        try:
            d = o.read()
            transforms[o.path_id] = d
        except Exception:
            pass

# gameobject -> transform
go_to_tr = {}
for tid, tr in transforms.items():
    try:
        go = tr.m_GameObject
        if go and go.path_id:
            go_to_tr[go.path_id] = tid
    except Exception:
        pass

# parent map
parent_of = {}
for tid, tr in transforms.items():
    try:
        f = tr.m_Father
        if f and f.path_id:
            parent_of[tid] = f.path_id
    except Exception:
        pass

def path_of_go(go_id, limit=40):
    parts = []
    tid = go_to_tr.get(go_id)
    seen = 0
    while tid and seen < limit:
        tr = transforms.get(tid)
        if not tr:
            break
        try:
            g = tr.m_GameObject
            if g and g.path_id:
                parts.append(go_name(GAMEOBJ.get(g.path_id, g)))
        except Exception:
            pass
        tid = parent_of.get(tid)
        seen += 1
    return "/" + "/".join(reversed(parts))

# print candidate paths
for pid, n in cands[:80]:
    print("PATH", path_of_go(pid), "id", pid)

# components of candidates
def comp_names(go):
    out = []
    try:
        for c in go.m_Component:
            p = c.component if hasattr(c, "component") else c
            if not p or not p.path_id:
                continue
            co = by_id.get(p.path_id)
            if not co:
                continue
            t = co.type.name
            nm = ""
            try:
                d = co.read()
                nm = getattr(d, "m_Name", "") or ""
            except Exception:
                pass
            out.append((t, nm, p.path_id))
    except Exception as e:
        out.append(("ERR", str(e), 0))
    return out

for pid, n in cands[:30]:
    go = GAMEOBJ[pid]
    print("COMP", path_of_go(pid), comp_names(go))

# dump all skinned meshes and their root bones
print("--- skinned mesh renderers ---")
for o in objs:
    if o.type.name in ("SkinnedMeshRenderer", "MeshRenderer"):
        try:
            d = o.read()
            go = d.m_GameObject
            gid = go.path_id if go else None
            path = path_of_go(gid) if gid else "?"
            extra = ""
            if o.type.name == "SkinnedMeshRenderer":
                try:
                    bones = [b.path_id for b in d.m_Bones]
                    root = d.m_RootBone.path_id if d.m_RootBone else None
                    mesh = d.m_Mesh.read() if d.m_Mesh else None
                    mats = [m.read().m_Name for m in d.m_Materials if m]
                    extra = " bones=%d root=%s mesh=%s mats=%s" % (
                        len(bones), root, getattr(mesh, "m_Name", "?"), mats)
                except Exception as e:
                    extra = " err=" + str(e)
            print(o.type.name, path, extra)
        except Exception as e:
            pass
