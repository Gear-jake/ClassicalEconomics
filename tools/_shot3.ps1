Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$v = [System.Windows.Forms.SystemInformation]::VirtualScreen
Write-Output ("VIRTUAL " + $v.X + "," + $v.Y + " " + $v.Width + "x" + $v.Height)
foreach ($s in [System.Windows.Forms.Screen]::AllScreens) { Write-Output ("SCREEN " + $s.DeviceName + " " + $s.Bounds.X + "," + $s.Bounds.Y + " " + $s.Bounds.Width + "x" + $s.Bounds.Height + " primary=" + $s.Primary) }
$bmp = New-Object System.Drawing.Bitmap $v.Width, $v.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($v.Location, [System.Drawing.Point]::Empty, $v.Size)
$out = Join-Path $env:TEMP "wbvirt.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
Write-Output ("SAVED " + $out)