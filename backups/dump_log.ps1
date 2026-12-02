$p='C:/Users/Administrator/AppData/LocalLow/mkarpenko/WorldBox/Player.log'
$c=Get-Content $p
$out=@()
$out += "COUNT=$($c.Count)"
$out += '---HEAD---'
$out += $c[0..([Math]::Min(30,$c.Count-1))]
$out += '---TAIL---'
$out += $c[([Math]::Max(0,$c.Count-40))..($c.Count-1)]
Set-Content -Path 'E:/code/new/工程/wb/ClassicalEconomics/backups/log_dump.txt' -Value $out -Encoding UTF8
Write-Host 'dumped'
