param([string]$OutputDirectory = '成品')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$name = 'NIKKE战斗专注辅助'
$folder = Join-Path $OutputDirectory $name
$archive = "$folder.zip"
if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath $archive)) {
    throw '输出位置已有成品，请用 -OutputDirectory 指定新的目录，以免覆盖已保存的方案。'
}
if (!(Test-Path -LiteralPath 'video-runtime\python.exe')) { throw '缺少 video-runtime' }
$target = (New-Item -ItemType Directory -Path $folder).FullName
& .\build.ps1 -OutputPath (Join-Path $target "$name.exe")
Copy-Item -LiteralPath '使用说明.txt' -Destination $target
# Distribute the bundled runtime and licenses without caches or local install paths.
$runtime = (Resolve-Path -LiteralPath 'video-runtime').Path
Get-ChildItem -LiteralPath $runtime -Recurse -File -Force | ForEach-Object {
    if ($_.Extension -eq '.pyc' -or $_.Name -eq 'direct_url.json' -or $_.FullName -match '\\__pycache__\\') { return }
    $destination = Join-Path "$target\video-runtime" $_.FullName.Substring($runtime.Length+1)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $destination
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($target,"$target.zip",[IO.Compression.CompressionLevel]::Optimal,$true)
Get-Item -LiteralPath $target,"$target.zip" | Select-Object FullName,Length
