param(
    [Parameter(Mandatory=$true)][string]$ChroMapperDir,
    [string]$ScriptMapperCoreProject = (Join-Path $PSScriptRoot '../ScriptMapperCSharp/ScriptMapper.Core/ScriptMapper.Core.csproj')
)
$ErrorActionPreference = 'Stop'
$packageRoot = Join-Path $PSScriptRoot ('artifacts/package-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$project = Join-Path $PSScriptRoot 'build/Release.csproj'
dotnet build $project -c Release "-p:PackageDirectory=$packageRoot" "-p:ChroMapperDir=$ChroMapperDir" "-p:ScriptMapperCoreProject=$ScriptMapperCoreProject" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
dotnet msbuild $project -t:Package -p:Configuration=Release "-p:ChroMapperDir=$ChroMapperDir" "-p:ScriptMapperCoreProject=$ScriptMapperCoreProject" "-p:PackageDirectory=$packageRoot" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }
$binary = Join-Path $packageRoot 'Plugins/ChroMapper-CameraMovement.dll'
Get-FileHash -LiteralPath $binary -Algorithm SHA256 | Format-List
Compress-Archive -LiteralPath (Join-Path $packageRoot 'Plugins') -DestinationPath ($packageRoot + '.zip')
Write-Output "Package: $packageRoot.zip (copied to ChroMapper Plugins)"
