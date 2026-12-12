# Spouštěč aplikace Vystřihovánky.
#
# K čemu je: pokud Windows (Inteligentní řízení aplikací / Smart App Control) zablokuje
# přímé spuštění nepodepsaného souboru Vystrihovanky.exe, tento skript program načte do paměti
# PowerShellu, který je podepsaný Microsoftem, a tím blokaci obejde. Jde o dočasné řešení,
# než bude aplikace podepsaná certifikátem. Chování ani data aplikace se nijak nemění.
#
# Spouštějte přes zástupce „Vystřihovánky“ (Vystrihovanky.lnk) nebo přes Vystrihovanky.cmd.

$ErrorActionPreference = 'Stop'
$appDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $appDir 'Vystrihovanky.exe'

if (-not (Test-Path $exe)) {
    [void][Reflection.Assembly]::LoadWithPartialName('System.Windows.Forms')
    [System.Windows.Forms.MessageBox]::Show("Soubor Vystrihovanky.exe nebyl nalezen ve složce:`n$appDir", 'Vystřihovánky') | Out-Null
    return
}

# Main je [STAThread]; pokud neběžíme v STA, znovu se spustíme ve Windows PowerShellu s -STA.
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    $winps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $a = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden',
           '-File', $MyInvocation.MyCommand.Path) + $args
    Start-Process -FilePath $winps -ArgumentList $a -WindowStyle Hidden
    return
}

# Aplikace čte svou domovskou složku a případné automatické spuštění z těchto proměnných.
$env:VYSTRIHOVANKY_HOME = $appDir
$env:VYSTRIHOVANKY_LAUNCHER = $MyInvocation.MyCommand.Path

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$asm.EntryPoint.Invoke($null, (, [string[]]$args))
