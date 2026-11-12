"""Compile the official UniVRM player sources, never UnityEditor assemblies."""
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "build/native-vrm-project"
OUT = ROOT / "build/native-vrm-support/runtime"
MONO = Path(r"D:/Program Files/Unity 2019.4.36f1c1/Editor/Data/MonoBleedingEdge")
GAME = Path(r"G:/Subnautica/Subnautica_Data/Managed")

def main():
    sys.stdout.reconfigure(encoding="utf-8")
    OUT.mkdir(parents=True, exist_ok=True)
    manifest = json.loads((PROJECT / "runtime-assemblies.json").read_text(encoding="utf-8"))
    assemblies = {a["name"]: a for a in manifest["assemblies"]}
    built = {"UnityEngine.UI"}
    pending = set(assemblies) - built
    while pending:
        ready = sorted(n for n in pending if all(d in built for d in assemblies[n]["dependencies"]))
        if not ready:
            raise RuntimeError("Unresolved runtime assembly dependencies: " + str(pending))
        for name in ready:
            a = assemblies[name]
            refs = set()
            for reference in a["references"]:
                p = Path(reference)
                candidate = GAME / p.name
                use_game = p.name.startswith("UnityEngine") and candidate.exists()
                refs.add(str(candidate if use_game else p))
            for dependency in a["dependencies"]:
                refs.add(str(GAME / "UnityEngine.UI.dll" if dependency == "UnityEngine.UI" else OUT / (dependency + ".dll")))
            defines = [d for d in a["defines"] if not d.startswith("UNITY_EDITOR")]
            args = ["-nologo", "-target:library", "-langversion:7.3", "-unsafe+", "-nostdlib+", "-optimize+",
                    "-codepage:65001", "-out:" + str(OUT / (name + ".dll")), "-define:" + ";".join(defines)]
            args += ["-reference:" + r for r in sorted(refs)]
            args += [str(PROJECT / p) for p in a["sources"]]
            response = OUT / (name + ".rsp")
            response.write_text("\n".join('"' + v + '"' for v in args), encoding="utf-8")
            compiler = MONO.parent / "Tools/Roslyn/csc.exe"
            result = subprocess.run([str(compiler), "@" + str(response)], capture_output=True)
            log = result.stdout + result.stderr
            (OUT / (name + ".log")).write_bytes(log)
            if result.returncode:
                print(log.decode("utf-8", errors="replace"))
                raise RuntimeError("Runtime compilation failed: " + name)
            print("PLAYER_RUNTIME_PASS", name)
            pending.remove(name)
            built.add(name)

if __name__ == "__main__":
    main()
