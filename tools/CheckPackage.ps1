param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [Parameter(Mandatory=$true)][string]$CecilPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$BaselineAssembly
)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Add-Type -Path $CecilPath
function Read-Assembly($path) { [Mono.Cecil.AssemblyDefinition]::ReadAssembly([IO.Path]::GetFullPath($path)) }
function Get-Types($assembly) {
    $queue=[Collections.Generic.Queue[object]]::new()
    foreach($type in $assembly.MainModule.Types){$queue.Enqueue($type)}
    while($queue.Count) {
        $type=$queue.Dequeue()
        foreach($nested in $type.NestedTypes){$queue.Enqueue($nested)}
        $type
    }
}
function Get-Api($assembly) {
    foreach($type in Get-Types $assembly) {
        $visible=$type.IsPublic -or $type.IsNestedPublic -or $type.IsNestedFamily -or $type.IsNestedFamilyOrAssembly
        for($parent=$type.DeclaringType; $visible -and $null -ne $parent; $parent=$parent.DeclaringType) {
            $visible=$parent.IsPublic -or $parent.IsNestedPublic -or $parent.IsNestedFamily -or $parent.IsNestedFamilyOrAssembly
        }
        if(!$visible){continue}
        "type $($type.FullName) base=$($type.BaseType.FullName)"
        foreach($method in $type.Methods) {
            if($method.IsPublic -or $method.IsFamily -or $method.IsFamilyOrAssembly) {
                "method $($method.FullName) static=$($method.IsStatic)"
            }
        }
        foreach($field in $type.Fields) {
            if($field.IsPublic -or $field.IsFamily -or $field.IsFamilyOrAssembly) {
                "field $($field.FullName) static=$($field.IsStatic) literal=$($field.IsLiteral) value=$($field.Constant)"
            }
        }
    }
}
function Hash-Bytes($bytes) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try {[BitConverter]::ToString($sha.ComputeHash([byte[]]$bytes)).Replace('-','')}finally{$sha.Dispose()}
}
$assemblies=[Collections.Generic.List[object]]::new()
try {
    $sdk=Read-Assembly (Join-Path $repo 'build/bin/Release/net48/ChroMapper-CameraMovement.dll');$assemblies.Add($sdk)
    $legacy=Read-Assembly (Join-Path $repo 'ChroMapper-CameraMovement/bin/Release/ChroMapper-CameraMovement.dll');$assemblies.Add($legacy)
    $mergedPath=Join-Path $PackageDirectory 'Plugins/ChroMapper-CameraMovement.dll'
    $merged=Read-Assembly $mergedPath;$assemblies.Add($merged)
    $sdkApi=@(Get-Api $sdk|Sort-Object);$legacyApi=@(Get-Api $legacy|Sort-Object);$mergedApi=@(Get-Api $merged)
    if(Compare-Object $sdkApi $legacyApi){throw 'Legacy/SDK public signature difference'}
    if(@($sdkApi|Where-Object {$mergedApi -cnotcontains $_}).Count){throw 'Package lost product public signatures'}
    $baselineCount=$null
    if($BaselineAssembly) {
        $baseline=Read-Assembly $BaselineAssembly;$assemblies.Add($baseline)
        $oldApi=@(Get-Api $baseline);$baselineCount=$oldApi.Count
        $missing=@($oldApi|Where-Object {$sdkApi -cnotcontains $_})
        if($missing.Count){$missing|Write-Output;throw 'Product lost baseline public signatures'}
    }
    if(Compare-Object @($sdk.MainModule.AssemblyReferences.FullName|Sort-Object) @($legacy.MainModule.AssemblyReferences.FullName|Sort-Object)){throw 'Legacy/SDK reference difference'}
    foreach($assembly in @($legacy,$merged)) {
        if($assembly.Name.FullName -ne $sdk.Name.FullName){throw 'Assembly identity difference'}
    }
    $resources=@()
    foreach($file in Get-ChildItem (Join-Path $repo 'ChroMapper-CameraMovement/Resources') -File) {
        $name='ChroMapper_CameraMovement.Resources.'+$file.Name
        $hash=(Get-FileHash -LiteralPath $file.FullName).Hash
        foreach($assembly in @($sdk,$legacy,$merged)) {
            $resource=@($assembly.MainModule.Resources|Where-Object Name -ceq $name)
            if($resource.Count -ne 1 -or (Hash-Bytes $resource[0].GetResourceData()) -ne $hash){throw "Resource mismatch $name"}
        }
        $resources += [PSCustomObject]@{Name=$name;SHA256=$hash}
    }
    if($sdk.MainModule.Resources.Count -ne $resources.Count -or $legacy.MainModule.Resources.Count -ne $resources.Count){throw 'Unexpected product resource'}
    $core=Read-Assembly (Join-Path $repo 'build/bin/Release/net48/ScriptMapper.Core.dll');$assemblies.Add($core)
    $mergedTypes=@((Get-Types $merged).FullName)
    $dependencies=@($core)
    foreach($file in Get-ChildItem (Join-Path $repo 'ChroMapper-CameraMovement/DLL') -Filter *.dll) {
        $dependency=Read-Assembly $file.FullName;$assemblies.Add($dependency);$dependencies += $dependency
    }
    foreach($dependency in $dependencies) {
        if($merged.MainModule.AssemblyReferences.Name -contains $dependency.Name.Name){throw "Dependency left external: $($dependency.Name.Name)"}
        foreach($type in Get-Types $dependency | Where-Object {$_.FullName -notmatch '(^|/)<'}){
            if($mergedTypes -cnotcontains $type.FullName){throw "Merged type missing: $($type.FullName)"}
        }
    }
    $coreResource=$core.MainModule.Resources|Where-Object Name -ceq 'ScriptMapper.Core.Resources.shake_data.json'
    $mergedCore=$merged.MainModule.Resources|Where-Object Name -ceq $coreResource.Name
    if((Hash-Bytes $coreResource.GetResourceData()) -ne (Hash-Bytes $mergedCore.GetResourceData())){throw 'Core resource mismatch'}
    $expectedResources=@($resources.Name)+@($coreResource.Name,'ILRepack.List')
    if(Compare-Object ($expectedResources|Sort-Object) @($merged.MainModule.Resources.Name|Sort-Object)){throw 'Unexpected merged resources'}
    if(@($merged.MainModule.AssemblyReferences|Group-Object Name|Where-Object Count -gt 1).Count){throw 'Duplicate assembly references'}
    New-Item -ItemType Directory -Force -Path $OutputDirectory|Out-Null
    [ordered]@{
        Assembly=$merged.Name.FullName;PackageSHA256=(Get-FileHash -LiteralPath $mergedPath).Hash
        BaselinePublicSignatures=$baselineCount;PublicSignatures=$sdkApi.Count;MissingPublicSignatures=0
        LegacySdkReferencesEqual=$true;ProductResources=$resources;MergedResourceNames=$expectedResources
        MergedDependencies=@($dependencies.Name.Name);MergedTypes=$mergedTypes.Count
        Boundary='Metadata signatures, type presence and bytes only; run PackageNative separately for native loader verification.'
    }|ConvertTo-Json -Depth 6|Set-Content (Join-Path $OutputDirectory 'metadata.json') -Encoding utf8
    "PASS package metadata; public signatures=$($sdkApi.Count); baseline=$baselineCount; merged types=$($mergedTypes.Count)"
} finally {
    foreach($assembly in $assemblies){$assembly.Dispose()}
}
