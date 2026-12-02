param(
    [string]$LibsDir = '',
    [string]$OutputDir = (Join-Path $PSScriptRoot 'bin')
)

$mutexScope = [System.IO.Path]::GetFullPath($PSScriptRoot).ToUpperInvariant()
$mutexBytes = [System.Text.Encoding]::UTF8.GetBytes($mutexScope)
$sha256 = [System.Security.Cryptography.SHA256]::Create()
$mutexHash = [System.BitConverter]::ToString(
    $sha256.ComputeHash($mutexBytes)
).Replace('-', '').Substring(0, 16)
$sha256.Dispose()
$buildMutex = New-Object System.Threading.Mutex($false, "Local\ClassicalEconomicsBuild_$mutexHash")
$buildLockHeld = $false
try {
    try {
        $buildLockHeld = $buildMutex.WaitOne([TimeSpan]::FromMinutes(5))
    } catch [System.Threading.AbandonedMutexException] {
        $buildLockHeld = $true
    }
    if (-not $buildLockHeld) {
        Write-Host 'Timed out waiting for the ClassicalEconomics build lock.'
        exit 6
    }

$root = $PSScriptRoot
$diag = Join-Path $root 'build_diag.txt'
$errors = Join-Path $root 'errors.txt'

# 依赖库目录自动定位（避免机器特定路径写进仓库）：
#   显式 -LibsDir > 环境变量 CLASSICALECONOMICS_LIBS > 候选目录中第一个含 Assembly-CSharp.dll 的
if ([string]::IsNullOrEmpty($LibsDir)) {
    $libCandidates = @(
        (Join-Path $root '..\共用游戏源码\libs'),
        (Join-Path $root '..\libs'),
        (Join-Path $root 'libs')
    )
    if (-not [string]::IsNullOrEmpty($env:CLASSICALECONOMICS_LIBS)) {
        $libCandidates = @($env:CLASSICALECONOMICS_LIBS) + $libCandidates
    }
    foreach ($candidate in $libCandidates) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'Assembly-CSharp.dll') -PathType Leaf) { $LibsDir = $candidate; break }
    }
    if ([string]::IsNullOrEmpty($LibsDir)) { $LibsDir = $libCandidates[0] }
}

if (-not [System.IO.Path]::IsPathRooted($LibsDir)) {
    $LibsDir = Join-Path $root $LibsDir
}
if (-not [System.IO.Path]::IsPathRooted($OutputDir)) {
    $OutputDir = Join-Path $root $OutputDir
}
$LibsDir = [System.IO.Path]::GetFullPath($LibsDir)
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
$out = Join-Path $OutputDir 'EconomyMod.dll'

"BUILD_ROOT: $root" | Out-File -Encoding utf8 $diag
"LIBS_DIR: $LibsDir" | Out-File -Encoding utf8 -Append $diag
"OUTPUT: $out" | Out-File -Encoding utf8 -Append $diag
'' | Out-File -Encoding utf8 $errors

$cscCandidates = @(
    'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $csc) {
    $message = "csc.exe not found. Checked: $($cscCandidates -join ', ')"
    Write-Host $message
    $message | Out-File -Encoding utf8 $errors
    'CSC_NOT_FOUND' | Out-File -Encoding utf8 -Append $diag
    'EXIT_CODE: 1' | Out-File -Encoding utf8 -Append $diag
    exit 1
}

"CSC_OK: $csc" | Out-File -Encoding utf8 -Append $diag
Write-Host "CSC: $csc"

$referenceNames = @(
    'Assembly-CSharp.dll',
    'NeoModLoader.dll',
    'UnityEngine.dll',
    'UnityEngine.CoreModule.dll',
    'UnityEngine.UI.dll',
    'UnityEngine.UIModule.dll',
    'UnityEngine.TextRenderingModule.dll',
    'UnityEngine.InputLegacyModule.dll'
    'UnityEngine.ImageConversionModule.dll',
    'mscorlib.dll',
    'System.dll',
    'System.Core.dll',
    'netstandard.dll',
    'Newtonsoft.Json.dll',
    '0Harmony.dll'
)
$refs = $referenceNames | ForEach-Object { Join-Path $LibsDir $_ }

