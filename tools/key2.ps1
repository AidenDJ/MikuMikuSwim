param([long]$Hwnd, [int]$Vk, [int]$HoldMs = 1500)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class K2 {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
}
"@
[K2]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]$Hwnd
$scan = [int]([K2]::MapVirtualKey([uint32]$Vk, 0))
$down = [IntPtr](($scan -shl 16) -bor 0x00000001)
$up   = [IntPtr](($scan -shl 16) -bor 0xC0000001)
[K2]::PostMessage($h, 0x100, [IntPtr]$Vk, $down) | Out-Null
$n = [Math]::Max(1, [int]($HoldMs / 30))
for ($i = 0; $i -lt $n; $i++) {
  Start-Sleep -Milliseconds 30
  [K2]::PostMessage($h, 0x100, [IntPtr]$Vk, $down) | Out-Null
}
[K2]::PostMessage($h, 0x101, [IntPtr]$Vk, $up) | Out-Null
Write-Output "posted key $Vk scan $scan held ${HoldMs}ms"
