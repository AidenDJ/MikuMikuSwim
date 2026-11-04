Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class E {
    public delegate bool Proc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(Proc p, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int procId);
    public struct RECT { public int L,T,R,B; }
}
"@
$script:out = New-Object System.Collections.ArrayList
$cb = [E+Proc]{
    param($h, $l)
    if ([E]::IsWindowVisible($h)) {
        $sb = New-Object System.Text.StringBuilder 256
        [E]::GetWindowText($h, $sb, 256) | Out-Null
        $cn = New-Object System.Text.StringBuilder 256
        [E]::GetClassName($h, $cn, 256) | Out-Null
        $r = New-Object E+RECT
        [E]::GetWindowRect($h, [ref]$r) | Out-Null
        $procId = 0
        [E]::GetWindowThreadProcessId($h, [ref]$procId) | Out-Null
        if ($r.R -gt $r.L) {
            [void]$script:out.Add(("{0} pid={1} rect={2},{3},{4},{5} class={6} title={7}" -f $h, $procId, $r.L, $r.T, $r.R, $r.B, $cn, $sb))
        }
    }
    return $true
}
[E]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
$script:out | ForEach-Object { Write-Output $_ }
