param([int]$X1=600,[int]$Y1=520,[int]$X2=720,[int]$Y2=610,[int]$HX=655,[int]$HY=565)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class H2 {
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
 [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int s);
 [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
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
try { [void][H2]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch {}
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][H2]::SetForegroundWindow($h); Start-Sleep -Milliseconds 300
[H2]::Init($h)
function Mean() {
  $bmp = New-Object System.Drawing.Bitmap(($X2-$X1), ($Y2-$Y1))
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen([H2]::OX + $X1, [H2]::OY + $Y1, 0, 0, (New-Object System.Drawing.Size(($X2-$X1),($Y2-$Y1))))
  $sum = 0; $n = 0
  for ($y=0; $y -lt ($Y2-$Y1); $y+=2) { for ($x=0; $x -lt ($X2-$X1); $x+=2) { $px=$bmp.GetPixel($x,$y); $sum += ($px.R + $px.G + $px.B); $n++ } }
  $g.Dispose(); $bmp.Dispose()
  return [math]::Round($sum / $n, 2)
}
[H2]::MoveAbs([H2]::OX + 100, [H2]::OY + 1500); Start-Sleep -Milliseconds 500
$a = Mean
[H2]::MoveAbs([H2]::OX + $HX, [H2]::OY + $HY); Start-Sleep -Milliseconds 800
$b = Mean
Write-Output ('region=' + $X1 + ',' + $Y1 + '-' + $X2 + ',' + $Y2 + ' away=' + $a + ' hover=' + $b)
