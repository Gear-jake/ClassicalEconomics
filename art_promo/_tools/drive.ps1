[CmdletBinding()]
param([string]$steps='')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class Inp {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);

  public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }

  public const uint MD_LEFTDOWN = 0x0002, MD_LEFTUP = 0x0004;
  public const uint MD_RIGHTDOWN = 0x0008, MD_RIGHTUP = 0x0010;
  public const uint MD_WHEEL = 0x0800;
  public const uint MD_MOVE = 0x0001, MD_ABSOLUTE = 0x8000;
  public const uint KF_KEYUP = 0x0002, KF_UNICODE = 0x0004;

  public static int SW() { return GetSystemMetrics(0); }
  public static int SH() { return GetSystemMetrics(1); }

  public static void MouseFlags(uint flags, int dx, int dy, uint data) {
    INPUT[] a = new INPUT[1];
    a[0].type = 0; a[0].u.mi.dwFlags = flags; a[0].u.mi.dx = dx; a[0].u.mi.dy = dy; a[0].u.mi.mouseData = data;
    SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
  }

  public static void MoveTo(int x, int y) {
    SetCursorPos(x, y);
    int sw = SW(); int sh = SH();
    int ax = (int)((long)x * 65535 / (sw - 1));
    int ay = (int)((long)y * 65535 / (sh - 1));
    MouseFlags(MD_MOVE | MD_ABSOLUTE, ax, ay, 0);
    Thread.Sleep(45);
  }
  public static void MouseDown(bool right) { MouseFlags(right ? MD_RIGHTDOWN : MD_LEFTDOWN, 0, 0, 0); }
  public static void MouseUp(bool right) { MouseFlags(right ? MD_RIGHTUP : MD_LEFTUP, 0, 0, 0); }
  public static void MouseClick(bool right) { MouseDown(right); Thread.Sleep(150); MouseUp(right); Thread.Sleep(90); }
  public static void Wheel(int amount) { MouseFlags(MD_WHEEL, 0, 0, (uint)amount); Thread.Sleep(80); }
  public static void Key(ushort vk, bool up) {
    INPUT[] a = new INPUT[1];
    a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.dwFlags = up ? KF_KEYUP : 0;
    SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
  }
  public static void Char(ushort ch) {
    INPUT[] a = new INPUT[2];
    a[0].type = 1; a[0].u.ki.wScan = ch; a[0].u.ki.dwFlags = KF_UNICODE;
    a[1].type = 1; a[1].u.ki.wScan = ch; a[1].u.ki.dwFlags = KF_UNICODE | KF_KEYUP;
    SendInput(2, a, Marshal.SizeOf(typeof(INPUT)));
  }
  public static string ActiveWindowTitle() { StringBuilder sb = new StringBuilder(512); GetWindowText(GetForegroundWindow(), sb, 512); return sb.ToString(); }
  public static int[] Cursor() { POINT p; GetCursorPos(out p); return new int[] { p.X, p.Y }; }
}
'@
[void][Inp]::SetProcessDPIAware()
$p0 = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p0) { Write-Output 'NOGAME'; exit 3 }
$hw = $p0.MainWindowHandle
[void][Inp]::ShowWindow($hw, 9)
[void][Inp]::SetForegroundWindow($hw)
Start-Sleep -Milliseconds 250
$vkMap = @{ 'ESC'=27; 'ENTER'=13; 'SPACE'=32; 'TAB'=9; 'BACK'=8; 'DELETE'=46; 'F1'=112; 'F2'=113; 'F3'=114; 'F4'=115; 'F5'=116; 'F9'=120; 'F10'=121; 'HOME'=36; 'END'=35; 'UP'=38; 'DOWN'=40; 'LEFT'=37; 'RIGHT'=39; 'PGUP'=33; 'PGDN'=34 }
foreach ($raw in ($steps -split '\|')) {
  $s = $raw.Trim(); if ($s -eq '') { continue }
  $a = $s -split ' '
  $cmd = $a[0].ToLower()
  switch ($cmd) {
    'move'   { [void][Inp]::MoveTo([int]$a[1], [int]$a[2]); Write-Output ('move ' + $a[1] + ',' + $a[2]) }
    'click'  { [void][Inp]::MoveTo([int]$a[1], [int]$a[2]); Start-Sleep -Milliseconds 140; [Inp]::MouseClick($false); Write-Output ('click ' + $a[1] + ',' + $a[2]) }
    'rclick' { [void][Inp]::MoveTo([int]$a[1], [int]$a[2]); Start-Sleep -Milliseconds 140; [Inp]::MouseClick($true); Write-Output ('rclick ' + $a[1] + ',' + $a[2]) }
    'dclick' { [void][Inp]::MoveTo([int]$a[1], [int]$a[2]); Start-Sleep -Milliseconds 100; [Inp]::MouseClick($false); Start-Sleep -Milliseconds 120; [Inp]::MouseClick($false); Write-Output ('dclick ' + $a[1] + ',' + $a[2]) }
    'drag'   { [void][Inp]::MoveTo([int]$a[1], [int]$a[2]); Start-Sleep -Milliseconds 160; [Inp]::MouseDown($false); Start-Sleep -Milliseconds 160; $sx=[int]$a[1]; $sy=[int]$a[2]; $ex=[int]$a[3]; $ey=[int]$a[4]; $n=18; for ($i=1; $i -le $n; $i++) { $x=[int]($sx + ($ex-$sx)*$i/$n); $y=[int]($sy + ($ey-$sy)*$i/$n); [void][Inp]::MoveTo($x,$y); Start-Sleep -Milliseconds 35 }; Start-Sleep -Milliseconds 160; [Inp]::MouseUp($false); Write-Output ('drag ' + $sx + ',' + $sy + ' -> ' + $ex + ',' + $ey) }
    'wheel'  { [void][Inp]::MoveTo([int]$a[2], [int]$a[3]); [Inp]::Wheel([int]$a[1]); Write-Output ('wheel ' + $a[1]) }
    'key'    { $k = $a[1].ToUpper(); $vk = 0; if ($vkMap.ContainsKey($k)) { $vk = $vkMap[$k] } elseif ($k.Length -eq 1) { $vk = [int][char]$k } else { Write-Output ('unknown key ' + $k); continue }; [Inp]::Key([uint16]$vk, $false); Start-Sleep -Milliseconds 80; [Inp]::Key([uint16]$vk, $true); Start-Sleep -Milliseconds 100; Write-Output ('key ' + $k) }
    'type'   { $txt = ($a[1..($a.Length-1)] -join ' '); foreach ($ch in $txt.ToCharArray()) { [Inp]::Char([uint16][char]$ch); Start-Sleep -Milliseconds 30 }; Write-Output ('type ' + $txt) }
    'sleep'  { Start-Sleep -Milliseconds ([int]$a[1]) }
    'shot'   { $bmp = New-Object System.Drawing.Bitmap(2560,1440); $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0,0,0,0,(New-Object System.Drawing.Size(2560,1440))); $bmp.Save($a[1], [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose(); Write-Output ('shot ' + $a[1]) }
    'title'  { Write-Output ('title=' + [Inp]::ActiveWindowTitle()) }
    'cursor' { $c = [Inp]::Cursor(); Write-Output ('cursor=' + $c[0] + ',' + $c[1]) }
    default  { Write-Output ('?? ' + $s) }
  }
}
Write-Output 'DONE'
