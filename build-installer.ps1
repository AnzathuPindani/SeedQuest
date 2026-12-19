# Builds the SeedQuest downloads for the website:
#   dist\SeedQuest-<version>-win-x64.msi  (per-user installer, no admin needed)
#   dist\SeedQuest-<version>-win-x64.zip  (portable: unzip and run SeedQuest.exe)
# Usage: powershell -ExecutionPolicy Bypass -File build-installer.ps1
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

[xml]$project = Get-Content 'src\StreakUp.App\StreakUp.App.csproj'
$version = ($project.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$publish = Join-Path $PSScriptRoot 'dist\publish\SeedQuest'
$name = "SeedQuest-$version-win-x64"

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish src\StreakUp.App -c Release -r win-x64 -p:Platform=x64 --self-contained true -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$zip = "dist\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$publish\*" -DestinationPath $zip -CompressionLevel Optimal

dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw 'Could not restore the WiX tool.' }
dotnet wix build installer\SeedQuest.wxs -arch x64 -d "Version=$version" -d "PublishDir=$publish" -o "dist\$name.msi"
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Remove-Item "dist\$name.wixpdb" -ErrorAction SilentlyContinue

Get-Item "dist\$name.msi", $zip | ForEach-Object { '{0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB) }
