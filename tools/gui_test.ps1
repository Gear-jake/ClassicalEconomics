
param([string]$Action = "shot", [string]$Out = "shot.png", [int]$X = 0, [int]$Y = 0, [string]$Text = "", [int]$Wait = 0)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Gui {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, int e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, int e);
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public const uint LD=0x02, LU=0x04;
  public static void Click(int x,int y){ SetCursorPos(x,y); System.Threading.Thread.Sleep(120); mouse_event(LD,0,0,0,0); System.Threading.Thread.Sleep(60); mouse_event(LU,0,0,0,0); }
  public static void Key(byte vk){ keybd_event(vk,0,0,0); System.Threading.Thread.Sleep(60); keybd_event(vk,0,2,0); }
  public static void Focus(){ var h=FindWindow(null,"WorldBox"); if(h!=IntPtr.Zero) SetForegroundWindow(h); }
}
"@
switch ($Action) {
  "shot" {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.X, $b.Y, 0, 0, $bmp.Size)
    $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Output ("SHOT " + $Out + " " + $b.Width + "x" + $b.Height)
  }
  "click" { [Gui]::Focus(); [Gui]::Click($X,$Y); Write-Output ("CLICK $X,$Y") }
  "dclick" { [Gui]::Focus(); [Gui]::Click($X,$Y); Start-Sleep -Milliseconds 90; [Gui]::Click($X,$Y); Write-Output ("DCLICK $X,$Y") }
  "key" { [Gui]::Focus(); [Gui]::Key([byte][int][char]$Text[0]); Write-Output ("KEY $Text") }
  "wait" { Start-Sleep -Seconds $Wait; Write-Output "WAITED $Wait" }
}
