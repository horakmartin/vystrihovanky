# Sestavi Vystrihovanky.exe kompilatorem C#, ktery je soucasti Windows (.NET Framework 4.x).
# Pouziti:  .\build.ps1          -> Vystrihovanky.exe
#           .\build.ps1 -Test    -> navic tests\Vystrihovanky.Test.exe s vestavenym samotestem
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'Kompilator csc.exe (.NET Framework 4) nebyl nalezen.' }

$src = @(Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName })
$common = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001', '/platform:anycpu', '/warn:4',
    "/win32manifest:$(Join-Path $root 'src\app.manifest')",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
)

function Invoke-Csc([string[]]$extra) {
    & $csc @common @extra
    if ($LASTEXITCODE -ne 0) { throw "Preklad selhal (kod $LASTEXITCODE)." }
}

# Ikonu programu kresli sam program; pri prvnim sestaveni ji vygenerujeme.
$ico = Join-Path $root 'src\app.ico'
if (-not (Test-Path $ico)) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('vystrizky_boot_' + [Guid]::NewGuid().ToString('N') + '.exe')
    Invoke-Csc (@("/out:$tmp") + $src)
    Start-Process -FilePath $tmp -ArgumentList '--makeicon', "`"$ico`"" -Wait
    Remove-Item $tmp -Force
    if (-not (Test-Path $ico)) { throw 'Ikonu se nepodarilo vygenerovat.' }
}

$out = Join-Path $root 'Vystrihovanky.exe'
Invoke-Csc (@("/win32icon:$ico", "/out:$out") + $src)
Write-Host "Hotovo: $out"

if ($Test) {
    $testOut = Join-Path $root 'tests\Vystrihovanky.Test.exe'
    $testSrc = @(Get-ChildItem (Join-Path $root 'tests') -Filter *.cs | ForEach-Object { $_.FullName })
    Invoke-Csc (@('/define:SELFTEST', "/win32icon:$ico", "/out:$testOut") + $src + $testSrc)
    Write-Host "Hotovo: $testOut"
}
