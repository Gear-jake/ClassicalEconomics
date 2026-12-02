param(
    [string]$LogPath = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\Mods\古典经济学\runtime.log',
    [int]$FromLine = 0
)
$ErrorActionPreference = 'Stop'
$lines = [System.IO.File]::ReadAllLines($LogPath, [System.Text.Encoding]::UTF8)
if ($FromLine -lt 1) {
    $FromLine = 1
    for ($i = $lines.Length - 1; $i -ge 0; $i--) {
        if ($lines[$i].Contains('=== 启动')) { $FromLine = $i + 1; break }
    }
}
$samplePattern = '帧=(?<frame>[\d.]+)ms runner=(?<runner>[\d.]+)ms 地图=(?<map>[\d.]+)ms 铭牌=(?<label>[\d.]+)ms 前台=(?<focus>True|False) 加载=(?<loading>True|False)'
$invariant = [Globalization.CultureInfo]::InvariantCulture
$rows = @(
    for ($i = $FromLine - 1; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        $v = [regex]::Match($line, $samplePattern)
        if (!$v.Success) { continue }
        [pscustomobject]@{
            Line = $i + 1
            Frame = [double]::Parse($v.Groups['frame'].Value, $invariant)
            Runner = [double]::Parse($v.Groups['runner'].Value, $invariant)
            Map = [double]::Parse($v.Groups['map'].Value, $invariant)
            Label = [double]::Parse($v.Groups['label'].Value, $invariant)
            Foreground = $v.Groups['focus'].Value -eq 'True'
            Loading = $v.Groups['loading'].Value -eq 'True'
            Evidence = $line
        }
    }
)
$live = @($rows | Where-Object { $_.Foreground -and !$_.Loading })
Write-Host ('SLOW_FRAMES: from={0} all={1} foreground_nonloading={2} at_least_110ms={3} labels_at_least_50ms={4}' -f $FromLine, $rows.Count, $live.Count, @($live | Where-Object Frame -ge 110).Count, @($live | Where-Object Label -ge 50).Count)
$live | Sort-Object Frame -Descending | Select-Object -First 8 | ForEach-Object { Write-Host ('{0}: {1}' -f $_.Line, $_.Evidence) }
