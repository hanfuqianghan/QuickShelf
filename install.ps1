$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# Rhino 7 runs Grasshopper on .NET Framework 4.8, Rhino 8 on .NET 7 and
# Rhino 9 on .NET 8. All three versions share one Grasshopper Libraries
# folder, so only one QuickShelf.gha may be installed at a time.
#
# The net48 build is the universal one: it loads and patches correctly on
# Rhino 7, Rhino 8 and Rhino 9 (verified on all three hosts), so it is always
# preferred. The net7.0 / net8.0 builds are kept for users who want the
# framework-specific build.
$rhino7Build = Join-Path $root "Rhino7\QuickShelf.gha"
$rhino8Build = Join-Path $root "Rhino8\QuickShelf.gha"
$rhino9Build = Join-Path $root "Rhino9\QuickShelf.gha"
$hasRhino7 = Test-Path -LiteralPath "C:\Program Files\Rhino 7\System\Rhino.exe"
$hasRhino8 = Test-Path -LiteralPath "C:\Program Files\Rhino 8\System\Rhino.exe"
$hasRhino9 = Test-Path -LiteralPath "C:\Program Files\Rhino 9\System\Rhino.exe"

$source = $null
$flavour = $null
if ($hasRhino7 -and (Test-Path -LiteralPath $rhino7Build)) {
    $source = $rhino7Build
    $flavour = "Rhino 7 / 8 / 9 通用 (net48)"
} elseif ($hasRhino8 -and (Test-Path -LiteralPath $rhino8Build)) {
    $source = $rhino8Build
    $flavour = "Rhino 8 / 9 通用 (net7.0)"
} elseif ($hasRhino9 -and (Test-Path -LiteralPath $rhino9Build)) {
    $source = $rhino9Build
    $flavour = "Rhino 9 (net8.0)"
} elseif (Test-Path -LiteralPath $rhino7Build) {
    $source = $rhino7Build
    $flavour = "Rhino 7 / 8 / 9 通用 (net48)"
} elseif (Test-Path -LiteralPath $rhino8Build) {
    $source = $rhino8Build
    $flavour = "Rhino 8 / 9 通用 (net7.0)"
} elseif (Test-Path -LiteralPath $rhino9Build) {
    $source = $rhino9Build
    $flavour = "Rhino 9 (net8.0)"
}
if (-not $source) { throw "Cannot find a QuickShelf.gha build in $root" }

$libraries = Join-Path $env:APPDATA "Grasshopper\Libraries"
New-Item -ItemType Directory -Force -Path $libraries | Out-Null

# Grasshopper scans Libraries and its sub folders. Keep a single copy directly
# in Libraries so the plug-in cannot load twice (which duplicated the menu and
# the keyboard hooks).
$legacy = Join-Path $libraries "QuickShelf\QuickShelf.gha"
if (Test-Path -LiteralPath $legacy) {
    Remove-Item -LiteralPath $legacy -Force -ErrorAction SilentlyContinue
}

$target = Join-Path $libraries "QuickShelf.gha"
Copy-Item -LiteralPath $source -Destination $target -Force
try { Unblock-File -LiteralPath $target } catch { }

$version = (Get-Item -LiteralPath $target).VersionInfo.FileVersion
Write-Host ""
Write-Host "QuickShelf $version 已安装（$flavour）："
Write-Host "  $target"
Write-Host ""
if ($hasRhino7) {
    Write-Host "已安装 Rhino 7，使用 net48 版本；该版本在 Rhino 7 / 8 / 9 上都能加载。"
}
if ($hasRhino8 -and $hasRhino9) {
    Write-Host "Rhino 8 与 Rhino 9 共用该目录，因此只放这一份 net48 版本。"
}
Write-Host "安装前请先关闭 Rhino，否则文件被占用无法替换。"
Write-Host "安装完成后重启 Rhino，打开 Grasshopper，即可看到 QuickShelf 菜单。"