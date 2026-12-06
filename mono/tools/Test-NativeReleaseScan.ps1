#requires -Version 7.0
# Uses the original ModScanner.Scan in both localFolder modes, not a mocked receipt or an in-game boot.
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Managed,
    [Parameter(Mandatory)][string]$Report
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $Package 'SmartInventoryArrange.Mono.dll'
$manifestPath = Join-Path $Package 'manifest.xml'
$gamePath = Join-Path $Managed 'Assembly-CSharp.dll'
$names = @((Get-ChildItem -LiteralPath $Package -Force).Name | Sort-Object)
if (($names -join ',') -cne 'LICENSE,manifest.xml,README.txt,SmartInventoryArrange.Mono.dll' -or
    @(Get-ChildItem -LiteralPath $Package -Force | Where-Object {!$_.PSIsContainer -and !$_.LinkType}).Count -ne 4) {
    throw 'SIA_NATIVE_SCAN_INCOMPLETE expected the four staged package files'
}
$dllHash = (Get-FileHash -LiteralPath $path).Hash
$manifestHash = (Get-FileHash -LiteralPath $manifestPath).Hash
$gameHash = (Get-FileHash -LiteralPath $gamePath).Hash
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed 'DseCecil.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed 'UnityEngine.CoreModule.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed '0Harmony.dll'))
$game = [Reflection.Assembly]::LoadFrom($gamePath)
$static = [Reflection.BindingFlags]'Static,Public,NonPublic'
$parser = $game.GetType('ModLoader', $true).GetMethod('ParseManifestForTools', $static)
if (!$parser) { throw 'SIA_NATIVE_SCAN_INCOMPLETE manifest parser missing' }
$manifestArgs = [object[]]@($Package, $null)
$parsed = $parser.Invoke($null, $manifestArgs)
if (!$parsed) { throw 'SIA_NATIVE_SCAN_INCOMPLETE native manifest parse failed' }
$declared = @($parsed.Capabilities | ForEach-Object { $_.ToString() })
if (@($parsed.Assemblies).Count -ne 1 -or @($parsed.Assemblies)[0] -cne 'SmartInventoryArrange.Mono.dll') {
    throw 'SIA_NATIVE_SCAN_INCOMPLETE manifest assembly list differs from the staged DLL'
}
$scanner = $game.GetType('ModScanner', $true).GetMethod('Scan', $static)
if (!$scanner -or ($scanner.GetParameters().Name -join ',') -cne 'dllPaths,allowedReferences,folderPath,localFolder' -or
    $scanner.GetParameters()[3].ParameterType -ne [bool]) {
    throw 'SIA_NATIVE_SCAN_INCOMPLETE unverified ModScanner.Scan signature'
}
foreach ($field in @('Capabilities','Pending','Findings','HardFlags','MethodsScanned','Error')) {
    if (!$scanner.ReturnType.GetField($field)) { throw "SIA_NATIVE_SCAN_INCOMPLETE field=$field" }
}
if (!$scanner.ReturnType.GetProperty('Refused') -or !$scanner.ReturnType.GetProperty('DeprecatedCapabilities')) {
    throw 'SIA_NATIVE_SCAN_INCOMPLETE missing scanner result property'
}
$allowed = [string[]]@((Get-ChildItem -LiteralPath $Managed -File -Filter '*.dll').BaseName + 'SmartInventoryArrange.Mono')
$results = @()
foreach ($mode in @('local','workshop')) {
    $localFolder = $mode -ceq 'local'
    $inputs = [object[]]::new(4)
    $inputs[0] = [string[]]@($path)
    $inputs[1] = $allowed
    $inputs[2] = $Package
    $inputs[3] = $localFolder
    $item = $scanner.Invoke($null, $inputs)
    if (!$item -or $null -eq $item.Pending) { throw "SIA_NATIVE_SCAN_INCOMPLETE mode=$mode native Pending unavailable" }
    $record = [ordered]@{
        mode = $mode; localFolder = $localFolder; refused = [bool]$item.Refused
        pending = @($item.Pending | ForEach-Object { $_.ToString() })
        capabilities = @($item.Capabilities | ForEach-Object { $_.ToString() })
        declared = $declared
        deprecated = @($item.DeprecatedCapabilities | ForEach-Object { $_.ToString() })
        findings = @($item.Findings | ForEach-Object { $_.ToString() })
        hardFlags = @($item.HardFlags | ForEach-Object { $_.ToString() })
        methods = [int]$item.MethodsScanned; error = [string]$item.Error
    }
    $results += $record
    "NATIVE_PERMISSION_SCAN mode=$mode localFolder=$localFolder Refused=$($record.refused) HardFlags=$($record.hardFlags.Count) Declared=$($record.declared.Count) Capabilities=[$($record.capabilities -join ',')] Pending=[$($record.pending -join ' | ')] Methods=$($record.methods) Findings=$($record.findings.Count)"
}
if ((Get-FileHash -LiteralPath $path).Hash -cne $dllHash -or (Get-FileHash -LiteralPath $manifestPath).Hash -cne $manifestHash) {
    throw 'SIA_NATIVE_SCAN_INCOMPLETE staged files changed during scan'
}
[ordered]@{schema=1; dllSha256=$dllHash; manifestSha256=$manifestHash; gameSha256=$gameHash; results=$results} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Report -Encoding utf8
$blocked = $false
foreach ($record in $results) {
    if ($record.pending.Count) {
        $blocked = $true
        [Console]::Error.WriteLine("SIA_NATIVE_PENDING mode=$($record.mode) pending=[$($record.pending -join ' | ')]")
    } elseif ($record.refused -or $record.methods -le 0 -or $record.error -or $record.capabilities.Count -or
              $record.declared.Count -or $record.deprecated.Count -or $record.findings.Count -or $record.hardFlags.Count) {
        $blocked = $true
        [Console]::Error.WriteLine("SIA_NATIVE_SCAN_REJECTED mode=$($record.mode) refused=$($record.refused) methods=$($record.methods)")
    }
}
if ($blocked) { exit 1 }
"SIA_NATIVE_SCAN PASS modes=local,workshop originalPending=True dllSha256=$dllHash"
