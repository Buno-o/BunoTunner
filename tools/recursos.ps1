# BunoTunner - prepares the files embedded in the .exe (called by build.bat)
#  - each file in src\Recursos (and subfolders) becomes the resource "bt.<path with dots>" (e.g. bt.Icones.Steampunk.fan.png)
#  - the DLLs in libs\ are compressed (GZip) as "<name>.dll.gz": the .exe gets ~1.5 MB smaller and the program decompresses them when loading
#  - libs\IntelMCHBAR.bin is embedded as is
# Generates obj\recursos.rsp, which csc reads with @obj\recursos.rsp (avoids the cmd command line length limit)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$obj = Join-Path $raiz 'obj'
$gz = Join-Path $obj 'gz'
New-Item -ItemType Directory -Force -Path $gz | Out-Null
$linhas = New-Object System.Collections.Generic.List[string]
$rec = Join-Path $raiz 'src\Recursos'
Get-ChildItem -LiteralPath $rec -Recurse -File | Where-Object { $_.Extension -ne '.cs' } | Sort-Object FullName | ForEach-Object {
    $sub = $_.FullName.Substring($rec.Length + 1)
    # path relative to the project folder: csc reads the .rsp file even if the folder name has accents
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
Write-Host ('Resources: ' + ($linhas.Count - $nDll) + ' files from src\Recursos/libs + ' + $nDll + ' compressed DLLs')
