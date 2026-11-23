# Compiles API doubles, then changes only the fixture's metadata. Never edits
# a game DLL, Unity object, player config, or disk clipboard.
param(
    [Parameter(Mandatory=$true)][string]$Game,
    [Parameter(Mandatory=$true)][string]$Dotnet,
    [Parameter(Mandatory=$true)][string]$Result
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$managed=Join-Path $Game 'Probably Stolen_Data/Managed'
$vm=Join-Path $Game 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'
$pkg=Join-Path $root 'package/SmartInventoryArrange.Mono'
$fixtures=Join-Path $root 'artifacts/MonoContract.CompatibilitySafety/bin/Release/netstandard2.1/MonoContract.CompatibilitySafety.dll'
$hostDll=Join-Path $root 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'
$resultDir=(New-Item -ItemType Directory -Path $Result -Force).FullName
[void][Reflection.Assembly]::LoadFrom((Join-Path $managed 'DseCecil.dll'))
Push-Location $root
try {
    $env:PROBABLY_STOLEN_MONO_DIR=$Game
    $env:DOTNET_ROLL_FORWARD='Major'
    & $Dotnet build tools/MonoEmbedHost -c Release --nologo -warnaserror -p:CheckEolTargetFramework=false -p:NuGetAudit=false
    if($LASTEXITCODE -ne 0){throw "Mono embed host build failed ($LASTEXITCODE)"}
    & $Dotnet build tests/MonoContract/MonoContract.CompatibilitySafety -c Release --nologo -warnaserror -p:NuGetAudit=false
    if($LASTEXITCODE -ne 0){throw "Compatibility contract build failed ($LASTEXITCODE)"}
    [xml]$manifest=Get-Content -LiteralPath (Join-Path $root 'packaging/manifest.xml') -Raw
    if($manifest.ModManifest.GameVersions.Version -cne '0.46D'){throw 'Update the tested game version in the compatibility matrix.'}
    foreach($case in 'normal','a','b','c','d','d-known','e'){
        $path=$fixtures
        if($case -in 'a','b','c','e'){
            $path=Join-Path $resultDir ("fixture-"+$case+'.dll')
            $image=[DseCecil.AssemblyDefinition]::ReadAssembly($fixtures)
            try {
                $module=$image.MainModule
                $helper=$module.GetType('ModHelper')
                $sort=$module.GetType('Il2Cpp.InventorySortHelper')
                switch($case){
                    'a' { ($helper.Methods|Where-Object Name -ceq 'StartCoroutine').Name='UnavailableStartCoroutine' }
                    'b' {
                        $old=$sort.Fields|Where-Object Name -ceq 'undoSnapshots'
                        $old.Name='OriginalFixtureSnapshots'
                        $sort.Fields.Add([DseCecil.FieldDefinition]::new('undoSnapshots',$old.Attributes,$module.TypeSystem.Int32))
                    }
                    'c' { ($sort.Methods|Where-Object Name -ceq 'IsAnchored').Name='RenamedIsAnchored' }
                    'e' { ($helper.Methods|Where-Object Name -ceq 'RunInBackground').Name='UnavailableRunInBackground' }
                }
                $image.Write($path)
            } finally { $image.Dispose() }
        }
        $env:SIA_DIAGNOSTIC_CASE=$case
        $argsToHost=@($hostDll,$vm,$managed,$pkg,$path,'normal',(Join-Path $resultDir "unused-$case.json"),'CompatDiagnosticsChecks')
        & $Dotnet @argsToHost | Tee-Object -FilePath (Join-Path $resultDir "$case.txt")
        $rc=$LASTEXITCODE
        if($rc -ne 0 -or !(Select-String -LiteralPath (Join-Path $resultDir "$case.txt") -SimpleMatch "COMPAT_DIAGNOSTICS PASS $case checks=" -Quiet)){
            throw "Compatibility diagnostic scenario $case failed ($rc)."
        }
    }
} finally { Remove-Item Env:SIA_DIAGNOSTIC_CASE -ErrorAction SilentlyContinue; Pop-Location }
