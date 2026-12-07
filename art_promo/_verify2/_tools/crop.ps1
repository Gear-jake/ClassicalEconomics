param([string]$Img,[string]$Out,[int]$X=0,[int]$Y=0,[int]$W=400,[int]$H=200,[int]$Scale=3)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Bitmap]::FromFile($Img)
$dst = New-Object System.Drawing.Bitmap(($W*$Scale), ($H*$Scale))
$g = [System.Drawing.Graphics]::FromImage($dst)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,($W*$Scale),($H*$Scale))), (New-Object System.Drawing.Rectangle($X,$Y,$W,$H)), [System.Drawing.GraphicsUnit]::Pixel)
$dst.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose(); $src.Dispose()
Write-Output ('crop ' + $Out + ' from ' + $X + ',' + $Y + ' ' + $W + 'x' + $H + ' x' + $Scale)
