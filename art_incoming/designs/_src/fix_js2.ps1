$src = 'E:\code\new\工程\wb\ClassicalEconomics\art_incoming\designs\_src'
$good = @'
<script>if(new URLSearchParams(location.search).get('t')==='b')document.body.classList.add('theme-b');</script>
</body>
'@
foreach ($f in 'qian','zhengce','faling','waijiao','jingji') {
    $p = Join-Path $src "$f.html"
    $c = Get-Content -LiteralPath $p -Raw -Encoding UTF8
    $c = $c -replace '<script>[\s\S]*?</script>\\n</body>', $good
    Set-Content -LiteralPath $p -Value $c -Encoding UTF8 -NoNewline
}
Write-Output 'fixed2'
