param(
    [switch]$Tests,
    [string]$SevenZipDirectory = (Join-Path $PSScriptRoot 'tools\7-Zip')
)

$ErrorActionPreference = 'Stop'

$sevenZipVersion = '26.06'
$sevenZipFiles = @('7z.exe', '7z.dll', 'License.txt', 'LGPL-2.1.txt', '7z2606-src.7z')
$sevenZipInputs = foreach ($name in $sevenZipFiles) {
    $path = Join-Path $SevenZipDirectory $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing '$path'. See the README for the portable package inputs."
    }
    $file = Get-Item -LiteralPath $path
    if ($file.Length -eq 0) { throw "Portable package input '$path' is empty." }
    if ($file.Extension -in '.exe', '.dll' -and $file.VersionInfo.FileVersion -ne $sevenZipVersion) {
        throw "Expected version $sevenZipVersion of 7-Zip at '$path'."
    }
    $file.FullName
}

$stage = Join-Path $PSScriptRoot ('obj\' + [IO.Path]::GetRandomFileName())
$release = Join-Path $PSScriptRoot 'release'
$sevenZipStage = Join-Path $stage 'tools\7-Zip'
$null = New-Item -ItemType Directory -Force -Path $sevenZipStage,$release
Copy-Item -LiteralPath $sevenZipInputs -Destination $sevenZipStage

& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $stage -Tests:$Tests | Out-Host
foreach ($name in @('README.md','LICENSE','THIRD-PARTY-NOTICES.txt')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $stage
}
$version = [version](Get-Item -LiteralPath (Join-Path $stage 'SurfacePenPeek.exe')).VersionInfo.FileVersion
$output = Join-Path $release "SurfacePenPeek-$($version.ToString(3))-Windows-x64.zip"
Compress-Archive -LiteralPath (Get-ChildItem -LiteralPath $stage).FullName -DestinationPath $output -Force
Write-Output $output
