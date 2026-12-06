# Offline audit of the exact DLL extracted from the approved ordinary ZIP.
# Does not load the candidate assembly into a runtime or invoke any of its code.
param(
    [Parameter(Mandatory)][string]$Dll,
    [Parameter(Mandatory)][string]$Managed,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$AssemblyVersion,
    [Parameter(Mandatory)][string]$Report
)
$ErrorActionPreference = 'Stop'
$marker = '(?i)sia[ ._/-]*local[ ._/-]*self[ ._\\/:-]*test|self[ ._\\/:-]*test|sia[ ._/-]+test\b|SIA_SELF_TEST|开始自检|请不存档退出'
function Assert-Ordinary([object]$Value, [string]$Where) {
    if ($null -ne $Value -and $Value.ToString() -match $marker) {
        throw "SIA_RELEASE_SELFTEST_PRESENT kind=$Where symbol=$Value"
    }
}
function Test-Attributes($Provider, [string]$Where) {
    if (!$Provider.HasCustomAttributes) { return }
    foreach ($attribute in $Provider.CustomAttributes) {
        Assert-Ordinary $attribute.AttributeType "$Where.attributeType"
        Assert-Ordinary $attribute.Constructor "$Where.attributeConstructor"
        foreach ($argument in $attribute.ConstructorArguments) {
            Assert-Ordinary $argument.Value "$Where.attributeValue"
        }
        foreach ($extra in @($attribute.Fields) + @($attribute.Properties)) {
            if ($null -ne $extra) { Assert-Ordinary $extra.Argument.Value "$Where.attributeValue" }
        }
    }
}
[void][Reflection.Assembly]::LoadFrom((Join-Path $Managed 'DseCecil.dll'))
$dllHash = (Get-FileHash -LiteralPath $Dll).Hash
$assembly = [DseCecil.AssemblyDefinition]::ReadAssembly($Dll)
try {
    if ($assembly.Name.Name -cne 'SmartInventoryArrange.Mono' -or
        $assembly.Name.Version.ToString() -cne $AssemblyVersion) {
        throw "SIA_METADATA_MISMATCH field=assemblyVersion expected=$AssemblyVersion actual=$($assembly.Name.Version)"
    }
    $information = @($assembly.CustomAttributes | Where-Object {$_.AttributeType.FullName -ceq 'System.Reflection.AssemblyInformationalVersionAttribute'})
    if ($information.Count -ne 1 -or $information[0].ConstructorArguments.Count -ne 1 -or
        $information[0].ConstructorArguments[0].Value -cne $Version) {
        throw "SIA_METADATA_MISMATCH field=informationalVersion expected=$Version"
    }
    Test-Attributes $assembly assembly
    $methods = 0
    foreach ($module in $assembly.Modules) {
        Test-Attributes $module module
        Assert-Ordinary $module.Name module
        foreach ($reference in $module.AssemblyReferences) { Assert-Ordinary $reference.FullName assemblyReference }
        foreach ($reference in $module.ModuleReferences) { Assert-Ordinary $reference.Name moduleReference }
        foreach ($reference in $module.GetTypeReferences()) { Assert-Ordinary $reference.FullName typeReference }
        foreach ($reference in $module.GetMemberReferences()) { Assert-Ordinary $reference.FullName memberReference }
        foreach ($resource in $module.Resources) { Assert-Ordinary $resource.Name resource }
        foreach ($type in $module.GetTypes()) {
            Assert-Ordinary $type.FullName type
            Test-Attributes $type type
            foreach ($field in $type.Fields) {
                Assert-Ordinary $field.FullName field
                Assert-Ordinary $field.Constant fieldConstant
                Test-Attributes $field field
            }
            foreach ($property in $type.Properties) {
                Assert-Ordinary $property.FullName property
                Test-Attributes $property property
            }
            foreach ($event in $type.Events) {
                Assert-Ordinary $event.FullName event
                Test-Attributes $event event
            }
            foreach ($method in $type.Methods) {
                $methods++
                Assert-Ordinary $method.FullName method
                Test-Attributes $method method
                foreach ($parameter in $method.Parameters) {
                    Assert-Ordinary $parameter.Constant parameterDefault
                    Test-Attributes $parameter parameter
                }
                if (!$method.HasBody) { continue }
                foreach ($instruction in $method.Body.Instructions) {
                    if ($null -eq $instruction.Operand) { continue }
                    if ($instruction.Operand -is [string]) {
                        Assert-Ordinary $instruction.Operand "literal:$($method.FullName)"
                    } elseif ($instruction.Operand -is [DseCecil.MemberReference] -or $instruction.Operand -is [DseCecil.CallSite]) {
                        Assert-Ordinary $instruction.Operand "operand:$($method.FullName)"
                    }
                }
            }
        }
    }
    if ($methods -le 0 -or (Get-FileHash -LiteralPath $Dll).Hash -cne $dllHash) { throw 'SIA_RELEASE_IL_INCOMPLETE empty or changed assembly' }
    [ordered]@{
        schema=1; dllSha256=$dllHash; version=$Version; assemblyVersion=$AssemblyVersion; methods=$methods; selfTestHits=0
    } | ConvertTo-Json | Set-Content -LiteralPath $Report -Encoding utf8
    "SIA_RELEASE_IL PASS version=$Version methods=$methods selfTestHits=0 dllSha256=$dllHash"
} finally {
    $assembly.Dispose()
}
