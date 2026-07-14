[CmdletBinding()]
param(
    [string]$KspRoot = $env:DEPOTLINK_KSP_ROOT
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($KspRoot)) {
    throw 'KspRoot is required. Pass -KspRoot or set DEPOTLINK_KSP_ROOT.'
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$partPath = Join-Path $repoRoot 'GameData\DepotLink\Parts\DepotLinkTerminal.cfg'
$localizationDirectory = Join-Path $repoRoot 'GameData\DepotLink\Localization'
$localizationPath = Join-Path $localizationDirectory 'en-us_parts.cfg'
$coreLocalizationPath = Join-Path $localizationDirectory 'en-us_core.cfg'
$uiLocalizationPath = Join-Path $localizationDirectory 'en-us_ui.cfg'
$managementWindowPath = Join-Path $repoRoot 'src\DepotLink\UI\DepotLinkManagementWindow.cs'
$presentationResolverPath = Join-Path $repoRoot 'src\DepotLink\UI\KspUiPresentationResolver.cs'
$uiControllerPath = Join-Path $repoRoot 'src\DepotLink\UI\DepotLinkUiController.cs'
$tooltipServicePath = Join-Path $repoRoot 'src\DepotLink\UI\UiTooltipService.cs'
$stylesPath = Join-Path $repoRoot 'src\DepotLink\UI\DepotLinkStyles.cs'
$whitelistPath = Join-Path $repoRoot 'GameData\DepotLink\DepotLink.restockwhitelist'
$iconDirectory = Join-Path $repoRoot 'GameData\DepotLink\Icons'
$part = Get-Content -LiteralPath $partPath -Raw
$localization = Get-Content -LiteralPath $localizationPath -Raw
$coreLocalization = Get-Content -LiteralPath $coreLocalizationPath -Raw
$uiLocalization = Get-Content -LiteralPath $uiLocalizationPath -Raw
$managementWindow = Get-Content -LiteralPath $managementWindowPath -Raw
$presentationResolver = Get-Content -LiteralPath $presentationResolverPath -Raw
$uiController = Get-Content -LiteralPath $uiControllerPath -Raw
$tooltipService = Get-Content -LiteralPath $tooltipServicePath -Raw
$styles = Get-Content -LiteralPath $stylesPath -Raw
$allLocalization = $localization + "`n" + $coreLocalization + "`n" + $uiLocalization
$whitelistLines = @(Get-Content -LiteralPath $whitelistPath | Where-Object { $_.Trim() -and -not $_.Trim().StartsWith('//') })
$failures = [System.Collections.Generic.List[string]]::new()

function Assert-MatchCount {
    param([string]$Text, [string]$Pattern, [int]$Expected, [string]$Label)
    $actual = [regex]::Matches($Text, $Pattern, [System.Text.RegularExpressions.RegexOptions]::Multiline).Count
    if ($actual -ne $Expected) { $failures.Add("$Label`: expected $Expected, found $actual") }
}

function Assert-RequiredLine {
    param([string]$Text, [string]$Key, [string]$Value)
    $pattern = '^\s*' + [regex]::Escape($Key) + '\s*=\s*' + [regex]::Escape($Value) + '\s*$'
    Assert-MatchCount $Text $pattern 1 "$Key = $Value"
}

Assert-MatchCount $part '^\s*PART\s*$' 1 'PART node'
Assert-RequiredLine $part 'name' 'DepotLinkTerminal250'
Assert-RequiredLine $part 'module' 'Part'
Assert-RequiredLine $part 'model' 'Squad/Parts/Resources/ISRU/ISRU'
Assert-RequiredLine $part 'TechRequired' 'experimentalScience'
Assert-RequiredLine $part 'entryCost' '150000'
Assert-RequiredLine $part 'cost' '50000'
Assert-RequiredLine $part 'category' 'Utility'
Assert-RequiredLine $part 'mass' '5'
Assert-RequiredLine $part 'bulkheadProfiles' 'size2, srf'
Assert-RequiredLine $part 'attachRules' '1,1,1,0,0'
Assert-RequiredLine $part 'node_stack_top' '0.0, 1.5, 0.0, 0.0, 1.0, 0.0, 2'
Assert-RequiredLine $part 'node_stack_bottom' '0.0, -1.5, 0.0, 0.0, -1.0, 0.0, 2'
Assert-RequiredLine $part 'title' '#LOC_DepotLink_Part_Terminal250_Title'
Assert-RequiredLine $part 'manufacturer' '#LOC_DepotLink_Part_Manufacturer'
Assert-RequiredLine $part 'description' '#LOC_DepotLink_Part_Terminal250_Description'
Assert-RequiredLine $part 'tags' '#LOC_DepotLink_Part_Terminal250_Tags'
Assert-RequiredLine $part 'name' 'ModuleDepotLinkTerminal'
Assert-RequiredLine $part 'throughputTonsPerDay' '25'
Assert-RequiredLine $part 'electricChargePerTon' '1000'

Assert-MatchCount $part '^\s*MODULE\s*$' 1 'MODULE node'
Assert-MatchCount $part '^\s*RESOURCE\s*$' 0 'RESOURCE node'
Assert-MatchCount $part '^\s*mesh\s*=' 0 'legacy mesh reference'
Assert-MatchCount $part '\{' ([regex]::Matches($part, '\}').Count) 'balanced config braces'
foreach ($forbiddenModule in @('ModuleResourceConverter', 'ModuleCoreHeat', 'ModuleOverheatDisplay', 'ModuleAnimationGroup', 'ModuleRestockISRUAnimation', 'ModuleRestockHeatEffects', 'ModuleCargoPart', 'ModuleInventoryPart')) {
    Assert-MatchCount $part ('^\s*name\s*=\s*' + [regex]::Escape($forbiddenModule) + '\s*$') 0 "forbidden $forbiddenModule"
}

foreach ($token in @(
    '#LOC_DepotLink_Part_Manufacturer',
    '#LOC_DepotLink_Part_Terminal250_Title',
    '#LOC_DepotLink_Part_Terminal250_Description',
    '#LOC_DepotLink_Part_Terminal250_Tags'
)) {
    Assert-MatchCount $localization ('^\s*' + [regex]::Escape($token) + '\s*=\s*\S.*$') 1 "localization $token"
}
Assert-RequiredLine $uiLocalization '#LOC_DepotLink_UI_Accept' 'Accept'
Assert-RequiredLine $uiLocalization '#LOC_DepotLink_UI_JobRunning' 'running'
Assert-RequiredLine $uiLocalization '#LOC_DepotLink_UI_Margin' 'Margin'
Assert-MatchCount $uiLocalization '^\s*#LOC_DepotLink_UI_MarginTooltip\s*=\s*\S.*$' 1 'Margin tooltip localization'
Assert-MatchCount $uiLocalization '^\s*#LOC_DepotLink_UI_BalanceRate\s*=\s*\S.*$' 1 'Balance-rate localization'
Assert-MatchCount $uiLocalization '^\s*#LOC_DepotLink_UI_Margin\s*=' 1 'Margin localization'
Assert-MatchCount $uiLocalization '^\s*#LOC_DepotLink_UI_JobStatusEta\s*=' 0 'removed combined ETA localization'
Assert-MatchCount $presentationResolver '#LOC_DepotLink_UI_JobStatusEta' 0 'separate ETA presentation'
Assert-MatchCount $uiController 'new object\[\]\s*\{\s*null,\s*null,\s*null,\s*null,\s*null,\s*null,\s*VisibleScenes,\s*icon\s*\}' 1 'polled launcher callbacks'
$updateBody = [regex]::Match($uiController, 'private void Update\(\)([\s\S]*?)private void OnGUI').Groups[1].Value
Assert-MatchCount $updateBody 'UpdateVisibility\(\)' 0 'Update must not race IMGUI hover visibility'
Assert-MatchCount $tooltipService 'DepotLinkStyles\.Tooltip' 1 'shared tooltip style'
Assert-MatchCount $tooltipService 'HighLogic\.Skin\.box' 0 'stock gray tooltip style'
Assert-MatchCount $managementWindow 'DepotLinkStyles\.VesselButton' 1 'shared vessel-name style'
Assert-MatchCount $managementWindow 'new GUIContent\(terminal\.VesselName\s*,\s*terminal\.StatusText\)' 0 'redundant vessel ready tooltip'
Assert-MatchCount $managementWindow '#LOC_DepotLink_UI_Global' 0 'redundant global page title'
Assert-MatchCount $styles 'internal static readonly Color Text = Color\.white' 1 'shared white text palette'
Assert-MatchCount $styles 'texture\.SetPixel\(0, 0, new Color\(0f, 0f, 0f, 0\.94f\)\)' 1 'black tooltip background'
Assert-MatchCount $styles 'SetTextColor\(tooltip, Text\)' 1 'shared tooltip text palette'
foreach ($removedUiKey in @(
    '#LOC_DepotLink_UI_Stop',
    '#LOC_DepotLink_UI_EnableAutomation',
    '#LOC_DepotLink_UI_DisableAutomation',
    '#LOC_DepotLink_UI_ToggleAutomation'
)) {
    Assert-MatchCount $uiLocalization ('^\s*' + [regex]::Escape($removedUiKey) + '\s*=') 0 "removed localization $removedUiKey"
}
Assert-MatchCount $allLocalization '(?i)\bbroker(?:age)?\b' 0 'obsolete broker localization wording'

if ($whitelistLines.Count -ne 1 -or $whitelistLines[0].Trim() -ne 'Squad/Parts/Resources/ISRU/') {
    $failures.Add('ReStock whitelist must contain only Squad/Parts/Resources/ISRU/.')
}

$requiredIcons = @('import', 'export', 'orbit', 'surface', 'warning', 'fulfilled', 'settings', 'back', 'close', 'expanded', 'collapsed')
foreach ($icon in $requiredIcons) {
    $iconPath = Join-Path $iconDirectory ($icon + '.png')
    if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) { $failures.Add("Missing packaged UI icon: $iconPath") }
}

