param([switch]$Test,[switch]$VideoTest,[switch]$BurstTest,[string]$OutputPath = 'NIKKE战斗专注辅助.exe')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$speech = Get-ChildItem (Join-Path $env:windir 'Microsoft.NET\assembly\GAC_MSIL\System.Speech') -Filter 'System.Speech.dll' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
if (!$speech) {throw 'System.Speech.dll not found'}
$options = @('/nologo','/optimize+','/platform:x64','/codepage:65001',
    '/resource:src\cutins.bin,cutins','/resource:src\slots.bin,slots','/resource:src\digits.bin,digits','/resource:src\sample.txt,sample',
    '/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.Xml.Linq.dll',('/r:' + $speech.FullName))
if (Test-Path video-runtime) { Copy-Item -LiteralPath src\decode.py -Destination video-runtime\decode.py }
if ($BurstTest) {
    if (!(Test-Path '.work\*.frames')) {throw 'Run tests\burst_frames.py first'}
    & $compiler @options /target:exe /main:BurstReplay /out:.work\BurstReplay.exe src\*.cs tests\BurstReplay.cs
    if ($LASTEXITCODE) {throw 'Burst replay compilation failed'}
    & .\.work\BurstReplay.exe
    if ($LASTEXITCODE) {throw 'Burst replay failed'}
} elseif ($VideoTest) {
    New-Item -ItemType Directory -Force .work | Out-Null
    & $compiler @options /target:exe /main:VideoChecks /out:VideoChecks.exe src\*.cs tests\VideoChecks.cs
    if ($LASTEXITCODE) {throw 'Video test compilation failed'}
    & .\VideoChecks.exe
    if ($LASTEXITCODE) {throw 'Video checks failed'}
} elseif ($Test) {
    New-Item -ItemType Directory -Force .work | Out-Null
    & $compiler @options /target:exe /main:Checks /out:.work\Checks.exe src\*.cs tests\Checks.cs tests\ShareChecks.cs
    if ($LASTEXITCODE) {throw 'Test compilation failed'}
    & .\.work\Checks.exe
    if ($LASTEXITCODE) {throw 'Checks failed'}
} else {
    & $compiler @options /target:winexe /win32manifest:src\app.manifest "/out:$OutputPath" src\*.cs
    if ($LASTEXITCODE) {throw 'Build failed'}
}
