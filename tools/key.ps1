param([long]$Hwnd, [int]$Vk, [int]$HoldMs = 1200)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class K {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
"@
[K]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]$Hwnd
$lp = [IntPtr]1  # repeat count 1
[K]::PostMessage($h, 0x100, [IntPtr]$Vk, $lp) | Out-Null
Start-Sleep -Milliseconds $HoldMs
[K]::PostMessage($h, 0x101, [IntPtr]$Vk, [IntPtr]0xC0000001) | Out-Null
Write-Output "key $Vk held ${HoldMs}ms"
