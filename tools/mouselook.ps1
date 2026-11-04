param([int]$DX, [int]$DY, [int]$Steps = 30)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class ML {
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
}
"@
# MOUSEEVENTF_MOVE = 0x0001 (relative movement)
for ($i = 0; $i -lt $Steps; $i++) {
  [ML]::mouse_event(0x0001, [int]($DX / $Steps), [int]($DY / $Steps), 0, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds 12
}
Write-Output "look dx=$DX dy=$DY"
