$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# All Rhino versions share one Libraries folder and the net48 build loads on
# Rhino 7, 8 and 9, so it is the preferred build here. Fall back to the
# framework-specific builds only when net48 is missing.
$source = Join-Path $root "Rhino7\QuickShelf.gha"
if (-not (Test-Path -LiteralPath $source)) {
    $source = Join-Path $root "Rhino8\QuickShelf.gha"
}
if (-not (Test-Path -LiteralPath $source)) {
    $source = Join-Path $root "Rhino9\QuickShelf.gha"
}
if (-not (Test-Path -LiteralPath $source)) {
    throw "Cannot find $source"
}

$libraries = Join-Path $env:APPDATA "Grasshopper\Libraries"
New-Item -ItemType Directory -Force -Path $libraries | Out-Null
$target = Join-Path $libraries "QuickShelf.gha"

$legacy = Join-Path $libraries "QuickShelf\QuickShelf.gha"
if (Test-Path -LiteralPath $legacy) {
    Remove-Item -LiteralPath $legacy -Force -ErrorAction SilentlyContinue
}

function Test-Locked([string] $path) {
    if (-not (Test-Path -LiteralPath $path)) { return $false }
    try {
        $stream = [IO.File]::Open($path, 'Open', 'ReadWrite', 'None')
        $stream.Close()
        return $false
    } catch {
        return $true
    }
}

$deadline = (Get-Date).AddHours(12)
while ((Test-Locked $target) -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 3
}

if (Test-Locked $target) {
    throw "QuickShelf.gha is still locked. Close Rhino and run this script again."
}

Copy-Item -LiteralPath $source -Destination $target -Force
try { Unblock-File -LiteralPath $target } catch { }

$version = [Reflection.AssemblyName]::GetAssemblyName($target).Version
Write-Host ""
Write-Host "QuickShelf installed:"
Write-Host "  $target"
Write-Host "  version $version"
Write-Host ""
Write-Host "Start Rhino and open Grasshopper."