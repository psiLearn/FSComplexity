$ErrorActionPreference = 'Stop'
$extensionRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $extensionRoot '..\Complexity\Complexity.fsproj'
$outputPath = Join-Path $extensionRoot 'server'

dotnet publish $projectPath --configuration Release --output $outputPath
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
