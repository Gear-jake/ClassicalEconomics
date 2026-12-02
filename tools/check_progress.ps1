cd 'E:\code\new\工程\wb\ClassicalEconomics'
Write-Host "=== 进度自查 ===" 
Write-Host "最近 commit:"; git log --oneline -3
$new = git status --short | Where-Object { $_ -match '\.cs$' }
Write-Host "`n未提交的 .cs 改动:"; if($new){ $new } else { "  （无）" }
Write-Host "`n接缝文件:"
foreach($f in 'Core\Treasury\LedgerTransfer.cs','Core\NewSystems\AnnualDispatcher.cs','Core\Estates\TaxAi.cs','Core\Cabinet\CorruptionEngine.cs','Core\Unrest\StabilityEngine.cs','Core\Trade\TradePolicy.cs','Core\Trade\TradeWar.cs','Core\Military\Caravan.cs'){
  "{0,-44} {1}" -f $f, $(if(Test-Path $f){"OK " + [math]::Round((Get-Item $f).Length/1KB,1) + "KB"}else{"--"})
}
Write-Host "`n编译产物:"; if(Test-Path 'bin\EconomyMod.dll'){ "$((Get-Item 'bin\EconomyMod.dll').Length)B  $((Get-Item 'bin\EconomyMod.dll').LastWriteTime)" }
Write-Host "`n文档产出:"; Get-ChildItem docs\接手分析 -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 3 | ForEach-Object { "  $($_.Name)  $($_.LastWriteTime)" }
