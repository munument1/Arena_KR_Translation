# Rebuild glyphs (optional), the mod DLL and kr.korean-language.armod; -Install copies it into the game's Mods folder.
param([switch]$Bake, [switch]$Install)
$ErrorActionPreference = 'Stop'
$r = $PSScriptRoot
if ($Bake) {
    py -3 -I "$r\tools\bake_hangul.py" "$r\src\ArenaKR\hangul.krfn"
    if ($LASTEXITCODE -ne 0) { throw 'glyph bake failed' }
}
dotnet build "$r\src\ArenaKR\ArenaKR.csproj" -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
Copy-Item "$r\src\ArenaKR\bin\Release\netstandard2.1\ArenaKR.dll" "$r\package" -Force
if (Test-Path "$r\fonts\Galmuri-v2.40.4\LICENSE.txt") { Copy-Item "$r\fonts\Galmuri-v2.40.4\LICENSE.txt" "$r\package\LICENSE-Galmuri-OFL.txt" -Force }
$z = "$r\out\kr.korean-language.armod"
New-Item -ItemType Directory -Force "$r\out" | Out-Null
if (Test-Path $z) { Remove-Item $z }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($z, 'Create')
try {
    foreach ($f in Get-ChildItem "$r\package" -Recurse -File) {
        $rel = $f.FullName.Substring("$r\package".Length + 1).Replace('\', '/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $rel) | Out-Null
    }
} finally { $zip.Dispose() }
"built $z ($((Get-Item $z).Length) bytes)"
if ($Install) {
    $mods = Join-Path $env:USERPROFILE 'AppData\LocalLow\TrainDontStop\Arena Rebuilt\Mods'
    Copy-Item $z $mods -Force
    "installed to $mods"
}
