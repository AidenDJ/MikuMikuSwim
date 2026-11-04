param([int]$Times = 1)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class AT {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
}
"@
[AT]::SetProcessDPIAware() | Out-Null
for ($i = 0; $i -lt $Times; $i++) {
  [AT]::keybd_event(0x12,0,0,[UIntPtr]::Zero)
  [AT]::keybd_event(0x09,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 120
  [AT]::keybd_event(0x09,0,2,[UIntPtr]::Zero)
  [AT]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 900
}
Write-Output "alttab x$Times"
