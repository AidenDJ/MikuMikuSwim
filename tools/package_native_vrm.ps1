param([string]$Name='MMS-NativeVRM-preview')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$stage=Join-Path $root "build\native-vrm-support\$Name"
if(Test-Path -LiteralPath $stage){throw "Package staging directory already exists: $stage"}
Expand-Archive -LiteralPath (Join-Path $root 'dist\MMS-0.1.5.zip') -DestinationPath $stage
$plugins=@(Get-ChildItem -LiteralPath $stage -Filter PlayerModelReplacer.dll -Recurse)
if($plugins.Count -ne 1){throw 'Expected one plugin in the baseline archive'}
$target=$plugins[0].Directory.FullName
Copy-Item -LiteralPath (Join-Path $root 'build\adaptive-ik\PlayerModelReplacer.dll') -Destination $target -Force
Get-ChildItem -LiteralPath (Join-Path $root 'build\native-vrm-support\runtime') -Filter '*.dll' | Copy-Item -Destination $target -Force
$licenses=Join-Path $target 'Licenses\UniVRM'
New-Item -ItemType Directory -Path $licenses -Force | Out-Null
$assets=Join-Path $root 'build\native-vrm-project\Assets'
foreach($component in @('VRM','UniGLTF','VRMShaders')){
    Copy-Item -LiteralPath (Join-Path $assets "$component\LICENSE.md") -Destination (Join-Path $licenses "$component-LICENSE.md")
}
Copy-Item -LiteralPath (Join-Path $assets 'VRMShaders\VRM\MToon\LICENSE') -Destination (Join-Path $licenses 'MToon-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $root 'docs\native-vrm-support-20261112.md') -Destination (Join-Path $stage 'NATIVE-VRM-PREVIEW.md')
$integration=Join-Path $root 'docs\native-vrm-integration-20261113.md'
if(Test-Path -LiteralPath $integration){Copy-Item -LiteralPath $integration -Destination (Join-Path $stage 'NATIVE-VRM-INTEGRATION.md')}
$pmx=Join-Path $root 'docs\pmx-pbr-support-20261113.md'
if(Test-Path -LiteralPath $pmx){Copy-Item -LiteralPath $pmx -Destination (Join-Path $stage 'PMX-PBR-SUPPORT.md')}
$quality=Join-Path $root 'docs\vrm-quality-opacity-ik-20261113.md'
if(Test-Path -LiteralPath $quality){Copy-Item -LiteralPath $quality -Destination (Join-Path $stage 'VRM-QUALITY-OPACITY-IK.md')}
$pda=Join-Path $root 'docs\pda-preview-original4k-20261113.md'
if(Test-Path -LiteralPath $pda){Copy-Item -LiteralPath $pda -Destination (Join-Path $stage 'PDA-PREVIEW-ORIGINAL4K.md')}
$overrides=Join-Path $root 'model-overrides'
$islandContact=Join-Path $root 'docs\hair-island-contact-20261114.md'
if(Test-Path -LiteralPath $islandContact){Copy-Item -LiteralPath $islandContact -Destination (Join-Path $stage 'HAIR-ISLAND-CONTACT.md')}
$routing=Join-Path $root 'docs\hair-routing-visibility-20261114.md'
if(Test-Path -LiteralPath $routing){Copy-Item -LiteralPath $routing -Destination (Join-Path $stage 'HAIR-ROUTING-VISIBILITY.md')}
$rigidHair=Join-Path $root 'docs\pmx-rigid-hair-cinematic-20261113.md'
if(Test-Path -LiteralPath $rigidHair){Copy-Item -LiteralPath $rigidHair -Destination (Join-Path $stage 'PMX-RIGID-HAIR-CINEMATIC.md')}
$genericHair=Join-Path $root 'docs\generic-authored-hair-20261113.md'
if(Test-Path -LiteralPath $genericHair){Copy-Item -LiteralPath $genericHair -Destination (Join-Path $stage 'GENERIC-AUTHORED-HAIR.md')}
$ellipse=Join-Path $root 'docs\hair-ellipse-free-root-20261113.md'
if(Test-Path -LiteralPath $ellipse){Copy-Item -LiteralPath $ellipse -Destination (Join-Path $stage 'HAIR-ELLIPSE-FREE-ROOT.md')}
$scalp=Join-Path $root 'docs\scalp-body-cinematic-hair-20261113.md'
if(Test-Path -LiteralPath $scalp){Copy-Item -LiteralPath $scalp -Destination (Join-Path $stage 'SCALP-BODY-CINEMATIC-HAIR.md')}
$fixedContact=Join-Path $root 'docs\fixed-hair-contact-rigid-sleeve-20261113.md'
if(Test-Path -LiteralPath $fixedContact){Copy-Item -LiteralPath $fixedContact -Destination (Join-Path $stage 'FIXED-HAIR-CONTACT-RIGID-SLEEVE.md')}
$contact=Join-Path $root 'docs\sleeve-hair-contact-20261113.md'
if(Test-Path -LiteralPath $contact){Copy-Item -LiteralPath $contact -Destination (Join-Path $stage 'SLEEVE-HAIR-CONTACT.md')}
$reference=Join-Path $root 'docs\reference-hair-eye-anchor-20261113.md'
if(Test-Path -LiteralPath $reference){Copy-Item -LiteralPath $reference -Destination (Join-Path $stage 'REFERENCE-HAIR-EYE-ANCHOR.md')}
$forces=Join-Path $root 'docs\camera-hair-forces-20261113.md'
if(Test-Path -LiteralPath $forces){Copy-Item -LiteralPath $forces -Destination (Join-Path $stage 'CAMERA-HAIR-FORCES.md')}
$curly=Join-Path $root 'docs\curly-hair-seaglide-20261113.md'
if(Test-Path -LiteralPath $curly){Copy-Item -LiteralPath $curly -Destination (Join-Path $stage 'CURLY-HAIR-SEAGLIDE.md')}
$revision=Join-Path $root 'docs\preview-hair-camera-revision-20261113.md'
if(Test-Path -LiteralPath $revision){Copy-Item -LiteralPath $revision -Destination (Join-Path $stage 'PREVIEW-HAIR-CAMERA-REVISION.md')}
$soft=Join-Path $root 'docs\soft-bone-motion-20261113.md'
if(Test-Path -LiteralPath $soft){Copy-Item -LiteralPath $soft -Destination (Join-Path $stage 'SOFT-BONE-MOTION.md')}
$loading=Join-Path $root 'docs\shadow-hair-pda-loading-20261113.md'
if(Test-Path -LiteralPath $loading){Copy-Item -LiteralPath $loading -Destination (Join-Path $stage 'SHADOW-HAIR-PDA-LOADING.md')}
if(Test-Path -LiteralPath $overrides){
    $models=Join-Path $target 'Models'
    New-Item -ItemType Directory -Path $models -Force | Out-Null
    Get-ChildItem -LiteralPath $overrides -Directory | Copy-Item -Destination $models -Recurse -Force
}
$structure=Join-Path $root 'docs\pmx-structure-limits-eye-20261114.md'
if(Test-Path -LiteralPath $structure){Copy-Item -LiteralPath $structure -Destination (Join-Path $stage 'PMX-STRUCTURE-LIMITS-EYE.md')}
$springRoute=Join-Path $root 'docs\yyb-spring-rest-route-20261114.md'
if(Test-Path -LiteralPath $springRoute){Copy-Item -LiteralPath $springRoute -Destination (Join-Path $stage 'YYB-SPRING-REST-ROUTE.md')}
$eyePivot=Join-Path $root 'docs\hair-build-eye-pivot-20261114.md'
if(Test-Path -LiteralPath $eyePivot){Copy-Item -LiteralPath $eyePivot -Destination (Join-Path $stage 'HAIR-BUILD-EYE-PIVOT.md')}
$movingContact=Join-Path $root 'docs\hair-moving-contact-20261114.md'
if(Test-Path -LiteralPath $movingContact){Copy-Item -LiteralPath $movingContact -Destination (Join-Path $stage 'HAIR-MOVING-CONTACT.md')}
$gameplay=Join-Path $root 'docs\gameplay-preview-loading-20261114.md'
if(Test-Path -LiteralPath $gameplay){Copy-Item -LiteralPath $gameplay -Destination (Join-Path $stage 'GAMEPLAY-PREVIEW-LOADING.md')}
$nameRestore=Join-Path $root 'docs\name-restore-20261115.md'
if(Test-Path -LiteralPath $nameRestore){Copy-Item -LiteralPath $nameRestore -Destination (Join-Path $stage 'NAME-RESTORE.md')}
$hairV2=Join-Path $root 'docs\hair-system-v2-20261115.md'
if(Test-Path -LiteralPath $hairV2){Copy-Item -LiteralPath $hairV2 -Destination (Join-Path $stage 'HAIR-SYSTEM-V2.md')}
$rollback=Join-Path $root 'docs\hair-structure-rollback-20261115.md'
if(Test-Path -LiteralPath $rollback){Copy-Item -LiteralPath $rollback -Destination (Join-Path $stage 'HAIR-ROLLBACK-CURRENT.md')}
$catalogAsync=Join-Path $root 'docs\catalog-local-settings-emission-async-20261119.md'
if(Test-Path -LiteralPath $catalogAsync){Copy-Item -LiteralPath $catalogAsync -Destination (Join-Path $stage 'CATALOG-LOCAL-SETTINGS-EMISSION-ASYNC.md')}
$partGlow=Join-Path $root 'docs\part-glow-donation-root-contact-20261119.md'
if(Test-Path -LiteralPath $partGlow){Copy-Item -LiteralPath $partGlow -Destination (Join-Path $stage 'PART-GLOW-APPLY-ROOT-CONTACT.md')}
$rebuildMatch=Join-Path $root 'docs\preferred-hair-rebuild-visibility-emission-match-20261119.md'
if(Test-Path -LiteralPath $rebuildMatch){Copy-Item -LiteralPath $rebuildMatch -Destination (Join-Path $stage 'PREFERRED-HAIR-REBUILD-VISIBILITY-EMISSION.md')}
$pdaHairShadow=Join-Path $root 'docs\pda-hair-shadow-async-20261120.md'
if(Test-Path -LiteralPath $pdaHairShadow){Copy-Item -LiteralPath $pdaHairShadow -Destination (Join-Path $stage 'PDA-HAIR-SHADOW-ASYNC.md')}
$actualContact=Join-Path $root 'docs\actual-contact-build-area-light-20261120.md'
if(Test-Path -LiteralPath $actualContact){Copy-Item -LiteralPath $actualContact -Destination (Join-Path $stage 'ACTUAL-CONTACT-BUILD-AREA-LIGHT.md')}
$energyLab=Join-Path $root 'docs\hair-contact-energy-lab-20261120.md'
if(Test-Path -LiteralPath $energyLab){Copy-Item -LiteralPath $energyLab -Destination (Join-Path $stage 'HAIR-CONTACT-ENERGY-LAB.md')}
$zip=Join-Path $root "dist\$Name.zip"
if(Test-Path -LiteralPath $zip){throw "Package already exists: $zip"}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Get-FileHash -LiteralPath $zip -Algorithm SHA256
