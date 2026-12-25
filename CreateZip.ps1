# Builds Black Box and makes bin\Release\BlackBox.zip, to unpack into BepInEx\plugins.
$ErrorActionPreference = "Stop"
dotnet build "$PSScriptRoot\BlackBox.csproj" -c Release -v quiet -nologo
if ($LASTEXITCODE -ne 0) { throw "The build failed." }

$staging = Join-Path $PSScriptRoot "obj\zip"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Path "$staging\BlackBox" | Out-Null
Copy-Item "$PSScriptRoot\bin\Release\BlackBox.dll" "$staging\BlackBox\"
Copy-Item "$PSScriptRoot\LICENSE" "$staging\BlackBox\LICENSE.txt"

$zip = "$PSScriptRoot\bin\Release\BlackBox.zip"
Compress-Archive -Path "$staging\BlackBox" -DestinationPath $zip -Force
Write-Host "Created $zip"
