param([long]$Hwnd, [int]$X, [int]$Y)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class M {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
"@
[M]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]$Hwnd
$lp = [IntPtr](($Y -shl 16) -bor ($X -band 0xFFFF))
[M]::PostMessage($h, 0x200, [IntPtr]::Zero, $lp) | Out-Null
Start-Sleep -Milliseconds 80
[M]::PostMessage($h, 0x201, [IntPtr]1, $lp) | Out-Null
Start-Sleep -Milliseconds 80
[M]::PostMessage($h, 0x202, [IntPtr]::Zero, $lp) | Out-Null
Write-Output "posted click client=$X,$Y"
