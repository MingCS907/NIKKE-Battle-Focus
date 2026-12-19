# Run from the checked-out project. Preview by default. Never recurse or overwrite.
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
if (!(Test-Path -LiteralPath (Join-Path $root '.git')) -or
    !(Test-Path -LiteralPath (Join-Path $root 'src\Plans.cs'))) {
    throw '请在报轴软件的 Git 工作目录中运行。'
}
$dest = Join-Path $root '本地资料'
function Assert-LocalFolder([string]$Folder) {
    if (Test-Path -LiteralPath $Folder) {
        $item = Get-Item -LiteralPath $Folder -Force
        if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "目标路径不是普通目录，停止整理 $Folder"
        }
    }
}
Assert-LocalFolder $dest
foreach ($f in (Get-ChildItem -LiteralPath $root -File)) {
    if (($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $f.Name -match '^(~\$|报轴设置|实战记录|pack\.json$|喷子队自动爆裂示例\.json$)') { continue }
    $type = switch ($f.Extension.ToLowerInvariant()) {
        '.docx' { '文档' }
        '.png'  { '图片' }
        '.ong'  { '图片' }
        '.json' { '轴表' }
    }
    if (!$type) { continue }
    $tracked = git -C $root --literal-pathspecs ls-files --cached -- $f.Name
    if ($LASTEXITCODE -ne 0) { throw '无法核对 Git 索引，已停止。' }
    if ($tracked) { continue }
    if ($type -eq '轴表') {
        if ($f.Length -gt 1MB) { continue }
        try { $plan = [IO.File]::ReadAllText($f.FullName) | ConvertFrom-Json -ErrorAction Stop }
        catch { continue }
        if (!$plan.Name -or $plan.Burst -isnot [array] -or $plan.Boss -isnot [array] -or
            $null -ne $plan.Plans) { continue }
    }
    $folder = Join-Path $dest $type
    Assert-LocalFolder $folder
    $target = Join-Path $folder $f.Name
    if (Test-Path -LiteralPath $target) { Write-Warning "已有同名项，跳过 $target"; continue }
    if (!$Apply) { Write-Output "预览  $($f.Name) -> 本地资料\$type\"; continue }
    if ($PSCmdlet.ShouldProcess($f.FullName, "移动到 $target")) {
        [IO.Directory]::CreateDirectory($folder) | Out-Null
        [IO.File]::Move($f.FullName, $target)
        Write-Output "已移动  $target"
    }
}
