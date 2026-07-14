function Resolve-DepotLinkKspRoot {
    [CmdletBinding()]
    param(
        [string]$KspRoot
    )

    $candidate = $KspRoot
    if ([string]::IsNullOrWhiteSpace($candidate)) {
        $candidate = $env:DEPOTLINK_KSP_ROOT
    }
    if ([string]::IsNullOrWhiteSpace($candidate)) {
        throw 'KspRoot is required. Pass -KspRoot or set DEPOTLINK_KSP_ROOT.'
    }

    try {
        $resolved = Resolve-Path -LiteralPath $candidate -ErrorAction Stop
    }
    catch {
        throw "KSP root was not found: $candidate. Pass -KspRoot or set DEPOTLINK_KSP_ROOT."
    }

    if (-not (Test-Path -LiteralPath $resolved.Path -PathType Container)) {
        throw "KSP root is not a directory: $candidate. Pass -KspRoot or set DEPOTLINK_KSP_ROOT."
    }

    return $resolved.Path
}

function Resolve-DepotLinkMsBuild {
    [CmdletBinding()]
    param(
        [string]$MSBuildPath
    )

    $requested = $MSBuildPath
    if ([string]::IsNullOrWhiteSpace($requested)) {
        $requested = $env:DEPOTLINK_MSBUILD_PATH
    }

    if (-not [string]::IsNullOrWhiteSpace($requested)) {
        if (Test-Path -LiteralPath $requested -PathType Leaf) {
            return (Resolve-Path -LiteralPath $requested).Path
        }

        $requestedCommand = Get-Command -Name $requested -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $requestedCommand) {
            $requestedCommandPath = $requestedCommand.Source
            if ([string]::IsNullOrWhiteSpace($requestedCommandPath)) {
                $requestedCommandPath = $requestedCommand.Path
            }
            if (-not [string]::IsNullOrWhiteSpace($requestedCommandPath) -and (Test-Path -LiteralPath $requestedCommandPath -PathType Leaf)) {
                return (Resolve-Path -LiteralPath $requestedCommandPath).Path
            }
        }

        throw "MSBuild was not found at '$requested'. Pass -MSBuildPath, set DEPOTLINK_MSBUILD_PATH, or put MSBuild.exe on PATH."
    }

    $pathCommand = Get-Command -Name 'MSBuild.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $pathCommand) {
        $pathCommandPath = $pathCommand.Source
        if ([string]::IsNullOrWhiteSpace($pathCommandPath)) {
            $pathCommandPath = $pathCommand.Path
        }
        if (-not [string]::IsNullOrWhiteSpace($pathCommandPath) -and (Test-Path -LiteralPath $pathCommandPath -PathType Leaf)) {
            return (Resolve-Path -LiteralPath $pathCommandPath).Path
        }
    }

    $programFilesX86 = ${env:ProgramFiles(x86)}
    if (-not [string]::IsNullOrWhiteSpace($programFilesX86)) {
        $vswherePath = Join-Path $programFilesX86 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path -LiteralPath $vswherePath -PathType Leaf) {
            $foundPath = & $vswherePath -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null | Select-Object -First 1
            $foundPath = ([string]$foundPath).Trim()
            if (-not [string]::IsNullOrWhiteSpace($foundPath) -and (Test-Path -LiteralPath $foundPath -PathType Leaf)) {
                return (Resolve-Path -LiteralPath $foundPath).Path
            }
        }
    }

    throw 'MSBuild.exe was not found. Pass -MSBuildPath, set DEPOTLINK_MSBUILD_PATH, put MSBuild.exe on PATH, or install Visual Studio with vswhere.'
}
