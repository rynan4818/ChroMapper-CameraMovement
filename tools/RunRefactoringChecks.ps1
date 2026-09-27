param(
    [Parameter(Mandatory=$true)][string]$ChroMapperDir,
    [Parameter(Mandatory=$true)][string]$UnityExe,
    [Parameter(Mandatory=$true)][string]$UnityProject,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$MSBuild,
    [string[]]$Tests=@('CommandCheckNative','BookmarkNative','InputNative','ScriptMapperInputs','ScriptMapperRuntime'),
    [string[]]$DeferredChecks=@(),
    [switch]$AllDeferred,
    [string]$FixtureBundle,
    [string]$PackageDll,
    [switch]$SkipBuild
)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$hostManaged=Join-Path $ChroMapperDir 'ChroMapper_Data/Managed'
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Use a new output directory.'}
$runner=Join-Path $UnityProject 'Assets/Editor/InputValidation.cs'
$expected=[IO.File]::ReadAllText((Join-Path $repo 'tests/InputNative/UnityRunner.cs.txt')).Replace("`r`n","`n")
if(!(Test-Path -LiteralPath $runner) -or [IO.File]::ReadAllText($runner).Replace("`r`n","`n") -ne $expected){
    throw 'Copy tests/InputNative/UnityRunner.cs.txt into the isolated project as Assets/Editor/InputValidation.cs.'
}
if(!$SkipBuild -and !$MSBuild){throw 'Specify the Visual Studio MSBuild.exe path.'}
$allowed=@('CommandCheckNative','BookmarkNative','InputNative','ScriptMapperInputs','ScriptMapperRuntime','PackageNative')
foreach($test in $Tests){if($allowed -notcontains $test){throw "Unknown test: $test"}}
if($Tests -contains 'PackageNative' -and (!$PackageDll -or !(Test-Path -LiteralPath $PackageDll))){throw 'PackageNative requires PackageDll.'}
if($AllDeferred){
    $DeferredChecks=@(
        'SplineDeferredChecks','SplineEditingLifecycleChecks','VrmLoadChecks','AssetModelLoadChecks',
        'ShaderResourceChecks','MovementRecordChecks','AvatarEventChecks','WindowChecks','MultiDisplayChecks',
        'OscChecks','PackageExportChecks','ControllerShutdownChecks','ModelCoordinatorChecks',
        'AssetBundleLifetimeChecks','BookmarkOverlayLifetimeChecks','SceneGeometryChecks',
        'SceneResourceScopeChecks','UiLifetimeChecks','PluginLifetimeChecks','HostStateLifetimeChecks','PeripheralLifetimeChecks'
    )
}
if($DeferredChecks -contains 'AssetBundleLifetimeChecks' -and (!$FixtureBundle -or !(Test-Path -LiteralPath $FixtureBundle))){throw 'AssetBundleLifetimeChecks requires FixtureBundle.'}
New-Item -ItemType Directory -Path $output|Out-Null
if($FixtureBundle){
    New-Item -ItemType Directory -Path (Join-Path $output 'fixtures-compatible')|Out-Null
    Copy-Item -LiteralPath $FixtureBundle -Destination (Join-Path $output 'fixtures-compatible/ownedmodels')
}
function Invoke-Build($command,$arguments,$name) {
    $log=Join-Path $output ($name+'.log')
    & $command @arguments *> $log
    if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $log -Tail 30;throw "$name failed"}
}
function Invoke-UnityCheck($test,$phase,$deferred='') {
    $result=Join-Path $output $phase
    New-Item -ItemType Directory -Force -Path $result|Out-Null
    $arguments=@('-batchmode','-force-d3d11','-projectPath',('"'+$UnityProject+'"'),
        '-executeMethod','InputValidation.Run','-cameraRepo',('"'+$repo+'"'),
        '-cameraHost',('"'+$hostManaged+'"'),'-cameraOutput',('"'+$result+'"'),
        '-cameraTest',$test,'-logFile',('"'+(Join-Path $result ($test+'-unity.log'))+'"'))
    if($test -in @('CommandCheckNative','ScriptMapperInputs','PackageNative')){$arguments+='-cameraEditMode'}
    if($deferred){$arguments+=@('-cameraDeferredType',$deferred)}
    if($test -eq 'PackageNative'){$arguments+=@('-cameraPackage',('"'+[IO.Path]::GetFullPath($PackageDll)+'"'))}
    $process=Start-Process -FilePath $UnityExe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    $exitPath=Join-Path $result ("validation-$test/exit.txt")
    if(!(Test-Path -LiteralPath $exitPath)){throw "$test did not write an exit result; inspect its Unity log."}
    $exitCode=([IO.File]::ReadAllText($exitPath)).Trim()
    $console=[IO.File]::ReadAllText((Join-Path $result ("validation-$test/console.txt")))
    Write-Output $console.Trim()
    if($process.ExitCode -ne 0 -or $exitCode -ne '0' -or $console -notmatch 'PASS '){throw "$test failed ($phase)"}
}
Push-Location -LiteralPath $repo
try {
    if(!$SkipBuild){
        Invoke-Build $MSBuild @('ChroMapper-CameraMovement/ChroMapper-CameraMovement.csproj','-t:Rebuild','-p:Configuration=Release','-p:Platform=AnyCPU',("-p:ChroMapperDir=$ChroMapperDir"),'-p:DeployToChroMapper=false','-p:NuGetAudit=false','-nologo') 'build-legacy'
        Invoke-Build 'dotnet' @('build','build/Release.csproj','-c','Release','-t:Rebuild',("-p:ChroMapperDir=$ChroMapperDir"),'-p:DeployToChroMapper=false','-p:NuGetAudit=false') 'build-sdk'
    }
    $projects=@($Tests)
    if($DeferredChecks.Count){$projects+='InputNative'}
    foreach($test in $projects|Select-Object -Unique){
        Invoke-Build 'dotnet' @('build',"tests/$test/$test.csproj",'-c','Release',("-p:Host=$hostManaged"),'-p:DeployToChroMapper=false','-p:NuGetAudit=false') ("build-$test")
    }
    foreach($test in $Tests){
        if($test -eq 'ScriptMapperRuntime'){
            $result=Join-Path $output 'milestone/validation-ScriptMapperRuntime'
            New-Item -ItemType Directory -Force -Path $result|Out-Null
            & ./tests/ScriptMapperRuntime/bin/Release/net48/ScriptMapperRuntime.exe *> (Join-Path $result 'console.txt')
            $code=$LASTEXITCODE
            Set-Content (Join-Path $result 'exit.txt') $code
            Get-Content (Join-Path $result 'console.txt')
            if($code -ne 0){throw 'Runtime checks failed'}
        }else{Invoke-UnityCheck $test 'milestone'}
    }
    foreach($check in $DeferredChecks){Invoke-UnityCheck 'InputNative' $check $check}
}finally{Pop-Location}
