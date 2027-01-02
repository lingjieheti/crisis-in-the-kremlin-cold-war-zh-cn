[CmdletBinding()]
param(
    [Parameter(Position = 0)][string]$Path,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$modId = 'local-china-stability-zero'

function Assert-GameClosed {
    if (Get-Process -Name CrisisInTheKremlin2 -ErrorAction SilentlyContinue) {
        throw '请完全退出《克里姆林宫危机：冷战》后再操作。'
    }
}

function Read-GameState([string]$Text) {
    $state = ConvertFrom-Json -InputObject ($Text.TrimStart([char]0xFEFF))
    if ($state -isnot [pscustomobject] -or $state.countries.China -isnot [pscustomobject] -or
        $state.modData -isnot [pscustomobject]) {
        throw '无法识别此存档的中国或模组数据。请使用受支持版本的完整游戏存档。'
    }
    return $state
}

Assert-GameClosed
if (-not $Path) {
    Add-Type -AssemblyName System.Windows.Forms
    $picker = New-Object System.Windows.Forms.OpenFileDialog
    try {
        $picker.Title = if ($Remove) { '选择要移除标记的存档' } else { '选择要添加标记的存档' }
        $picker.Filter = '冷战存档 (*.citk2save)|*.citk2save'
        $picker.InitialDirectory = Join-Path $env:USERPROFILE 'AppData\LocalLow\Nostalgames\CrisisInTheKremlin2\saved_games'
        if ($picker.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { return }
        $Path = $picker.FileName
    } finally {
        $picker.Dispose()
    }
}

$file = Get-Item -LiteralPath $Path
if ($file -isnot [IO.FileInfo] -or $file.Extension -ine '.citk2save' -or
    ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw '请选择一个普通的 .citk2save 存档文件。'
}

# Decode the BOM as part of the text so an unchanged prefix also preserves it.
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$raw = $utf8.GetString([IO.File]::ReadAllBytes($file.FullName))
$state = Read-GameState $raw
$data = [regex]::Matches($raw, '(?<!\\)"modData"\s*:\s*\{')
$keys = [regex]::Matches($raw, '(?<!\\)"local-china-stability-zero"\s*:')
$present = $null -ne $state.modData.PSObject.Properties[$modId]
if ($data.Count -ne 1 -or $keys.Count -ne [int]$present) {
    throw '存档中存在重复或无法定位的模组字段，已停止操作。'
}

if ($present) {
    $entry = $state.modData.$modId
    $origin = [guid]::Empty
    if (-not [guid]::TryParseExact($entry.origin, 'D', [ref]$origin) -or $origin -eq [guid]::Empty) {
        throw '此存档中存在无法识别的同名标记，已保留原数据。'
    }
    if (-not $Remove) { Write-Output '此存档已标记，无需重复操作。'; return }

    # Match only the known one-field schema. Never remove another mod's data.
    $pattern = '\G"local-china-stability-zero"\s*:\s*\{\s*"origin"\s*:\s*"' + [regex]::Escape($entry.origin) + '"\s*\}'
    $match = ([regex]$pattern).Match($raw, $keys[0].Index)
    if (-not $match.Success) { throw '标记格式不匹配，无法安全移除。' }
    $left = $raw.Substring(0, $match.Index)
    $right = $raw.Substring($match.Index + $match.Length)
    if ($right -match '^\s*,') { $right = $right -replace '^(\s*),', '$1' }
    else { $left = $left -replace ',(\s*)$', '$1' }
    $updated = $left + $right
} else {
    if ($Remove) { Write-Output '此存档没有标记，无需移除。'; return }
    $start = $data[0].Index + $data[0].Length
    $origin = [guid]::NewGuid()
    $marker = '"local-china-stability-zero":{"origin":"' + $origin.ToString('D') + '"}'
    if ($raw.Substring($start) -notmatch '^\s*\}') { $marker += ',' }
    $updated = $raw.Insert($start, $marker)
}

$check = Read-GameState $updated
if ($Remove) {
    if ($null -ne $check.modData.PSObject.Properties[$modId]) { throw '标记移除检查失败。' }
} elseif ($check.modData.$modId.origin -cne $origin.ToString('D')) {
    throw '标记写入检查失败。'
}

$backup = $file.FullName + '.' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.bak'
$temp = Join-Path $file.DirectoryName ([IO.Path]::GetRandomFileName())
$stream = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try {
    try {
        $bytes = $utf8.GetBytes($updated)
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally {
        $stream.Dispose()
    }
    Assert-GameClosed
    if (-not $raw.Equals($utf8.GetString([IO.File]::ReadAllBytes($file.FullName))) -or [IO.File]::Exists($backup)) {
        throw '操作期间存档发生变化或备份文件已存在，请重新选择存档。'
    }
    [IO.File]::Replace($temp, $file.FullName, $backup)
} finally {
    if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
}

if ($Remove) { Write-Output '已移除标记。' }
else { Write-Output '已添加标记。' }
Write-Output '标记仅在 scope.txt 设为 marked 时生效。使用 all 时，所有战役的中国稳定度都会归零。'
Write-Output "存档  $($file.FullName)"
Write-Output "备份  $backup"
