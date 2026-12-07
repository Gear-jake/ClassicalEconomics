Add-Type -AssemblyName System.Drawing
param([string]$tag='w')
$f = 'C:\Users\Administrator\AppData\LocalLow\mkarpenko\WorldBox.real\Player.log'
for ($i=1; $i -le 20; $i++) {
  Start-Sleep -Seconds 3
  $p = Get-Process worldbox -ErrorAction SilentlyContinue
  $n = 0; if (Test-Path $f) { $n = (Get-Content $f | Measure-Object -Line).Lines }
  $st = 'DEAD'; if ($p) { $st = 'ALIVE ' + $p.Id }
  Write-Output ('t=' + ($i*3) + 's ' + $st + ' log=' + $n)
  if ($i -eq 4 -or $i -eq 12 -or $i -eq 20) {
    $bmp = New-Object System.Drawing.Bitmap(2560,1440)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen(0,0,0,0,(New-Object System.Drawing.Size(2560,1440)))
    $out = 'E:\code\new\工程\wb\ClassicalEconomics\art_promo\_raw\' + $tag + '-' + ($i*3) + 's.png'
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
    Write-Output ('  shot ' + $out)
  }
}