# ── 【名牌 GDP 起】原版 internal 成员的可见性：游戏内 NML 用 **Publicized** 程序集编译本模组
#    （mod.json 的 UsePublicizedAssembly=true），所以源码里可以写 NameplateText.showTextKingdom
#    这类 internal 成员；而 libs 里的 Assembly-CSharp.dll 是**原版未 publicize 的**，
#    拿它编译会 CS0122。为让本地编译与游戏内编译**同一套可见性**（同源同版本），
#    这里优先改用游戏目录里 NML 自己的 Assembly-CSharp-Publicized.dll。
#    · 只在**本仓库对应的构建 719** 上生效（路径写死的是本机 Steam 安装位置）；
#    · 找不到就退回 libs 原件并在 build_diag.txt 记一行 PUBLICIZED_FALLBACK —— 此时
#      internal 相关源码会编译失败，属于**环境缺件**，不是代码问题（不静默假绿）。
$publicizedCandidates = @()
if (-not [string]::IsNullOrEmpty($env:CLASSICALECONOMICS_PUBLICIZED)) {
    $publicizedCandidates += $env:CLASSICALECONOMICS_PUBLICIZED
}
$publicizedCandidates += @(
    # 【2026-11-19 回退】OWL 安装里的那份 publicized 对应旧版 Assembly-CSharp（2.15MB），
    # 与我们的 4.5MB 版本不匹配（缺 StatsWindow）⇒ 不能用，只保留 Steam 路径。
    'D:\Program Files (x86)\Steam\steamapps\common\worldbox\worldbox_Data\StreamingAssets\mods\NML\Assembly-CSharp-Publicized.dll',
    (Join-Path $root '..\共用游戏源码\libs\Assembly-CSharp-Publicized.dll')
)
$publicized = $null
foreach ($candidate in $publicizedCandidates) {
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $publicized = $candidate; break }
}
if ($publicized) {
    $refs = $refs | ForEach-Object { if ([System.IO.Path]::GetFileName($_) -eq 'Assembly-CSharp.dll') { $publicized } else { $_ } }
    "PUBLICIZED_OK: $publicized" | Out-File -Encoding utf8 -Append $diag
} else {
    'PUBLICIZED_FALLBACK: 未找到 Assembly-CSharp-Publicized.dll（internal 成员相关源码会 CS0122）' | Out-File -Encoding utf8 -Append $diag
}

$missingRefs = @($refs | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
if ($missingRefs.Count -gt 0) {
    $message = "Missing dependencies:`r`n$($missingRefs -join "`r`n")"
    Write-Host $message
    $message | Out-File -Encoding utf8 $errors
    'DEPENDENCY_CHECK_FAILED' | Out-File -Encoding utf8 -Append $diag
    'EXIT_CODE: 2' | Out-File -Encoding utf8 -Append $diag
    exit 2
}
'DEPENDENCIES_OK' | Out-File -Encoding utf8 -Append $diag

$excludedDirectories = @('bin', 'obj', 'evidence', 'tools', 'release')
$src = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File -Recurse | Where-Object {
    $relativePath = $_.FullName.Substring($root.Length).TrimStart('\', '/')
    $pathParts = $relativePath -split '[\\/]'
    -not ($pathParts | Where-Object { $excludedDirectories -contains $_ })
} | ForEach-Object { $_.FullName })

if ($src.Count -eq 0) {
    $message = "No C# source files found under $root"
    Write-Host $message
    $message | Out-File -Encoding utf8 $errors
    'SOURCE_CHECK_FAILED' | Out-File -Encoding utf8 -Append $diag
    'EXIT_CODE: 3' | Out-File -Encoding utf8 -Append $diag
    exit 3
}
"SOURCE_COUNT: $($src.Count)" | Out-File -Encoding utf8 -Append $diag

try {
    if (-not (Test-Path -LiteralPath $OutputDir -PathType Container)) {
        New-Item -ItemType Directory -Path $OutputDir -Force -ErrorAction Stop | Out-Null
    }
    if (Test-Path -LiteralPath $out -PathType Leaf) {
        Remove-Item -LiteralPath $out -Force -ErrorAction Stop
    }
} catch {
    $message = "Unable to prepare output: $($_.Exception.Message)"
    Write-Host $message
    $message | Out-File -Encoding utf8 $errors
    'OUTPUT_PREPARE_FAILED' | Out-File -Encoding utf8 -Append $diag
    'EXIT_CODE: 4' | Out-File -Encoding utf8 -Append $diag
    exit 4
}

$compilerArgs = @(
    '/target:library',
    "/out:$out",
    '/nostdlib',
    '/noconfig',
    '/langversion:latest',
    '/nowarn:CS0436',
    "/lib:$LibsDir"
)
$compilerArgs += $refs | ForEach-Object { "/reference:$_" }

& $csc @compilerArgs @src *> $errors
$cscExitCode = $LASTEXITCODE

Write-Host "EXIT_CODE: $cscExitCode"
"EXIT_CODE: $cscExitCode" | Out-File -Encoding utf8 -Append $diag
if ($cscExitCode -eq 0) {
    $file = Get-Item -LiteralPath $out -ErrorAction SilentlyContinue
    if ($file) {
        Write-Host "BUILD_OK: $($file.FullName) ($($file.Length) bytes)"
        "BUILD_OK: $($file.Length)" | Out-File -Encoding utf8 -Append $diag
    } else {
        Write-Host "BUILD_OK: csc exited successfully; output file was not found at $out"
        'BUILD_OK: OUTPUT_NOT_FOUND' | Out-File -Encoding utf8 -Append $diag
        exit 5
    }
} else {
    Write-Host "BUILD_FAILED (see $errors)"
    'BUILD_FAILED' | Out-File -Encoding utf8 -Append $diag
}

exit $cscExitCode
} finally {
    if ($buildLockHeld) { $buildMutex.ReleaseMutex() }
    $buildMutex.Dispose()
}
