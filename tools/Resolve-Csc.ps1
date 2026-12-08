# 统一解析 C# 编译器：避免门禁硬编码 Visual Studio 路径（本机 VS18 BuildTools 不存在）。
# 优先级：Roslyn csc.exe（若存在）→ dotnet SDK 的 csc.dll（用 dotnet exec 调用）→ 旧 .NET Framework csc.exe（仅兜底）。
# 用法：dot-source 本文件，然后 & $csc @cscPre <参数>。

$csc = $null
$cscPre = @()

$roslynExes = @(
    'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Program Files\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe',
    'C:\Program Files (x86)\MSBuild\14.0\Bin\Roslyn\csc.exe'
)
foreach ($candidate in $roslynExes) {
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $csc = $candidate; break }
}

if (-not $csc) {
    $dotnet = 'C:\Program Files\dotnet\dotnet.exe'
    $sdkRoot = 'C:\Program Files\dotnet\sdk'
    if ((Test-Path -LiteralPath $dotnet -PathType Leaf) -and (Test-Path -LiteralPath $sdkRoot -PathType Container)) {
        $dll = Get-ChildItem -LiteralPath $sdkRoot -Directory |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName "Roslyn\bincore\csc.dll" } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
            Select-Object -First 1
        if ($dll) {
            $csc = $dotnet
            $fwRoot = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
            $fwRefs = @('mscorlib.dll', 'System.dll', 'System.Core.dll') |
                ForEach-Object { Join-Path $fwRoot $_ } |
                Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
            $cscPre = @('exec', $dll, '-nostdlib+') + @($fwRefs | ForEach-Object { '-r:' + $_ })
        }
    }
}

if (-not $csc) {
    foreach ($legacy in @('C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe', 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe')) {
        if (Test-Path -LiteralPath $legacy -PathType Leaf) { $csc = $legacy; break }
    }
}

if (-not $csc) {
    Write-Host 'CSC_NOT_FOUND_RED: no usable C# compiler on this machine'
    exit 2
}