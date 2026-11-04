param([int]$Vk, [int]$HoldMs = 1500, [int]$Repeats = 6)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class KR2 {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
}
"@
[KR2]::SetProcessDPIAware() | Out-Null
$scan = [byte]([KR2]::MapVirtualKey([uint32]$Vk, 0))
[KR2]::keybd_event([byte]$Vk, $scan, 0, [UIntPtr]::Zero)
$step = [Math]::Max(20, [int]($HoldMs / $Repeats))
for ($i = 0; $i -lt $Repeats; $i++) {
  Start-Sleep -Milliseconds $step
}
[KR2]::keybd_event([byte]$Vk, $scan, 2, [UIntPtr]::Zero)
Write-Output "key $Vk scan $scan held ${HoldMs}ms"
