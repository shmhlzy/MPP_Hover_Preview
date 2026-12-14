param(
    [switch]$Tests,
    [string]$SevenZipDirectory = (Join-Path $PSScriptRoot 'tools\7-Zip'),
    [string]$PrivateSearchDirectory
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

$release = Join-Path $PSScriptRoot 'release'
$stageBase = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'obj')
if ($stageBase.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw "The package staging directory '$($stageBase.FullName)' must be a real directory."
}
$stageRoot = $stageBase.FullName
$stage = (New-Item -ItemType Directory -Path (Join-Path $stageRoot ([IO.Path]::GetRandomFileName()))).FullName
try {
    $sevenZipStage = Join-Path $stage 'tools\7-Zip'
    $null = New-Item -ItemType Directory -Force -Path $sevenZipStage,$release
    Copy-Item -LiteralPath $sevenZipInputs -Destination $sevenZipStage
    $hashFile = Join-Path $PSScriptRoot 'assets\7zip-26.06.sha256'
    foreach ($line in (Get-Content -LiteralPath $hashFile)) {
        $hash, $name = $line -split '  ', 2
        $actual = (Get-FileHash -LiteralPath (Join-Path $sevenZipStage $name) -Algorithm SHA256).Hash
        if ($actual -ne $hash) { throw "7-Zip SHA-256 validation failed for '$name'." }
    }

    & (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $stage -Tests:$Tests -PrivateSearchDirectory $PrivateSearchDirectory | Out-Host
    foreach ($name in @('README.md','LICENSE','THIRD-PARTY-NOTICES.txt')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $stage
    }
    if ($PrivateSearchDirectory) {
        Copy-Item -LiteralPath (Join-Path $PrivateSearchDirectory 'README.md') -Destination (Join-Path $stage 'PRIVATE-README.md')
    }
    $version = [version](Get-Item -LiteralPath (Join-Path $stage 'SurfacePenPeek.exe')).VersionInfo.FileVersion
    $editionSuffix = if ($PrivateSearchDirectory) { '-Private' } else { '' }
    $output = Join-Path $release "SurfacePenPeek-$($version.ToString(3))${editionSuffix}-Windows-x64.zip"
    $temporaryZip = Join-Path $stage 'portable.zip'
    Compress-Archive -LiteralPath (Get-ChildItem -LiteralPath $stage).FullName -DestinationPath $temporaryZip
    Move-Item -LiteralPath $temporaryZip -Destination $output -Force
    Write-Output $output
} finally {
    $directory = Get-Item -LiteralPath $stage -ErrorAction SilentlyContinue
    if ($directory -and $directory.Parent.FullName -eq $stageRoot -and
        -not ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $directory.FullName -Recurse -Force
    }
}
