param(
    [string]$GamePath = 'D:\Program Files\Steam\steamapps\common\Subnautica',
    [string]$MonoPath = 'D:\Program Files\Unity 2019.4.36f1c1\Editor\Data\MonoBleedingEdge',
    [string]$FaceBundlePath = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$game = $GamePath
$mono = $MonoPath
$managed = Join-Path $game 'Subnautica_Data\Managed'
$output = Join-Path $root 'build\adaptive-ik\PlayerModelReplacer.dll'
New-Item -ItemType Directory -Path (Split-Path $output -Parent) -Force | Out-Null
$refs = @('Assembly-CSharp', 'Assembly-CSharp-firstpass', 'UnityEngine',
    'UnityEngine.CoreModule', 'UnityEngine.PhysicsModule', 'UnityEngine.ImageConversionModule',
    'UnityEngine.InputLegacyModule', 'UnityEngine.AnimationModule', 'UnityEngine.IMGUIModule',
    'UnityEngine.TextRenderingModule', 'UnityEngine.UI', 'UnityEngine.UIModule',
    'UnityEngine.UnityWebRequestModule', 'UnityEngine.UnityWebRequestTextureModule', 'UnityEngine.AssetBundleModule')
$arguments = @('-nologo', '-target:library', '-platform:x64', '-optimize+', '-debug-', '-codepage:65001', "-out:$output")
$arguments += "-reference:$game\BepInEx\core\BepInEx.dll"
$arguments += "-reference:$game\BepInEx\core\0Harmony.dll"
$arguments += "-reference:$managed\System.Drawing.dll"
foreach ($ref in $refs) { $arguments += "-reference:$managed\$ref.dll" }
$arguments += @(Get-ChildItem -LiteralPath (Join-Path $root 'src\PlayerModelReplacer') -Filter '*.cs' | ForEach-Object FullName)
$faceBundle = if($FaceBundlePath){$FaceBundlePath}else{Join-Path $root 'build\face-shader-project\Output\mms-face-shader'}
if (!(Test-Path -LiteralPath $faceBundle)) { throw 'Build the face shader bundle before compiling the plugin.' }
$arguments += "-resource:$faceBundle,MMS.FlatFaceBundle"
$vrmRuntime=Join-Path $root 'build\native-vrm-support\runtime'
$vrmShaders=Join-Path $root 'build\native-vrm-project\Output\mms-vrm-shaders'
if(!(Test-Path -LiteralPath $vrmShaders)){throw 'Build native VRM shaders before compiling.'}
$arguments += @(Get-ChildItem -LiteralPath $vrmRuntime -Filter '*.dll' | ForEach-Object { "-reference:$($_.FullName)" })
$facade=Join-Path $managed 'netstandard.dll'
if(Test-Path -LiteralPath $facade){$arguments += "-reference:$facade"}
$arguments += "-resource:$vrmShaders,MMS.NativeVrmShaders"
& "$mono\bin\mono.exe" "$mono\lib\mono\4.5\csc.exe" @arguments
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
Get-FileHash -LiteralPath $output -Algorithm SHA256
