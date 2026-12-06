# Creates inert IL test packages in a new scratch directory. None of the injected IL is executed.
param(
    [Parameter(Mandatory)][string]$Clean,
    [Parameter(Mandatory)][string]$Managed,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$cleanPath = (Resolve-Path -LiteralPath $Clean).Path
if (Test-Path -LiteralPath $Output) { throw 'Fixture output must be new' }
New-Item -ItemType Directory -Path $Output | Out-Null
$root = (Resolve-Path -LiteralPath $Output).Path
if ($root -eq $cleanPath) { throw 'Never overwrite the clean package' }
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed 'DseCecil.dll'))
$identity = 'SmartInventoryArrange.Mono.dll'
$original = Join-Path $cleanPath $identity
function Add-Probe($Module, [string]$Name) {
    $type = [DseCecil.TypeDefinition]::new('GuardSynthetic', $Name, [DseCecil.TypeAttributes]'Public,Abstract,Sealed', $Module.TypeSystem.Object)
    $Module.Types.Add($type)
    $method = [DseCecil.MethodDefinition]::new('Probe', [DseCecil.MethodAttributes]'Public,Static', $Module.TypeSystem.Void)
    $type.Methods.Add($method)
    return $method.Body.GetILProcessor()
}
$cases = @(
    @{Name='release-type'; Type='SiaLocalSelfTestFixture'},
    @{Name='release-resource'; Resource='GuardSynthetic.SelfTest.Manifest.json'},
    @{Name='release-write'; Path='SelfTest/out/synthetic/result.json'},
    @{Name='native-thread'; Native=$true},
    @{Name='prewarm-game'; Scope='Assembly-CSharp'; Namespace=''; TypeName='GameItem'},
    @{Name='prewarm-unity'; Scope='UnityEngine.CoreModule'; Namespace='UnityEngine'; TypeName='GameObject'},
    @{Name='prewarm-resource'; Scope='Unity.ResourceManager'; Namespace='UnityEngine.ResourceManagement'; TypeName='ResourceManager'}
)
$before = (Get-FileHash -LiteralPath $original).Hash
foreach ($case in $cases) {
    $dest = Join-Path $root $case.Name
    New-Item -ItemType Directory -Path $dest | Out-Null
    foreach ($name in @('manifest.xml','README.txt','LICENSE')) {
        Copy-Item -LiteralPath (Join-Path $cleanPath $name) -Destination (Join-Path $dest $name)
    }
    $assembly = [DseCecil.AssemblyDefinition]::ReadAssembly($original)
    try {
        $m = $assembly.MainModule
        if ($case.Scope) {
            $reference = $m.AssemblyReferences | Where-Object { $_.Name -ceq $case.Scope } | Select-Object -First 1
            if (!$reference) { throw "Original prewarm reference test needs $($case.Scope)" }
            $type = [DseCecil.TypeReference]::new($case.Namespace, $case.TypeName, $m, $reference)
            $run = $m.GetType('SmartInventoryArrange.Core.InsertStartupPrewarm').Methods |
                Where-Object {$_.Name -ceq 'Run'} | Select-Object -First 1
            $run.Body.Instructions.Insert(0,[DseCecil.Cil.Instruction]::Create([DseCecil.Cil.OpCodes]::Ldtoken,$type))
            $run.Body.Instructions.Insert(1,[DseCecil.Cil.Instruction]::Create([DseCecil.Cil.OpCodes]::Pop))
        } elseif ($case.Resource) {
            $resource = [DseCecil.EmbeddedResource]::new($case.Resource,[DseCecil.ManifestResourceAttributes]::Private,[byte[]]@(123,125))
            $m.Resources.Add($resource)
        } else {
            $probeName = if ($case.Type) {$case.Type} else {'OrdinaryProbe'}
            $il = Add-Probe $m $probeName
            if ($case.Path) {
                $type = [DseCecil.TypeReference]::new('System.IO','File',$m,$m.TypeSystem.Object.Scope)
                $method = [DseCecil.MethodReference]::new('WriteAllText',$m.TypeSystem.Void,$type)
                $method.Parameters.Add([DseCecil.ParameterDefinition]::new($m.TypeSystem.String))
                $method.Parameters.Add([DseCecil.ParameterDefinition]::new($m.TypeSystem.String))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Ldstr,[string]$case.Path))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Ldstr,'inert test fixture'))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Call,$method))
            } elseif ($case.Native) {
                # Existing game policy recognizes Task.Run as a pending threads capability.
                $type = [DseCecil.TypeReference]::new('System.Threading.Tasks','Task',$m,$m.TypeSystem.Object.Scope)
                $action = [DseCecil.TypeReference]::new('System','Action',$m,$m.TypeSystem.Object.Scope)
                $method = [DseCecil.MethodReference]::new('Run',$type,$type)
                $method.Parameters.Add([DseCecil.ParameterDefinition]::new($action))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Ldnull))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Call,$method))
                $il.Append($il.Create([DseCecil.Cil.OpCodes]::Pop))
            }
            $il.Append($il.Create([DseCecil.Cil.OpCodes]::Ret))
        }
        $assembly.Write((Join-Path $dest $identity))
        "SIA_IL_FIXTURE READY case=$($case.Name)"
    } finally {
        $assembly.Dispose()
    }
}
if ((Get-FileHash -LiteralPath $original).Hash -cne $before) { throw 'Clean package has changed' }
"SIA_IL_FIXTURES PASS count=$($cases.Count) executed=False originalUnchanged=True"
