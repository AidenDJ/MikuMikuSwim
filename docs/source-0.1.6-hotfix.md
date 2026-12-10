# 0.1.6-hotfix desktop source

This commit publishes the current desktop source maintained for 0.1.6-hotfix, its shader sources and build tools. The internal plugin version remains 0.1.6.

## Build

Target: Subnautica Unity 2019.4 Mono x64, BepInEx 5. Game assemblies and third-party runtime libraries are not redistributed as source dependencies. Follow tools/package_native_vrm.ps1 for UniVRM runtime/shader preparation and tools/build_plugin.ps1 for plugin compilation. The compiler embeds face, water and runoff bundles from the build directory; shader build entry points are in src/FaceShader/.

Example after dependencies and shader bundles are prepared:

```powershell
./tools/build_plugin.ps1 -GamePath 'G:/Subnautica' -FaceBundlePath 'build/native-vrm-support/baseline-face-shader.bundle'
```

## Scope and validation

Desktop compilation passed on 2026-12-10. This is a current-source checkpoint, not a claim of byte-for-byte reproduction of the December 1 release binary. Subsequent shared compatibility changes remain in the source, including Android conditional compilation and managed math helpers; desktop math helpers forward to Unity. Android launcher files, experimental Lab directories, downloaded projects, user models and local diagnostics are excluded from this commit.

See changelog-0.1.6-hotfix.md and changelog-0.1.6-hotfix-en.md for the December 1 release changes. Full in-game regression was not rerun for this source-only commit.
