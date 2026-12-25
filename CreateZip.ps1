# Builds Black Box and makes bin\Release\BlackBox.zip, to unpack into BepInEx\plugins. This is the file a release has.
#
# To release: set the version in BlackBox.csproj and src\Plugin.cs, commit, run this, and publish the zip in a GitHub
# release tagged with the version. Virtual Crew's zip has a released Black Box in it, named with the hash shown at the end
# in its CreateZip.ps1, so don't replace the zip of a release: make a new one.
$ErrorActionPreference = "Stop"
$project = "$PSScriptRoot\BlackBox.csproj"
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not (Select-String -Path "$PSScriptRoot\src\Plugin.cs" -SimpleMatch "Version = `"$version`"" -Quiet)) {
    throw "BlackBox.csproj says version $version, and src\Plugin.cs another."
}
dotnet build $project -c Release -v quiet -nologo
if ($LASTEXITCODE -ne 0) { throw "The build failed." }

$zip = "$PSScriptRoot\bin\Release\BlackBox.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Not Compress-Archive: it writes paths with backslashes, which not every program on Linux takes for folders.
$archive = [IO.Compression.ZipFile]::Open($zip, "Create")
try {
    $files = [ordered]@{ "BlackBox.dll" = "bin\Release\BlackBox.dll"; "LICENSE.txt" = "LICENSE"; "README.md" = "README.md" }
    foreach ($name in $files.Keys) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot $files[$name]), "BlackBox/$name")
    }
}
finally { $archive.Dispose() }
Write-Host "Created $zip"
Write-Host "Version $version, SHA256 $((Get-FileHash $zip -Algorithm SHA256).Hash)"
