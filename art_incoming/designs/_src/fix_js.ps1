$src = 'E:\code\new\工程\wb\ClassicalEconomics\art_incoming\designs\_src'
$bad = @'
<script>if\\(new\\ URLSearchParams\\(location\\.search\\)\\.get('t'\\)==='b'\\)document\\.body\\.classList\\.add\\('theme-b'\\);</script>\\n</body>
'@
$good = @'
<script>if(new URLSearchParams(location.search).get('t')==='b')document.body.classList.add('theme-b');</script>
</body>
'@
foreach ($f in 'qian','zhengce','faling','waijiao','jingji') {
    $p = Join-Path $src "$f.html"
    $c = Get-Content -LiteralPath $p -Raw -Encoding UTF8
    if ($c.Contains($bad)) { $c = $c.Replace($bad, $good) }
    Set-Content -LiteralPath $p -Value $c -Encoding UTF8 -NoNewline
}
Write-Output 'fixed'
