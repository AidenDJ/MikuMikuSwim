param([long]$Hwnd)
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class R {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  public struct RECT { public int L,T,R,B; }
}
"@
[R]::SetProcessDPIAware() | Out-Null
$r = New-Object R+RECT
[R]::GetWindowRect([IntPtr]$Hwnd, [ref]$r) | Out-Null
Write-Output ("rect={0},{1},{2},{3} iconic={4} visible={5}" -f $r.L,$r.T,$r.R,$r.B,[R]::IsIconic([IntPtr]$Hwnd),[R]::IsWindowVisible([IntPtr]$Hwnd))
