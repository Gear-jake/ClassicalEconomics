$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading;
public class Hv {
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
 [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int s);
 [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
 [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
 [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
 [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public MOUSEINPUT mi; }
 public static int OX, OY, VX, VY, VW, VH;
 public static void Init(IntPtr h) { POINT p = new POINT(); ClientToScreen(h, ref p); OX = p.X; OY = p.Y; VX = GetSystemMetrics(76); VY = GetSystemMetrics(77); VW = GetSystemMetrics(78); VH = GetSystemMetrics(79); }
 public static void MoveAbs(int x, int y) {
   int ax = (int)(((long)(x - VX) * 65535) / (VW - 1)); int ay = (int)(((long)(y - VY) * 65535) / (VH - 1));
   if (ax < -32768) ax = -32768; if (ax > 32767) ax = 32767; if (ay < -32768) ay = -32768; if (ay > 32767) ay = 32767;
   INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].mi.dwFlags = 0x0001 | 0x8000; a[0].mi.dx = ax; a[0].mi.dy = ay;
   SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); SetCursorPos(x, y);
 }
}
'@
try { [void][Hv]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch {}
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$fg0 = [Hv]::GetForegroundWindow()
[void][Hv]::SetForegroundWindow($h); Start-Sleep -Milliseconds 400
$fg1 = [Hv]::GetForegroundWindow()
[Hv]::Init($h)
function Shot([int]$x1,[int]$y1,[int]$x2,[int]$y2) {
  $bmp = New-Object System.Drawing.Bitmap(($x2-$x1), ($y2-$y1))
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen([Hv]::OX + $x1, [Hv]::OY + $y1, 0, 0, (New-Object System.Drawing.Size(($x2-$x1),($y2-$y1))))
  $sum = 0; $n = 0
  for ($y=0; $y -lt ($y2-$y1); $y+=3) { for ($x=0; $x -lt ($x2-$x1); $x+=3) { $px=$bmp.GetPixel($x,$y); $sum += ($px.R + $px.G + $px.B); $n++ } }
  $g.Dispose(); $bmp.Dispose()
  return [math]::Round($sum / $n, 2)
}
[Hv]::MoveAbs([Hv]::OX + 60, [Hv]::OY + 60); Start-Sleep -Milliseconds 500
$a = Shot 1150 790 1400 840
[Hv]::MoveAbs([Hv]::OX + 1280, [Hv]::OY + 815); Start-Sleep -Milliseconds 700
$b = Shot 1150 790 1400 840
$cp = New-Object Hv+POINT; [void][Hv]::GetCursorPos([ref]$cp)
Write-Output ('fg0=' + $fg0 + ' fg1=' + $fg1 + ' game=' + $h + ' cursor=' + $cp.X + ',' + $cp.Y + ' clientOrigin=' + [Hv]::OX + ',' + [Hv]::OY)
Write-Output ('buttonBrightness away=' + $a + ' hover=' + $b)
