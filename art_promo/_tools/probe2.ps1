$ErrorActionPreference = 'Continue'
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class WB {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string title);
  [DllImport("user32.dll")] public static extern int GetDpiForWindow(IntPtr h);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
public class DM {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Ansi)] public struct DEVMODE {
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmDeviceName;
    public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
    public int dmFields; public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
    public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmFormName;
    public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
  }
  [DllImport("user32.dll", CharSet=CharSet.Ansi)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
}
'@
[void][WB]::SetProcessDPIAware()
Write-Output ('SM_CXSCREEN=' + [WB]::GetSystemMetrics(0) + ' SM_CYSCREEN=' + [WB]::GetSystemMetrics(1))
Write-Output '=== Display modes (primary \\.\DISPLAY2) ==='
$dm = New-Object DM+DEVMODE
$dm.dmSize = [System.Runtime.InteropServices.Marshal]::SizeOf($dm)
$modes = @()
$i = 0
while ([DM]::EnumDisplaySettings('\\.\DISPLAY2', $i, [ref]$dm)) { $modes += ('' + $dm.dmPelsWidth + 'x' + $dm.dmPelsHeight + '@' + $dm.dmDisplayFrequency); $i++ }
$modes | Sort-Object -Unique | Select-Object -Last 40
Write-Output '=== current mode ==='
$dm2 = New-Object DM+DEVMODE; $dm2.dmSize = [System.Runtime.InteropServices.Marshal]::SizeOf($dm2)
[void][DM]::EnumDisplaySettings('\\.\DISPLAY2', -1, [ref]$dm2)
Write-Output ('' + $dm2.dmPelsWidth + 'x' + $dm2.dmPelsHeight + '@' + $dm2.dmDisplayFrequency)
