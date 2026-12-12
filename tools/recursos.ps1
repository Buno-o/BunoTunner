# BunoTunner - prepara os arquivos que vao embutidos no .exe (chamado pelo build.bat)
#  - cada arquivo de src\Recursos (e subpastas) vira o recurso "bt.<caminho com pontos>" (ex.: bt.Icones.Steampunk.fan.png)
#  - as DLLs de libs\ entram comprimidas (GZip) como "<nome>.dll.gz": o .exe fica ~1,5 MB menor e o programa descomprime ao carregar
#  - libs\IntelMCHBAR.bin entra como esta
# Gera obj\recursos.rsp, que o csc le com @obj\recursos.rsp (evita o limite de tamanho da linha de comando do cmd)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$obj = Join-Path $raiz 'obj'
$gz = Join-Path $obj 'gz'
New-Item -ItemType Directory -Force -Path $gz | Out-Null
$linhas = New-Object System.Collections.Generic.List[string]
$rec = Join-Path $raiz 'src\Recursos'
Get-ChildItem -LiteralPath $rec -Recurse -File | Where-Object { $_.Extension -ne '.cs' } | Sort-Object FullName | ForEach-Object {
    $sub = $_.FullName.Substring($rec.Length + 1)
    # caminho relativo a pasta do projeto: o csc le o arquivo .rsp sem problema mesmo se a pasta tiver acento no nome
    $linhas.Add('"/resource:src\Recursos\' + $sub + ',bt.' + $sub.Replace('\', '.') + '"')
}
$nDll = 0
Get-ChildItem -LiteralPath (Join-Path $raiz 'libs') -Filter *.dll -File | ForEach-Object {
    $dst = Join-Path $gz ($_.Name + '.gz')
    $in = [System.IO.File]::OpenRead($_.FullName)
    $out = [System.IO.File]::Create($dst)
    $z = New-Object System.IO.Compression.GZipStream($out, [System.IO.Compression.CompressionLevel]::Optimal)
    try { $in.CopyTo($z) } finally { $z.Dispose(); $out.Dispose(); $in.Dispose() }
    $linhas.Add('"/resource:obj\gz\' + $_.Name + '.gz,' + $_.Name + '.gz"')
    $nDll++
}
$mch = Join-Path $raiz 'libs\IntelMCHBAR.bin'
if (Test-Path -LiteralPath $mch) { $linhas.Add('"/resource:libs\IntelMCHBAR.bin,IntelMCHBAR.bin"') }
[System.IO.File]::WriteAllLines((Join-Path $obj 'recursos.rsp'), $linhas)
Write-Host ('Recursos: ' + ($linhas.Count - $nDll) + ' arquivos de src\Recursos/libs + ' + $nDll + ' DLLs comprimidas')
