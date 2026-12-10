"""Idempotent independent fill and selected-albedo glow for bundled UniVRM shaders."""
from pathlib import Path
assets=Path(__file__).resolve().parents[1]/'build/native-vrm-project/Assets/VRMShaders'
m0=assets/'VRM/MToon/MToon/Resources/Shaders'
m1=assets/'VRM10/MToon10/Resources/VRM10'
def change(path,fn):
 old=path.read_text(encoding='utf-8-sig');new=fn(old)
 if new!=old:path.write_text(new,encoding='utf-8')
def replace(s,old,new):
 if new in s:return s
 if old not in s:raise RuntimeError('Shader anchor missing: '+old)
 return s.replace(old,new)
def props(s):
 fill='        [HideInInspector] _MMSModelFill ("Model fill", Range(0,1)) = 0'
 glow='        [HideInInspector] _MMSMaterialGlow ("Selected material glow", Float) = 0'
 if glow in s:return s
 if fill in s:return replace(s,fill,fill+'\n'+glow)
 return replace(s,'    Properties\n    {','    Properties\n    {\n'+fill+'\n'+glow)
def inputs(s):
 canonical='half _MMSModelFill,_MMSMaterialGlow;'
 if canonical in s:return s
 if 'half _MMSModelFill;' in s:return replace(s,'half _MMSModelFill;',canonical)
 return replace(s,'half4 _EmissionColor;','half4 _EmissionColor;\n'+canonical)
def core(s):
 s=inputs(s)
 canonical='half3 emission = tex2D(_EmissionMap, mainUv).rgb * _EmissionColor.rgb + tex2D(_MainTex, mainUv).rgb * _Color.rgb * (_MMSModelFill+_MMSMaterialGlow);'
 if canonical in s:return s
 old='half3 emission = tex2D(_EmissionMap, mainUv).rgb * _EmissionColor.rgb'
 for suffix in (' + tex2D(_MainTex, mainUv).rgb * _Color.rgb * _MMSModelFill;',';'):
  if old+suffix in s:return replace(s,old+suffix,canonical)
 raise RuntimeError('MToon emission anchor missing')
def lighting(s):
 if 'input.litColor * (_MMSModelFill+_MMSMaterialGlow) :' in s:return s
 if 'input.litColor * _MMSModelFill :' in s:return replace(s,'input.litColor * _MMSModelFill :','input.litColor * (_MMSModelFill+_MMSMaterialGlow) :')
 return replace(s,'const half3 baseCol = lighting + emissive + rim;','const half3 modelFill = MToon_IsForwardBasePass() ? input.litColor * (_MMSModelFill+_MMSMaterialGlow) : half3(0,0,0);\n    const half3 baseCol = lighting + emissive + rim + modelFill;')
for shader in (m0/'MToon.shader',m1/'vrmc_materials_mtoon.shader'):change(shader,props)
change(m0/'MToonCore.cginc',core)
change(m1/'vrmc_materials_mtoon_input.hlsl',inputs)
change(m1/'vrmc_materials_mtoon_lighting_mtoon.hlsl',lighting)
