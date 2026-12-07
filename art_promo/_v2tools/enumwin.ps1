$ErrorActionPreference='Continue'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public class EN2 {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  public static List<string> Out = new List<string>();
  public static uint TargetPid;
  public static bool Cb(IntPtr h, IntPtr l) {
    uint pid;
    GetWindowThreadProcessId(h, out pid);
    if (pid == TargetPid && IsWindowVisible(h)) {
      StringBuilder sb = new StringBuilder(256); GetWindowTextW(h, sb, 256);
      RECT r; GetWindowRect(h, out r); RECT c; GetClientRect(h, out c);
      POINT p = new POINT(); ClientToScreen(h, ref p);
      Out.Add("HWND=" + h + " title=[" + sb.ToString() + "] win=" + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + " client=" + c.Right + "x" + c.Bottom + " corigin=" + p.X + "," + p.Y);
    }
    return true;
  }
  public static void Run(uint pid) { TargetPid = pid; EnumWindows(new EnumProc(Cb), IntPtr.Zero); }
}
'@
[void][EN2]::SetProcessDpiAwarenessContext([IntPtr](-4))
'virt=' + [EN2]::GetSystemMetrics(76) + ',' + [EN2]::GetSystemMetrics(77) + ' ' + [EN2]::GetSystemMetrics(78) + 'x' + [EN2]::GetSystemMetrics(79)
foreach ($p in (Get-Process worldbox -ErrorAction SilentlyContinue)) {
  'PID=' + $p.Id
  [EN2]::Out.Clear()
  [EN2]::Run([uint32]$p.Id)
  foreach ($o in [EN2]::Out) { '   ' + $o }
}
