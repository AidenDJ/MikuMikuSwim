param([int]$X, [int]$Y, [int]$DX, [int]$DY)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class P {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
}
"@
[P]::SetProcessDPIAware() | Out-Null
[P]::SetCursorPos($X, $Y) | Out-Null
Start-Sleep -Milliseconds 150
for ($i = 1; $i -le 20; $i++) {
  [P]::SetCursorPos($X + [int]($DX * $i / 20), $Y + [int]($DY * $i / 20)) | Out-Null
  Start-Sleep -Milliseconds 15
}
Write-Output "moved to $($X+$DX),$($Y+$DY)"
