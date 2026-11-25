# Audits the compiled, transitive worker graph; never starts the game.
param(
    [Parameter(Mandatory=$true)][string]$Dll,
    [Parameter(Mandatory=$true)][string]$Managed,
    [Parameter(Mandatory=$true)][string]$Report,
    [switch]$SelfTest
)
$ErrorActionPreference='Stop'
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed 'DseCecil.dll'))
$assembly=[DseCecil.AssemblyDefinition]::ReadAssembly($Dll)
try {
    $module=$assembly.MainModule
    $worker=$module.GetType('SmartInventoryArrange.Core.SolverPrewarmJob')
    $run=@($worker.Methods | Where-Object {$_.Name -ceq 'Run'})
    if($run.Count -ne 1){throw 'Expected exactly one pure worker entry'}
    $hostType=$module.GetType('SmartInventoryArrange.SmartArrangeMonoMod')
    $start=@($hostType.Methods | Where-Object {$_.Name -ceq 'StartPrewarm'})
    if($start.Count -ne 1){throw 'Expected exactly one host prewarm scheduler'}
    $body=$start[0].Body.Instructions
    $handoffs=@($body | Where-Object {
        $_.OpCode.Name -eq 'call' -and $_.Operand -is [DseCecil.MethodReference] -and
        $_.Operand.DeclaringType.FullName -ceq 'ModHelper' -and $_.Operand.Name -ceq 'RunInBackground'
    })
    if($handoffs.Count -ne 1){throw 'Expected one game-owned scheduler handoff'}
    $i=$body.IndexOf($handoffs[0])
    $delegate=$body[$i-3]
    if($i -lt 3 -or $body[$i-1].OpCode.Name -cne 'ldnull' -or $body[$i-2].OpCode.Name -cne 'newobj' -or
        $body[$i-2].Operand.DeclaringType.FullName -cne 'System.Action`1<System.Threading.CancellationToken>' -or
        $delegate.OpCode.Name -cne 'ldftn' -or $delegate.Operand.FullName -cne $run[0].FullName){
        throw 'Scheduler must receive the audited worker directly, with no game-side wrapper or completion delegate'
    }

    $jobConstructor=@($worker.Methods | Where-Object {$_.Name -ceq '.ctor'})
    if($jobConstructor.Count -ne 1){throw 'Expected exactly one pure worker constructor'}
    # Main-thread work may check readiness, create a token and call the
    # game-owned scheduler. Reject side work hidden before the dispatch.
    $hostAllow=@(
        'SmartInventoryArrange.StartupCompatibility::Available',
        'System.Threading.CancellationTokenSource::.ctor',
        'System.Threading.CancellationTokenSource::get_Token',
        'System.Threading.CancellationTokenSource::Dispose',
        'SmartInventoryArrange.Core.SolverPrewarmJob::.ctor',
        'SmartInventoryArrange.Core.SolverPrewarmJob::Run',
        ($body[$i-2].Operand.DeclaringType.FullName+'::.ctor'),
        'ModHelper::RunInBackground',
        'System.Exception::get_Message',
        'System.String::Concat',
        'SmartInventoryArrange.MonoLog::Warning'
    )
    $hostMethods=@(foreach($ins in $body){
        if($ins.Operand -is [DseCecil.MethodReference]){
            $ref=$ins.Operand.DeclaringType.FullName+'::'+$ins.Operand.Name
            if($ref -cnotin $hostAllow){throw "Unexpected pre-dispatch work: $ref"}
            $ins.Operand.FullName
        } elseif($ins.Operand -is [DseCecil.TypeReference] -or $ins.Operand -is [DseCecil.CallSite] -or
                 $ins.Operand -is [DseCecil.FieldReference] -and
                    $ins.Operand.FullName -cne 'System.Threading.CancellationTokenSource SmartInventoryArrange.SmartArrangeMonoMod::_prewarm' -and
                    !($ins.OpCode.Name -ceq 'stsfld' -and $body.IndexOf($ins) -gt $i -and
                      $ins.Operand.FullName -ceq 'SmartInventoryArrange.Core.SolverPrewarmJob SmartInventoryArrange.SmartArrangeMonoMod::_startupSolver')){
            throw "Unexpected pre-dispatch operand: $ins"
        }
    })

    function Invoke-Audit {
        $queue=[System.Collections.Generic.Queue[DseCecil.MethodDefinition]]::new()
        $seen=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $types=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $external=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $lines=[System.Collections.Generic.List[object]]::new()

        function Add-Method($m) {
            if($m -and $seen.Add($m.FullName)){$queue.Enqueue($m)}
        }
        function Own-Type($type) {
            $element=$type.GetElementType()
            return $element.Scope -is [DseCecil.ModuleDefinition] -and
                $element.Scope.Assembly.Name.Name -ceq $assembly.Name.Name
        }
        function Test-Type($type,$where) {
            if(!$type -or $type -is [DseCecil.GenericParameter]){return}
            if($type -is [DseCecil.GenericInstanceType]){
                foreach($arg in $type.GenericArguments){Test-Type $arg $where}
            }
            if($type -is [DseCecil.FunctionPointerType]){throw "Indirect signature prohibited at $where"}
            if($type -is [DseCecil.TypeSpecification]){
                if($type -is [DseCecil.IModifierType]){Test-Type $type.ModifierType $where}
                Test-Type $type.ElementType $where
                return
            }
            if(Own-Type $type){
                $def=$type.Resolve()
                if(!$def){throw "Unresolved managed type $type at $where"}
                if($types.Add($def.FullName)){
                    # Mono can run beforefieldinit initializers at JIT time.
                    # Include all local virtual implementations on types in
                    # the closure (iterators, IDisposable, equality etc.).
                    foreach($member in $def.Methods){
                        if($member.Name -ceq '.cctor' -or $member.IsVirtual -and $member.HasBody){Add-Method $member}
                    }
                    Test-Type $def.BaseType $where
                    foreach($face in $def.Interfaces){Test-Type $face.InterfaceType $where}
                    foreach($arg in $def.GenericParameters){
                        foreach($bound in $arg.Constraints){Test-Type $bound.ConstraintType $where}
                    }
                }
                return
            }
            $outer=$type
            while($outer.DeclaringType){$outer=$outer.DeclaringType}
            $owner=$outer.Scope.Name
            $framework=$owner -cin @('netstandard','mscorlib','System','System.Core','System.Runtime','System.Collections','System.Linq','System.Memory') -and
                ($outer.Namespace -ceq 'System' -or $outer.Namespace.StartsWith('System.',[StringComparison]::Ordinal))
            # Newtonsoft is a general-purpose third-party library, not a game
            # API. Only the already pinned dependency may resolve model JSON.
            $json=$owner -ceq 'Newtonsoft.Json' -and $outer.Scope -is [DseCecil.AssemblyNameReference] -and
                [BitConverter]::ToString($outer.Scope.PublicKeyToken).Replace('-','') -ceq '30AD4FE6B2A6AEED' -and
                ($outer.Namespace -ceq 'Newtonsoft.Json' -or $outer.Namespace.StartsWith('Newtonsoft.Json.',[StringComparison]::Ordinal))
            if(!$framework -and !$json){throw "Forbidden dependency [$owner] $($type.FullName) at $where"}
            [void]$external.Add($owner)
        }
        function Test-MethodRef($reference,$where) {
            Test-Type $reference.DeclaringType $where
            Test-Type $reference.ReturnType $where
            foreach($arg in $reference.Parameters){Test-Type $arg.ParameterType $where}
            if($reference -is [DseCecil.GenericInstanceMethod]){
                foreach($arg in $reference.GenericArguments){Test-Type $arg $where}
            }
            if($reference.DeclaringType.FullName -match '^System\.(Reflection\.Emit|Runtime\.InteropServices\.Marshal|Linq\.Expressions)(\.|$)' -or
                $reference.Name -cin @(
                    'GetFunctionPointer','PrepareMethod','RunClassConstructor','RunModuleConstructor',
                    'DynamicInvoke','CreateDelegate','CreateInstance','InvokeMember'
                ) -or $reference.DeclaringType.FullName -cmatch '^System\.Reflection\.' -and
                    $reference.Name -cmatch '^Invoke$|^Load|^GetValue|^SetValue' -or
                $reference.DeclaringType.FullName -ceq 'System.Type' -and $reference.Name -cin @('GetType','GetMethod','GetField')){
                throw "Runtime code discovery/dispatch prohibited: $reference at $where"
            }
            if(Own-Type $reference.DeclaringType){
                $target=$reference.Resolve()
                if(!$target){throw "Unresolved managed method $reference at $where"}
                Add-Method $target
            }
        }

        Add-Method $run[0]
        Add-Method $jobConstructor[0]
        while($queue.Count){
            $m=$queue.Dequeue()
            $context=$m.FullName
            Test-Type $m.DeclaringType $context
            Test-Type $m.ReturnType $context
            foreach($p in $m.Parameters){Test-Type $p.ParameterType $context}
            foreach($arg in $m.GenericParameters){
                foreach($bound in $arg.Constraints){Test-Type $bound.ConstraintType $context}
            }
            foreach($attr in $m.CustomAttributes){
                if($attr.AttributeType.FullName -match 'StateMachineAttribute$'){
                    foreach($v in $attr.ConstructorArguments){Test-Type $v.Value $context}
                }
            }
            if($m.IsPInvokeImpl -or !$m.HasBody -and !$m.IsAbstract){throw "Non-managed method $context"}
            if(!$m.HasBody){continue}
            foreach($v in $m.Body.Variables){Test-Type $v.VariableType $context}
            foreach($h in $m.Body.ExceptionHandlers){Test-Type $h.CatchType $context}
            foreach($ins in $m.Body.Instructions){
                $op=$ins.Operand
                $site="$context @IL_$($ins.Offset.ToString('x4'))"
                if($ins.OpCode.Name -eq 'calli'){throw "Indirect call prohibited at $site"}
                if($op -is [DseCecil.MethodReference]){Test-MethodRef $op $site}
                elseif($op -is [DseCecil.FieldReference]){
                    Test-Type $op.DeclaringType $site
                    Test-Type $op.FieldType $site
                }
                elseif($op -is [DseCecil.TypeReference]){Test-Type $op $site}
                elseif($op -is [DseCecil.CallSite]){throw "Indirect call-site prohibited at $site"}
            }
            $lines.Add([ordered]@{method=$context;token=$m.MetadataToken.ToInt32();instructions=$m.Body.Instructions.Count})
        }
        if(!($seen -contains 'System.Void SmartInventoryArrange.Core.InsertStartupPrewarm::Run(System.Threading.CancellationToken)') -or
           !($lines | Where-Object {$_.method -match 'NativeStartupPrewarm::Run'})){
            throw 'Expected both detached solver roots within audited worker'
        }
        return [ordered]@{
            entry=$run[0].FullName
            scheduler=$handoffs[0].Operand.FullName
            hostMethods=@($hostMethods | Sort-Object -Unique)
            methods=@($lines | Sort-Object {$_.method})
            types=@($types | Sort-Object)
            externalAssemblies=@($external | Sort-Object)
        }
    }

    $result=Invoke-Audit
    $negative=@()
    if($SelfTest){
        $nested=$module.GetType('SmartInventoryArrange.Core.InsertStartupPrewarm').Methods |
            Where-Object {$_.Name -ceq 'Run'} | Select-Object -First 1
        foreach($sample in @(
            @('Assembly-CSharp','','GameItem'),
            @('UnityEngine.CoreModule','UnityEngine','GameObject'),
            @('Unity.ResourceManager','UnityEngine.ResourceManagement','ResourceManager')
        )){
            $scope=$module.AssemblyReferences | Where-Object {$_.Name -ceq $sample[0]} | Select-Object -First 1
            if(!$scope){throw "Self-test missing reference $($sample[0])"}
            $type=[DseCecil.TypeReference]::new($sample[1],$sample[2],$module,$scope)
            $instructions=$nested.Body.Instructions
            $instructions.Insert(0,[DseCecil.Cil.Instruction]::Create([DseCecil.Cil.OpCodes]::Ldtoken,$type))
            $instructions.Insert(1,[DseCecil.Cil.Instruction]::Create([DseCecil.Cil.OpCodes]::Pop))
            try {
                $null=Invoke-Audit
                throw 'Negative fixture unexpectedly passed'
            } catch {
                if(!$_.Exception.Message.StartsWith("Forbidden dependency [$($sample[0])]",[StringComparison]::Ordinal)){
                    throw
                }
                $negative+=$sample[0]
            } finally {
                $instructions.RemoveAt(1);$instructions.RemoveAt(0)
            }
        }
    }
    $sha256=[System.Security.Cryptography.SHA256]::Create()
    try {$result.dllSha256=[BitConverter]::ToString($sha256.ComputeHash([IO.File]::ReadAllBytes($Dll))).Replace('-','')}
    finally {$sha256.Dispose()}
    $result.rejectedSyntheticDependencies=$negative
    $dir=Split-Path -Parent $Report
    if($dir){[IO.Directory]::CreateDirectory($dir)|Out-Null}
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $Report -Encoding UTF8
    "PREWARM_IL PASS methods=$($result.methods.Count) ownedTypes=$($result.types.Count) gameRefs=0 negative=$($negative.Count) nativeSchedulerOutsideWorker=True"
} finally {$assembly.Dispose()}
