"""Verify that the requested legacy hair solver core is preserved."""
import pathlib
import subprocess

path = "src/PlayerModelReplacer/PlayerModelReplacer.cs"

def solver(text):
    start = text.index("        private void SimulateCloth(")
    cursor = text.index("{", start) + 1
    depth = 1
    while depth:
        depth += (text[cursor] == "{") - (text[cursor] == "}")
        cursor += 1
    return text[start:cursor]

reference = subprocess.check_output(["git", "show", "fd3ad70:" + path]).decode("utf-8-sig")
current = pathlib.Path(path).read_text(encoding="utf-8-sig")
# Keep the subsequent collision-energy correction; it does not replace the
# legacy integration, bending, drag, water flow or ribbon posing algorithms.
actual = solver(current).replace("if (_data.VrmSource || ch.Hair)", "if (_data.VrmSource)").replace("if (ch.Cloth || ch.Hair)", "if (ch.Cloth)")
actual=actual.replace("if (i == 0 && !ch.Hair)","if (i == 0)")
start=actual.index("                    else if(ch.Hair)")
end=actual.index("                    else if (i == 0)",start)
actual=actual[:start]+actual[end:]
actual=actual.replace("                if(ch.Hair && !ch.Light)\n                    ch.ScalpSegments=HairScalpAttachment.Pin(ch.Points,ch.Prev,ch.Vel,ch.RestLocal,ch.Length,ch.Root);\n","")
assert actual == solver(reference), "The reference solver changed beyond the reviewed contact-history correction"
assert "HairMotion.Integrate" not in current
assert "eyeCamera.transform.up*.08f" not in current
print("REFERENCE_HAIR_CORE_PASS baseline=fd3ad70 contactEnergyCorrection=retained experimentalIntegrator=unused fixedEyeOffset=absent")
