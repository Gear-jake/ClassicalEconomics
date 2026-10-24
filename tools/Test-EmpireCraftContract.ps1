param(
    [string]$EcRoot = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\Mods\EMPIRECRAFT(帝国盒子)',
    [string]$VerifiedVersion = '0.4.7Beta2'
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：帝盒 EMPIRECRAFT **契约自检**（帝盒更新后重跑这一条，5 秒知道哪条断了）
#
# 为什么需要：我们的兼容是**反射读帝盒内部成员**实现的，帝盒一更新就可能静默断。
# 这个脚本离线扫描本机安装的帝盒**源码**，逐条断言我们用到的成员还在、签名没变。
#
# 用法：powershell -File tools\Test-EmpireCraftContract.ps1
#   · 没装帝盒 ⇒ EC_CONTRACT_SKIP（exit 0）
#   · 装了但某条成员不见了 ⇒ EC_CONTRACT_RED 并打印"哪一条、期望什么、找的是什么"
#   · 版本 ≠ 我们实测过的版本 ⇒ 打印 EC_CONTRACT_NOTE（不判红，因为可能是兼容的新版）
#
# 纪律：本脚本**只读**帝盒目录，不修改、不引用、不反射加载。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

if (-not (Test-Path -LiteralPath $EcRoot -PathType Container)) {
    Write-Host "EC_CONTRACT_SKIP: 未安装帝国盒子（$EcRoot 不存在）"
    exit 0
}

$scripts = Join-Path $EcRoot 'Scripts'
if (-not (Test-Path -LiteralPath $scripts -PathType Container)) {
    Write-Host "EC_CONTRACT_SKIP: 帝盒目录在但没有 Scripts\\（可能是预编译版）"
    exit 0
}

# 版本
$ver = 'unknown'
$mj = Join-Path $EcRoot 'mod.json'
if (Test-Path -LiteralPath $mj -PathType Leaf) {
    try {
        $obj = Get-Content -LiteralPath $mj -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($obj.version) { $ver = [string]$obj.version }
    } catch { }
}
if ($ver -ne $VerifiedVersion) {
    Write-Host "EC_CONTRACT_NOTE: 帝盒版本 = $ver（我们实测过的是 $VerifiedVersion）—— 若本脚本仍 GREEN，说明成员还在；但**行为语义**仍需实机抽验"
}

# 把全部源码拼成一个大文本（几 MB，够快）
$sb = New-Object System.Text.StringBuilder
foreach ($f in (Get-ChildItem -LiteralPath $scripts -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue)) {
    [void]$sb.AppendLine([System.IO.File]::ReadAllText($f.FullName, $utf8))
}
$all = $sb.ToString()
if ([string]::IsNullOrWhiteSpace($all)) {
    Write-Host "EC_CONTRACT_SKIP: Scripts\\ 下没有 .cs（预编译版）"
    exit 0
}

# 契约表：Id → 说明 → 必须命中的正则（任一缺失即 RED）
$contracts = @(
    @{ Id = 'city-population-gettotal';   What = 'CityPopulationSystem.GetTotal(City) → float';      Pattern = 'class\s+CityPopulationSystem'; Need = 'static\s+float\s+GetTotal\s*\(\s*City' },
    @{ Id = 'admin-control-get';          What = 'AdministrativeControlSystem.Get(City) → float';     Pattern = 'class\s+AdministrativeControlSystem'; Need = 'static\s+float\s+Get\s*\(\s*City' },
    @{ Id = 'kingdom-treasury-read';      What = 'KingdomExtension.GetTreasuryBalance(Kingdom)';       Pattern = 'class\s+KingdomExtension'; Need = 'GetTreasuryBalance\s*\(' },
    @{ Id = 'kingdom-treasury-write';     What = 'KingdomExtension.AddMoney / SubMoney';                Pattern = 'class\s+KingdomExtension'; Need = 'AddMoney\s*\(' },
    @{ Id = 'kingdom-treasury-sub';       What = 'KingdomExtension.SubMoney';                           Pattern = 'class\s+KingdomExtension'; Need = 'SubMoney\s*\(' },
    @{ Id = 'empire-currentmoney';        What = 'Empire.CurrentMoney（帝国榜数据源）';                 Pattern = 'class\s+Empire\b'; Need = 'CurrentMoney' },
    @{ Id = 'treasury-report';            What = 'TreasurySystem.Report(Kingdom) → TreasuryReport';    Pattern = 'class\s+TreasurySystem'; Need = 'TreasuryReport\s+Report\s*\(\s*Kingdom' },
    @{ Id = 'city-getorcreate';           What = 'CityExtension.GetOrCreate(City, bool)';                Pattern = 'class\s+CityExtension'; Need = 'GetOrCreate\s*\(\s*this\s+City' },
    @{ Id = 'market-goods';               What = 'MarketSystem.Goods（四商品枚举数组）';                  Pattern = 'class\s+MarketSystem'; Need = 'Good\s*\[\s*\]\s+Goods' },
    @{ Id = 'market-price';               What = 'MarketSystem.Price(City, Good)';                       Pattern = 'class\s+MarketSystem'; Need = 'static\s+float\s+Price\s*\(\s*City' },
    @{ Id = 'market-stock';               What = 'MarketSystem.Stock(City, Good)';                       Pattern = 'class\s+MarketSystem'; Need = 'static\s+int\s+Stock\s*\(\s*City' },
    @{ Id = 'market-capacity';            What = 'MarketSystem.Capacity(City)';                          Pattern = 'class\s+MarketSystem'; Need = 'static\s+int\s+Capacity\s*\(\s*City' },
    @{ Id = 'enterprise-cash';            What = 'EnterpriseSystem 的 Cash / TakeCash / TaxableCash';    Pattern = 'class\s+EnterpriseSystem'; Need = 'TakeCash' },
    @{ Id = 'enterprise-taxable';         What = 'EnterpriseSystem.TaxableCash（征税税基）';              Pattern = 'class\s+EnterpriseSystem'; Need = 'TaxableCash' },
    @{ Id = 'collect-resident-tax';       What = 'TreasurySystem.CollectResidentTax（征税入账管道）';     Pattern = 'class\s+TreasurySystem'; Need = 'CollectResidentTax\s*\(' },
    @{ Id = 'social-class-enum';          What = 'SocialClass 12 阶层枚举（名称为准）';                   Pattern = 'enum\s+SocialClass'; Need = 'Noble' },
    @{ Id = 'social-class-landlord';      What = 'SocialClass.Landlord';                                 Pattern = 'enum\s+SocialClass'; Need = 'Landlord' },
    @{ Id = 'social-class-guoren';        What = 'SocialClass.Guoren / Yeren';                           Pattern = 'enum\s+SocialClass'; Need = 'Guoren' }
)

$red = @()
foreach ($c in $contracts) {
    $okType = $all -match $c.Pattern
    $okMember = $all -match $c.Need
    if (-not ($okType -and $okMember)) {
        $why = if (-not $okType) { '类型没找到' } else { '成员/签名没找到' }
        $red += ("{0} :: {1} :: {2} :: 找的是 /{3}/" -f $c.Id, $c.What, $why, $c.Need)
    }
}

if ($red.Count -gt 0) {
    Write-Host ("EC_CONTRACT_RED: {0} 项契约失效（帝盒版本 {1}）—— 反射会静默读不到，先修这些再用：" -f $red.Count, $ver)
    foreach ($r in $red) { Write-Host ("  - " + $r) }
    exit 1
}

Write-Host ("EC_CONTRACT_GREEN: {0} 项帝盒契约全部命中（帝盒版本 {1}；实测基准 {2}）" -f $contracts.Count, $ver, $VerifiedVersion)
exit 0
