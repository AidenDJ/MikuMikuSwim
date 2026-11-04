param(
    [Parameter(Mandatory=$true)][string]$ModelPath,
    [string]$GamePath = 'D:\Program Files\Steam\steamapps\common\Subnautica',
    [string]$MonoPath = 'D:\Program Files\Unity 2019.4.36f1c1\Editor\Data\MonoBleedingEdge',
    [switch]$PhysicsOnly,
    [switch]$Bones
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$managed = Join-Path $GamePath 'Subnautica_Data\Managed'
$outputDir = Join-Path $root 'build\physics-probe'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$output = Join-Path $outputDir 'PhysicsProbe.exe'
$arguments = @('-nologo', '-codepage:65001', "-out:$output",
    "-reference:$managed\UnityEngine.dll", "-reference:$managed\UnityEngine.CoreModule.dll",
    (Join-Path $root 'src\PlayerModelReplacer\PmxModel.cs'),
    (Join-Path $root 'src\PlayerModelReplacer\LongHairGeometry.cs'),
    (Join-Path $PSScriptRoot 'PhysicsProbe.cs'))
& "$MonoPath\bin\mono.exe" "$MonoPath\lib\mono\4.5\csc.exe" @arguments
if ($LASTEXITCODE -ne 0) { throw 'Physics probe compilation failed' }
# Mozilla Mono cannot load an EXE whose own path contains CJK characters, so the
# probe runs from an ASCII temporary folder and reads the model path from a file.
$probeDir = Join-Path $env:TEMP ('mms-phys-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $probeDir | Out-Null
try {
    Copy-Item -LiteralPath $output -Destination $probeDir
    foreach ($assembly in @('UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.SharedInternalsModule.dll')) {
        Copy-Item -LiteralPath (Join-Path $managed $assembly) -Destination $probeDir
    }
    $manifest = Join-Path $probeDir 'model-path.txt'
    [IO.File]::WriteAllText($manifest, (Resolve-Path -LiteralPath $ModelPath).Path,
        (New-Object Text.UTF8Encoding($false)))
    $probe = @('@' + $manifest)
    if ($PhysicsOnly) { $probe += '--physics' }
    if ($Bones) { $probe += '--bones' }
    & "$MonoPath\bin\mono.exe" (Join-Path $probeDir 'PhysicsProbe.exe') @probe
    if ($LASTEXITCODE -ne 0) { throw 'Physics probe failed' }
} finally {
    $resolvedProbe = [IO.Path]::GetFullPath($probeDir)
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
    if (!$resolvedProbe.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        !([IO.Path]::GetFileName($resolvedProbe).StartsWith('mms-phys-'))) {
        throw 'Unexpected temporary directory; cleanup withheld'
    }
    Remove-Item -LiteralPath $resolvedProbe -Recurse -Force
}
