$exe = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\worldbox.exe'
$dir = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = '"' + $exe + '"'; CurrentDirectory = $dir }
Write-Output ("rc=" + $r.ReturnValue + " pid=" + $r.ProcessId)
