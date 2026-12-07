$gd = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
$exe = Join-Path $gd 'worldbox.exe'
$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = ('"' + $exe + '"'); CurrentDirectory = $gd }
Write-Output ('return=' + $r.ReturnValue + ' pid=' + $r.ProcessId)