$stockModel = Join-Path $KspRoot 'GameData\Squad\Parts\Resources\ISRU\ISRU.mu'
if (-not (Test-Path -LiteralPath $stockModel -PathType Leaf)) {
    $failures.Add("Referenced stock model is missing: $stockModel")
}

$restockBlacklist = Join-Path $KspRoot 'GameData\ReStock\Restock.restockblacklist'
if (Test-Path -LiteralPath $restockBlacklist -PathType Leaf) {
    $blacklistedPaths = @(Get-Content -LiteralPath $restockBlacklist | ForEach-Object { $_.Trim() })
    if ($blacklistedPaths -notcontains 'Squad/Parts/Resources/ISRU/') {
        $failures.Add('Installed ReStock does not blacklist the whitelisted stock ISRU path as expected.')
    }
}

$bundledModels = @(Get-ChildItem -LiteralPath (Split-Path -Parent $partPath) -Recurse -File | Where-Object { $_.Extension -in @('.mu', '.dds', '.png', '.tga', '.mbm') })
if ($bundledModels.Count -ne 0) {
    $failures.Add('Prototype part must not bundle model or texture assets.')
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Error $_ }
    exit 1
}

Write-Output 'DepotLink content checks passed.'
Write-Output "Verified stock model: $stockModel"
