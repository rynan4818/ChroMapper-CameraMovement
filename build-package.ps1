param(
    [Parameter(Mandatory=$true)][string]$ChroMapperDir,
    [string]$ScriptMapperCoreProject = (Join-Path $PSScriptRoot '../ScriptMapperCSharp/ScriptMapper.Core/ScriptMapper.Core.csproj'),
    [string]$PackageDirectory = (Join-Path $PSScriptRoot ('artifacts/package-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))),
    [switch]$NoDeploy
)
$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath($PackageDirectory)
if (Test-Path -LiteralPath $packageRoot) { throw 'Use a new PackageDirectory to avoid mixing old package files.' }
if (Test-Path -LiteralPath ($packageRoot + '.zip')) { throw 'The package ZIP already exists.' }
$project = Join-Path $PSScriptRoot 'build/Release.csproj'
$deploy = if ($NoDeploy) { 'false' } else { 'true' }
$properties = @(
    "-p:PackageDirectory=$packageRoot",
    "-p:ChroMapperDir=$ChroMapperDir",
    "-p:ScriptMapperCoreProject=$ScriptMapperCoreProject",
    "-p:DeployToChroMapper=$deploy",
    '-p:NuGetAudit=false'
)
dotnet build $project -c Release -t:Rebuild @properties
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet msbuild $project -t:Package -p:Configuration=Release @properties
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }
$binary = Join-Path $packageRoot 'Plugins/ChroMapper-CameraMovement.dll'
Get-FileHash -LiteralPath $binary -Algorithm SHA256 | Format-List
Compress-Archive -Path (Join-Path $packageRoot '*') -DestinationPath ($packageRoot + '.zip')
Write-Output "Package: $packageRoot.zip"
if ($NoDeploy) { Write-Output 'DLL deployment skipped (-NoDeploy).' }
else { Write-Output 'DLL copied to ChroMapper Plugins.' }
