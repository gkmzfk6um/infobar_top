# Checks the infobar_top work-area reservation against the monitor the bar
# actually sits on. Read-only: it queries Windows and prints a report.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Test-WorkArea.ps1
#
# Exit code 0 = reservation matches the bar, 1 = mismatch (details printed).

$ErrorActionPreference = 'Stop'

Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

public static class InfobarCheck
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int cbSize; public int flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }

    delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);

    public static void Init() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } }

    public static string MonitorAt(int x, int y)
    {
        var mi = new MONITORINFO();
        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
        GetMonitorInfo(MonitorFromPoint(new POINT { X = x, Y = y }, 2), ref mi);
        int reserved = mi.rcWork.T - mi.rcMonitor.T;
        return string.Format("({0},{1}) {2}x{3} reservedTop={4}px",
            mi.rcMonitor.L, mi.rcMonitor.T, mi.rcMonitor.R - mi.rcMonitor.L,
            mi.rcMonitor.B - mi.rcMonitor.T, reserved);
    }

    // Every top-level window of a process (Rainmeter skins are such windows).
    public static List<string> WindowsOf(int pid)
    {
        var found = new List<string>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid)
            {
                var cls = new StringBuilder(256); GetClassName(h, cls, 256);
                var txt = new StringBuilder(256); GetWindowText(h, txt, 256);
                RECT r; GetWindowRect(h, out r);
                found.Add(string.Format("vis={0} rect={1},{2},{3},{4} class={5} title={6}",
                    IsWindowVisible(h), r.L, r.T, r.R, r.B, cls, txt));
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static int PidOf(string exe)
    {
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(exe)) return p.Id;
        return 0;
    }
}
'@

[InfobarCheck]::Init()

$argsFile = Join-Path $env:LOCALAPPDATA 'InfobarTop\appbar.args'
$expectedHeight = 46
$iniPath = Join-Path $PSScriptRoot '@Resources\Variables.inc'
if (Test-Path $iniPath) {
    $m = Select-String -Path $iniPath -Pattern '^\s*ReserveHeight\s*=\s*(\d+)'
    if ($m) { $expectedHeight = [int]$m.Matches[0].Groups[1].Value }
}

$appbarPid = [InfobarCheck]::PidOf('InfobarAppBar')
$rmPid = [InfobarCheck]::PidOf('Rainmeter')

Write-Host "== infobar_top work area check ==" -ForegroundColor Cyan
Write-Host ("expected reservation height : {0}px" -f $expectedHeight)
Write-Host ("appbar process              : {0}" -f $(if ($appbarPid) { "running (pid $appbarPid)" } else { 'NOT RUNNING' }))
Write-Host ("appbar args file            : {0}" -f $(if (Test-Path $argsFile) { (Get-Content $argsFile -Raw).Trim() } else { '(none)' }))

$monitors = @()
foreach ($pt in @(@(1280, 720), @(3100, 500), @(3100, 900), @(100, 200))) {
    $monitors += [InfobarCheck]::MonitorAt($pt[0], $pt[1])
}
$monitors = $monitors | Select-Object -Unique
Write-Host ''
Write-Host 'monitors:' -ForegroundColor Yellow
$monitors | ForEach-Object { Write-Host "  $_" }

Write-Host ''
Write-Host ("Rainmeter windows (pid {0}):" -f $rmPid) -ForegroundColor Yellow
$barRect = $null
if ($rmPid) {
    $wins = [InfobarCheck]::WindowsOf($rmPid) | Where-Object { $_ -match 'class=RainmeterMeterWindow' }
    foreach ($w in $wins) { Write-Host "  $w" }

    # Prefer the window showing this skin's ini; else the widest short top bar.
    $pick = $wins | Where-Object { $_ -match 'infobar_top\.ini' } | Select-Object -First 1
    if (-not $pick) { $pick = $wins | Where-Object { $_ -match 'rect=(-?\d+),(-?\d+),(-?\d+),(-?\d+)' } | ForEach-Object {
        if ($_ -match 'rect=(-?\d+),(-?\d+),(-?\d+),(-?\d+)') {
            $w2 = [int]$Matches[3] - [int]$Matches[1]; $h2 = [int]$Matches[4] - [int]$Matches[2]
            if ($w2 -gt 400 -and $h2 -gt 20 -and $h2 -lt 300) { $_ }
        }
    } | Select-Object -First 1 }

    if ($pick -and $pick -match 'rect=(-?\d+),(-?\d+),(-?\d+),(-?\d+)') {
        $barRect = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3], [int]$Matches[4])
    }
} else {
    Write-Host '  Rainmeter is not running'
}

Write-Host ''
if ($barRect) {
    $barHeightPhysical = $barRect[3] - $barRect[1]
    $centreX = [int](($barRect[0] + $barRect[2]) / 2)
    $centreY = [int](($barRect[1] + $barRect[3]) / 2)
    $barMon = [InfobarCheck]::MonitorAt($centreX, $centreY)
    Write-Host ("bar window                  : {0},{1}..{2},{3} ({4}px tall, physical)" -f $barRect[0], $barRect[1], $barRect[2], $barRect[3], $barHeightPhysical)
    Write-Host ("monitor under the bar       : {0}" -f $barMon) -ForegroundColor Green
    Write-Host ("expected reservation        : {0}px physical (bar height; logical setting {1}px)" -f $barHeightPhysical, $expectedHeight)

    if ($barMon -match 'reservedTop=(\d+)') {
        $actual = [int]$Matches[1]
        if ($actual -eq 0) {
            Write-Host 'RESULT: FAIL - no reservation on the monitor the bar is on' -ForegroundColor Red
            exit 1
        }
        if ($actual -lt $barHeightPhysical) {
            Write-Host ("RESULT: FAIL - reservation {0}px is smaller than the bar ({1}px): a window would overlap the bar" -f $actual, $barHeightPhysical) -ForegroundColor Red
            exit 1
        }
        if ($actual -gt $barHeightPhysical) {
            Write-Host ("RESULT: FAIL - reservation {0}px is larger than the bar ({1}px): a gap would show" -f $actual, $barHeightPhysical) -ForegroundColor Red
            exit 1
        }
        Write-Host ("RESULT: OK - reservation is {0}px, matching the bar on its monitor" -f $actual) -ForegroundColor Green
        exit 0
    }
} else {
    Write-Host 'RESULT: could not identify the bar window' -ForegroundColor Red
    exit 1
}
