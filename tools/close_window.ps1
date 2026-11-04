param([long]$Hwnd)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class CW {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool alt);
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
}
"@
[CW]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]$Hwnd
[CW]::ShowWindow($h, 9) | Out-Null
[CW]::SwitchToThisWindow($h, $true)
Start-Sleep -Milliseconds 600
[CW]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 300
$altScan = [byte]([CW]::MapVirtualKey(0x12, 0))
$f4Scan  = [byte]([CW]::MapVirtualKey(0x73, 0))
[CW]::keybd_event(0x12, $altScan, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 120
[CW]::keybd_event(0x73, $f4Scan, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 120
[CW]::keybd_event(0x73, $f4Scan, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 120
[CW]::keybd_event(0x12, $altScan, 2, [UIntPtr]::Zero)
Write-Output "sent Alt+F4 to $Hwnd"
