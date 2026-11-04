param([int]$X, [int]$Y, [long]$Hwnd = 0)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class W {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr h);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
}
"@
[W]::SetProcessDPIAware() | Out-Null
if ($Hwnd -ne 0) {
  $h = [IntPtr]$Hwnd
  $fg = [W]::GetForegroundWindow()
  $p1 = 0; $p2 = 0
  $t1 = [W]::GetWindowThreadProcessId($fg, [ref]$p1)
  $t2 = [W]::GetWindowThreadProcessId($h, [ref]$p2)
  [W]::AttachThreadInput($t1, $t2, $true) | Out-Null
  [W]::ShowWindow($h, 9) | Out-Null
  [W]::BringWindowToTop($h) | Out-Null
  [W]::SetForegroundWindow($h) | Out-Null
  [W]::SetFocus($h) | Out-Null
  [W]::AttachThreadInput($t1, $t2, $false) | Out-Null
  Start-Sleep -Milliseconds 500
  Write-Output ("focus: " + [W]::GetForegroundWindow())
}
[W]::SetCursorPos($X, $Y) | Out-Null
Start-Sleep -Milliseconds 150
[W]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 60
[W]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
Write-Output "clicked $X,$Y"
