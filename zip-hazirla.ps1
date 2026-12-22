# Odev teslimi icin zip hazirlar: kaynak kodlar + bin\Debug (exe ve tum DLL'ler).
# Cikti: proje klasorunun YANINDA GoruntuIsleme.zip (zip kendi icine girmesin diye).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$debug = Join-Path $root 'bin\Debug\net8.0-windows\win-x64'
$zip = Join-Path (Split-Path $root -Parent) 'GoruntuIsleme.zip'

Write-Host '1/4 Debug derleniyor...'
dotnet build "$root\GoruntuIsleme.csproj" -c Debug --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Derleme basarisiz.' }

Write-Host '2/4 exe ve DLL kontrol ediliyor...'
if (-not (Test-Path "$debug\GoruntuIsleme.exe")) { throw "exe yok: $debug" }
$deps = Get-Content "$debug\GoruntuIsleme.deps.json" -Raw | ConvertFrom-Json
$missing = @()
foreach ($t in $deps.targets.PSObject.Properties) {
  foreach ($p in $t.Value.PSObject.Properties) {
    foreach ($k in 'runtime', 'native') {
      if ($p.Value.$k) {
        foreach ($f in $p.Value.$k.PSObject.Properties.Name) {
          $n = Split-Path $f -Leaf
          if (-not (Test-Path "$debug\$n")) { $missing += $n }
        }
      }
    }
  }
}
if ($missing.Count) { throw "Eksik dosyalar: $($missing -join ', ')" }
Write-Host '    Tum gerekli DLL dosyalari mevcut.'

Write-Host '3/4 Zip olusturuluyor...'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $zip) { Remove-Item $zip -Force }
$skip = '\.git\', '\obj\', '\publish\', '\.vs\', '\bin\Release\'
$fs = [IO.File]::Open($zip, 'CreateNew')
$arc = New-Object IO.Compression.ZipArchive($fs, 'Create')
try {
  Get-ChildItem $root -Recurse -File -Force | ForEach-Object {
    $rel = $_.FullName.Substring($root.Length + 1)
    $probe = '\' + $rel
    if ($skip | Where-Object { $probe.StartsWith($_) }) { return }
    if ($_.Extension -in '.user', '.zip') { return }
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($arc, $_.FullName, 'GoruntuIsleme/' + $rel.Replace('\', '/'), 'Optimal')
  }
} finally { $arc.Dispose(); $fs.Dispose() }

Write-Host '4/4 Tamamlandi:'
Write-Host "    $zip  ($([math]::Round((Get-Item $zip).Length/1MB,1)) MB)"
Write-Host '    Bu dosyayi Drive''a yukleyip baglantiyi paylasin.'
