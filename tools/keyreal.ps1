param([int]$Vk, [int]$HoldMs = 1500)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class KR {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
}
"@
[KR]::SetProcessDPIAware() | Out-Null
[KR]::keybd_event([byte]$Vk, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds $HoldMs
[KR]::keybd_event([byte]$Vk, 0, 2, [UIntPtr]::Zero)
Write-Output "key $Vk held ${HoldMs}ms"
