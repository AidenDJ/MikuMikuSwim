param([long]$Hwnd)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class F {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool alt);
}
"@
[F]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]$Hwnd
[F]::ShowWindow($h, 9) | Out-Null
[F]::SwitchToThisWindow($h, $true)
Start-Sleep -Milliseconds 200
[F]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
[F]::SetForegroundWindow($h) | Out-Null
[F]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 400
Write-Output ("foreground=" + [F]::GetForegroundWindow() + " target=" + $h)
