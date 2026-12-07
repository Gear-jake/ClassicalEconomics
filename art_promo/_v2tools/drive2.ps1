[CmdletBinding()]
param([string]$steps='')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class Inp3 {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

  public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }

  public static IntPtr H;
  public static int OX, OY, VX, VY, VW, VH;

  public static void Init(IntPtr h) {
    H = h;
    POINT p = new POINT();
    ClientToScreen(h, ref p);
    OX = p.X; OY = p.Y;
    VX = GetSystemMetrics(76); VY = GetSystemMetrics(77);
    VW = GetSystemMetrics(78); VH = GetSystemMetrics(79);
  }

  public static void MouseFlags(uint flags, int dx, int dy, uint data) {
    INPUT[] a = new INPUT[1];
    a[0].type = 0; a[0].u.mi.dwFlags = flags; a[0].u.mi.dx = dx; a[0].u.mi.dy = dy; a[0].u.mi.mouseData = data;
    SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
  }

  public static void MoveTo(int x, int y) {
    int ax = (int)(((long)(x - VX) * 65535) / (VW - 1));
    int ay = (int)(((long)(y - VY) * 65535) / (VH - 1));
    if (ax < -32768) ax = -32768; if (ax > 32767) ax = 32767;
    if (ay < -32768) ay = -32768; if (ay > 32767) ay = 32767;
    MouseFlags(0x0001 | 0x8000, ax, ay, 0);
    SetCursorPos(x, y);
    Thread.Sleep(40);
  }

  public static void ClickAt(int cx, int cy) {
    MoveTo(OX + cx, OY + cy);
    Thread.Sleep(120);
    MouseFlags(0x0002, 0, 0, 0);
    Thread.Sleep(110);
    MouseFlags(0x0004, 0, 0, 0);
    Thread.Sleep(110);
  }

  public static void DClickAt(int cx, int cy) {
    MoveTo(OX + cx, OY + cy);
    Thread.Sleep(90);
    MouseFlags(0x0002, 0, 0, 0); Thread.Sleep(70); MouseFlags(0x0004, 0, 0, 0);
    Thread.Sleep(90);
    MouseFlags(0x0002, 0, 0, 0); Thread.Sleep(70); MouseFlags(0x0004, 0, 0, 0);
    Thread.Sleep(140);
  }

  public static void RClickAt(int cx, int cy) {
    MoveTo(OX + cx, OY + cy);
    Thread.Sleep(120);
    MouseFlags(0x0008, 0, 0, 0); Thread.Sleep(110); MouseFlags(0x0010, 0, 0, 0);
    Thread.Sleep(110);
  }

  public static void DragAt(int x1, int y1, int x2, int y2, int ms) {
    MoveTo(OX + x1, OY + y1);
    Thread.Sleep(160);
    MouseFlags(0x0002, 0, 0, 0);
    Thread.Sleep(150);
    int n = 24;
    for (int i = 1; i <= n; i++) {
      int x = x1 + (x2 - x1) * i / n;
      int y = y1 + (y2 - y1) * i / n;
      MoveTo(OX + x, OY + y);
      Thread.Sleep(Math.Max(8, ms / n));
    }
    Thread.Sleep(180);
    MouseFlags(0x0004, 0, 0, 0);
    Thread.Sleep(160);
  }

  public static void WheelAt(int cx, int cy, int amount) {
    MoveTo(OX + cx, OY + cy);
    Thread.Sleep(80);
    MouseFlags(0x0800, 0, 0, unchecked((uint)amount));
    Thread.Sleep(90);
  }

  public static void KeyVk(ushort vk, bool up) {
    INPUT[] a = new INPUT[1];
    a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.dwFlags = up ? (uint)2 : 0u;
    SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
  }
  public static void Char(ushort ch) {
    INPUT[] a = new INPUT[2];
    a[0].type = 1; a[0].u.ki.wScan = ch; a[0].u.ki.dwFlags = 4;
    a[1].type = 1; a[1].u.ki.wScan = ch; a[1].u.ki.dwFlags = 4 | 2;
    SendInput(2, a, Marshal.SizeOf(typeof(INPUT)));
  }
}
'@
try { [void][Inp3]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch { [void][Inp3]::SetProcessDPIAware() }
$p0 = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p0) { Write-Output 'NOGAME'; exit 3 }
$hw = $p0.MainWindowHandle
[void][Inp3]::SetForegroundWindow($hw)
Start-Sleep -Milliseconds 400
[Inp3]::Init($hw)
$cr = New-Object Inp3+RECT; [void][Inp3]::GetClientRect($hw, [ref]$cr)
Write-Output ('clientorigin=' + [Inp3]::OX + ',' + [Inp3]::OY + ' client=' + $cr.Right + 'x' + $cr.Bottom + ' virt=' + [Inp3]::VX + ',' + [Inp3]::VY + ' ' + [Inp3]::VW + 'x' + [Inp3]::VH)
$vkMap = @{ 'ESC'=27; 'ENTER'=13; 'SPACE'=32; 'TAB'=9; 'BACK'=8; 'DELETE'=46; 'F1'=112; 'F2'=113; 'F3'=114; 'F4'=115; 'F5'=116; 'F9'=120; 'F10'=121; 'HOME'=36; 'END'=35; 'UP'=38; 'DOWN'=40; 'LEFT'=37; 'RIGHT'=39; 'PGUP'=33; 'PGDN'=34 }
foreach ($raw in ($steps -split '\|')) {
  $s = $raw.Trim(); if ($s -eq '') { continue }
  $a = $s -split ' '
  $cmd = $a[0].ToLower()
  switch ($cmd) {
    'move'   { [Inp3]::MoveTo([Inp3]::OX + [int]$a[1], [Inp3]::OY + [int]$a[2]); Write-Output ('move ' + $a[1] + ',' + $a[2]) }
    'click'  { [Inp3]::ClickAt([int]$a[1], [int]$a[2]); Write-Output ('click ' + $a[1] + ',' + $a[2]) }
    'rclick' { [Inp3]::RClickAt([int]$a[1], [int]$a[2]); Write-Output ('rclick ' + $a[1] + ',' + $a[2]) }
    'dclick' { [Inp3]::DClickAt([int]$a[1], [int]$a[2]); Write-Output ('dclick ' + $a[1] + ',' + $a[2]) }
    'drag'   { [Inp3]::DragAt([int]$a[1], [int]$a[2], [int]$a[3], [int]$a[4], $(if ($a.Length -gt 5) { [int]$a[5] } else { 700 })); Write-Output ('drag ' + $a[1] + ',' + $a[2] + '->' + $a[3] + ',' + $a[4]) }
    'wheel'  { [Inp3]::WheelAt([int]$a[2], [int]$a[3], [int]$a[1]); Write-Output ('wheel ' + $a[1]) }
    'key'    { $k = $a[1].ToUpper(); $vk = 0; if ($vkMap.ContainsKey($k)) { $vk = $vkMap[$k] } elseif ($k.Length -eq 1) { $vk = [int][char]$k } else { Write-Output ('unknown key ' + $k); continue }; [Inp3]::KeyVk([uint16]$vk, $false); Start-Sleep -Milliseconds 70; [Inp3]::KeyVk([uint16]$vk, $true); Start-Sleep -Milliseconds 110; Write-Output ('key ' + $k) }
    'type'   { $txt = ($a[1..($a.Length-1)] -join ' '); foreach ($ch in $txt.ToCharArray()) { [Inp3]::Char([uint16][char]$ch); Start-Sleep -Milliseconds 30 }; Write-Output ('type ' + $txt) }
    'sleep'  { Start-Sleep -Milliseconds ([int]$a[1]) }
    default  { Write-Output ('?? ' + $s) }
  }
}
Start-Sleep -Milliseconds 200
Write-Output 'DONE'