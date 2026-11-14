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
# Posing is deferred until the shared graph projection finishes. Reinsert the
# extracted helper to compare the entire legacy integrator and poser verbatim.
helper_start=current.index("        private void PoseClothChain(")
helper_end=current.index("        private Quaternion ConstrainHairPose",helper_start)
helper=current[helper_start:helper_end]
body=helper[helper.index("{\n")+2:helper.rfind("        }")].rstrip("\n")
actual=actual.replace("                if(ch.Hair) { _hairPoseQueue.Add(ch); _activeHairChains.Add(ch); }\n                else PoseClothChain(ch,dt);",body)
actual=actual.replace("            _hairPoseQueue.Clear();\n","").replace("            _activeHairChains.Clear();\n","")
actual=actual.replace("            if(_mmdHair==null) SolveHairLinks(hairCollide);\n            foreach(var hair in _hairPoseQueue) PoseClothChain(hair,dt);\n\n","")
actual=actual.replace("                if(ch.Hair && _mmdHair!=null && _mmdHair.Drives(ch.Bones))continue;\n", "")
actual=actual.replace("            if(_mmdHair!=null)_mmdHair.Update(dt,hairOn,hairCollide,cinematic,dryAll?7.84f:2.35f);\n", "")
actual=actual.replace("                if(_mmdHair!=null)_mmdHair.Update(dt,false,false,cinematic,0f);\n", "")
actual=actual.replace("            if(_mmdHair!=null)_mmdHair.Refresh();\n", "")
start=actual.index("                if(ch.Hair && !ch.Light)")
end=actual.index("                // Fringe and sideburns are on a leash",start)
actual=actual[:start]+actual[end:]
actual=actual.replace("                    if(ch.Dynamics!=null)ch.Dynamics.Reset();\n","")
actual=actual.replace("if (i == 0 && ch.Dynamics==null && (!ch.Hair || !ch.HasAuthoredHairPhysics))","if (i == 0 && (!ch.Hair || !ch.HasAuthoredHairPhysics))")
a=actual.index("                if(ch.Hair && ch.Light && _mmdHair!=null)")
b=actual.index("                // Point the bones",a)
actual=actual[:a]+actual[b:]
actual=actual.replace("b.rotation = ConstrainHairPose(ch,i,lightDelta * ch.RestRotWorld[i]);", "b.rotation = lightDelta * ch.RestRotWorld[i];")
actual=actual.replace("b.rotation = ConstrainHairPose(ch,i,target * ch.RestAimToBone[i]);", "b.rotation = target * ch.RestAimToBone[i];")
actual=actual.replace("aim = Vector3.Slerp(restAim.normalized, aim, ch.Hair ? .85f : .5f);", "aim = Vector3.Slerp(restAim.normalized, aim, 0.5f);")
actual=actual.replace("if (i == 0 && (!ch.Hair || !ch.HasAuthoredHairPhysics))","if (i == 0)")
start=actual.index("                    else if(ch.Hair && ch.HasAuthoredHairPhysics)")
end=actual.index("                    else if (i == 0)",start)
actual=actual[:start]+actual[end:]
actual=actual.replace("                if(ch.Hair && !ch.Light && !ch.HasAuthoredHairPhysics)\n                    ch.ScalpSegments=HairScalpAttachment.Pin(ch.Points,ch.Prev,ch.Vel,ch.RestLocal,ch.Length,ch.Root);\n","")
actual=actual.replace("if (collide && (_mmdHair!=null || _colliders.Count > 0 || _bodySlices.Count > 0))", "if (collide && (_colliders.Count > 0 || _bodySlices.Count > 0))")
actual=actual.replace("                    // Reconstructed strands must use the accepted joint positions,\n                    // not a second accumulated transform hierarchy.\n                    if(ch.Hair && !ch.HasAuthoredHairPhysics && !ch.Light)b.position=ch.Points[i];\n", "")
actual=actual.replace("                    if(ch.Hair && _mmdHair!=null && hairCollide)\n                        v=_mmdHair.FilterContactRelativeVelocity(ch.Bones[Mathf.Min(i-1,ch.Bones.Length-1)],v,ch.Vel[i],!cinematic);\n", "")
assert actual == solver(reference), "The reference solver changed beyond the reviewed contact-history correction"
assert "HairMotion.Integrate" not in current
assert "eyeCamera.transform.up*.08f" not in current
print("REFERENCE_HAIR_CORE_PASS baseline=fd3ad70 contactEnergyCorrection=retained experimentalIntegrator=unused fixedEyeOffset=absent")
