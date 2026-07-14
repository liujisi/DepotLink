[CmdletBinding()]
param(
    [string]$KspRoot
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'common.ps1')
$resolvedKspRoot = Resolve-DepotLinkKspRoot -KspRoot $KspRoot

if (Get-Process -Name 'KSP_x64' -ErrorAction SilentlyContinue) {
    throw 'KSP_x64 is running. Close KSP before deploying DepotLink.'
}

$source = Join-Path $repoRoot 'artifacts\package\GameData\DepotLink'
if (-not (Test-Path -LiteralPath $source)) { throw 'Verified package staging is missing. Run verify-package.ps1 first.' }
$destination = Join-Path $resolvedKspRoot 'GameData\DepotLink'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $destination -Recurse -Force

$sourceDll = Join-Path $source 'Plugins\DepotLink.dll'
$destinationDll = Join-Path $destination 'Plugins\DepotLink.dll'
$sourceHash = (Get-FileHash -LiteralPath $sourceDll -Algorithm SHA256).Hash
$destinationHash = (Get-FileHash -LiteralPath $destinationDll -Algorithm SHA256).Hash
if ($sourceHash -ne $destinationHash) { throw 'Deployed DLL checksum does not match the staged package.' }
Write-Output "Deployed $source to $destination"
Write-Output "DepotLink.dll SHA256 $destinationHash"
