# Test-NationalTrade.ps1 —— 【R4】国家市场契约
# 计划书 §八：结算守恒（Withdraw == Deposit，差额退回买方）/ 无需求或无库存不结算 /
#              每城每年单数上限生效 / 价格钳制 [1.0, 上限] / 每笔结算必须记 MoneyFlow /
#              只做国内贸易（不得从城市反查王国 —— City.kingdom 是 internal）。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$src = [System.IO.File]::ReadAllText((Join-Path $root 'Core\Market\NationalMarket.cs'), $enc)
$cat = [System.IO.File]::ReadAllText((Join-Path $root 'Core\Market\SpecialtyCatalog.cs'), $enc)
$fail = 0
function Bad([string]$m) { Write-Host "NATIONAL_TRADE_FAIL: $m"; $script:fail++ }

# 1) 守恒：先 Withdraw 买方、再 Deposit 卖方、差额退回买方；随后必须记流水
if ($src -notmatch 'CityTreasury\.Withdraw\(buyer, amount, FlowKind\.Trade') { Bad '未从买方扣款（Withdraw）' }
if ($src -notmatch 'CityTreasury\.Deposit\(seller, \(int\)toSeller, FlowKind\.Trade') { Bad '未给卖方入账（Deposit，按专营拆账后的实收）' }
if ($src -notmatch 'if \(got != toSeller\)') { Bad '没有处理入账少于应得的差额' }
if ($src -notmatch 'Deposit\(buyer, \(int\)\(toSeller - got\)') { Bad '卖方差额未退回买方（守恒被破坏）' }
    if ($src -notmatch 'Deposit\(buyer, \(int\)\(cut - gotK\)') { Bad '国库差额未退回买方（守恒被破坏）' }
if ($src -notmatch 'MoneyFlow\.Record\(buyer, seller, toSeller, FlowKind\.Trade') { Bad '每笔结算未记 MoneyFlow（卖方腿）' }
    if ($src -notmatch 'MoneyFlow\.Record\(buyer, kingdom, cut, FlowKind\.Monopoly') { Bad '专营改道未记 MoneyFlow（国库腿）' }
if ($src -match '\.money\s*[-+]?=') { Bad '直接改 actor.money（必须走金库 API）' }

# 2) 无事不结算：无买家 / 无库存必须跳过
if ($src -notmatch 'if \(_demand\.Count == 0\) continue;') { Bad '无买家时未跳过（应累积库存）' }
if ($src -notmatch 'if \(sData\.SpecialtyStock <= 0\) continue;') { Bad '无库存时未跳过' }

# 3) 上限生效：额度递减 + 用尽即返回
if ($src -notmatch 'int tradesLeft = perCity \* group\.Count;') { Bad '未按每城上限建立额度' }
if ($src -notmatch 'tradesLeft--;') { Bad '额度未递减' }
if ($src -notmatch 'if \(tradesLeft <= 0\) return;') { Bad '额度用尽未返回（上限失效）' }
if ($src -notmatch 'UnrestConfig\.Instance\.NationalTradeMaxPerCity') { Bad '上限未取自配置' }

# 4) 价格钳制 [1.0, 上限]（在目录里）
if ($cat -notmatch 'if \(mult < 1f\) mult = 1f;') { Bad '稀缺倍数下界未钳制' }
if ($cat -notmatch 'if \(mult > maxMult\) mult = maxMult;') { Bad '稀缺倍数上界未钳制' }
if ($src -notmatch 'UnrestConfig\.Instance\.SpecialtyPriceMax') { Bad '价格上限未取自配置' }

# 5) 只做国内贸易：自上而下遍历王国取 Kingdom.cities；不得从城市反查王国
if ($src -notmatch 'kingdom\.cities') { Bad '未使用 Kingdom.cities 枚举（自下而上会踩 internal）' }
if (($src -replace '(?m)//.*$', '') -match '\bcity\.kingdom|\.getKingdom\(\)') { Bad '从城市反查王国（City.kingdom 是 internal，程序集访问不到）' }
if ($src -notmatch 'GameHelpers\.KingdomSnapshot\(\)') { Bad '未使用既有王国快照' }

# 6) 开关门控在调用点（AnnualEconomy）
$ann = [System.IO.File]::ReadAllText((Join-Path $root 'Core\Treasury\AnnualEconomy.cs'), $enc)
if ($ann -notmatch 'if \(UnrestConfig\.Instance\.SpecialtyEnabled\)') { Bad '管线未受 specialty_enabled 门控（关掉应 ≡ 纯原版）' }
if ($ann -notmatch 'Core\.Market\.NationalMarket\.RunYear\(year\);') { Bad '管线未调用 NationalMarket.RunYear' }

if ($fail -gt 0) { Write-Host "NATIONAL_TRADE_RED: $fail"; exit 1 }
Write-Host 'NATIONAL_TRADE_GREEN: 守恒结算 + 单数上限 + 价格钳制 + 流水记录 + 仅国内 + 开关门控'
