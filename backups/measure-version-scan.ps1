param([string]$GameRoot='D:\Program Files (x86)\Steam\steamapps\common\worldbox')
$ErrorActionPreference='Stop'
$path=Join-Path $GameRoot 'worldbox_Data'
for($i=0;$i -lt 4;$i++) {
    $modulesClock=[Diagnostics.Stopwatch]::StartNew()
    $modules=[Diagnostics.Process]::GetCurrentProcess().Modules
    $count=0
    foreach($module in $modules) { $null=$module.FileName; $count++ }
    Write-Output ('module enumeration ms={0:F2} modules={1}' -f $modulesClock.Elapsed.TotalMilliseconds,$count)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $matches=0
    foreach($file in [IO.Directory]::EnumerateFiles($path, '*team*.*', [IO.SearchOption]::AllDirectories)) {
        $null=([IO.FileInfo]::new($file)).Length
        $matches++
    }
    Write-Output ('enumeration ms={0:F2} matches={1}' -f $clock.Elapsed.TotalMilliseconds,$matches)
}
