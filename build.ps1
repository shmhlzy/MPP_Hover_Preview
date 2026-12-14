param([switch]$Tests, [string]$OutputDirectory, [string]$PrivateSearchDirectory)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$preview = Join-Path $PSScriptRoot 'shared-preview'
$destination = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    elseif ($PrivateSearchDirectory) { Join-Path $PSScriptRoot 'release\Private' }
    else { Join-Path $PSScriptRoot 'release' }
$obj = Join-Path $PSScriptRoot 'obj'
$null = New-Item -ItemType Directory -Force -Path $destination,$obj

$sdkRoots = @()
if ($env:WindowsSdkDir) { $sdkRoots += $env:WindowsSdkDir }
if (${env:ProgramFiles(x86)}) { $sdkRoots += (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10') }
$windowsMetadata = foreach ($sdk in ($sdkRoots | Select-Object -Unique)) {
    $union = Join-Path $sdk 'UnionMetadata'
    $versions = Get-ChildItem -LiteralPath $union -Directory -ErrorAction SilentlyContinue |
        Where-Object Name -Match '^\d+\.\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending
    foreach ($version in $versions) {
        $file = Join-Path $version.FullName 'Windows.winmd'
        if (Test-Path -LiteralPath $file -PathType Leaf) { $file; break }
    }
}
$windowsMetadata = $windowsMetadata | Select-Object -First 1
if (!$windowsMetadata) { throw 'Windows SDK UnionMetadata/Windows.winmd is required.' }

$sources = @((Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File).FullName)
$sources += @((Get-ChildItem -LiteralPath (Join-Path $preview 'src') -Filter '*.cs' -File).FullName)
$defines = 'SURFACE_PEN_PEEK'
if ($PrivateSearchDirectory) {
    $defines += ',PRIVATE_SEARCH_PROGRAMS'
    $privateSource = Get-Item -LiteralPath (Join-Path $PrivateSearchDirectory 'CustomSearchPrograms.cs')
    $sources += $privateSource.FullName
}
$icon = Join-Path $PSScriptRoot 'assets\SurfacePenPeek.ico'
$compilerArgs = @('/nologo','/codepage:65001','/platform:x64',"/define:$defines",'/optimize+','/warn:4','/warnaserror+',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\app.manifest')), ('/r:' + $windowsMetadata),
    ('/resource:' + $icon + ',SurfacePenPeek.App.ico'),
    ('/resource:' + (Join-Path $PSScriptRoot 'assets\7zip-26.06.sha256') + ',SurfacePenPeek.7zip.sha256'))
foreach ($assembly in @('System.Windows.Forms','System.Drawing','System.Core','System.Xml','Microsoft.CSharp',
    'System.IO.Compression','System.Xaml','System.Runtime','System.Runtime.WindowsRuntime','System.Data')) {
    $compilerArgs += "/r:$assembly.dll"
}
foreach ($assembly in @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes')) {
    $compilerArgs += ('/r:' + (Join-Path $framework "WPF\$assembly.dll"))
}
$cadRuntime = @(& (Join-Path $PSScriptRoot 'restore-cad-runtime.ps1') -ObjectDirectory $obj)
$compilerArgs += @($cadRuntime | ForEach-Object { '/r:' + $_ })

$app = Join-Path $destination 'SurfacePenPeek.exe'
$appConfig = Join-Path $PSScriptRoot 'src\app.config'
& $compiler @compilerArgs '/target:winexe' '/main:SurfacePenPeek.Program' ('/win32icon:' + $icon) "/out:$app" @sources
if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek build failed.' }
Copy-Item -LiteralPath $appConfig -Destination "${app}.config" -Force
Copy-Item -LiteralPath $cadRuntime -Destination $destination -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CAD-DEPENDENCIES.txt') -Destination $destination -Force
if ($Tests) {
    $checkOutput = if ($PrivateSearchDirectory) { Join-Path $obj 'private' } else { $obj }
    $null = New-Item -ItemType Directory -Force -Path $checkOutput
    $checks = Join-Path $checkOutput 'SurfacePenPeek.Checks.exe'
    $checkSources = @((Join-Path $PSScriptRoot 'tests\Checks.cs'))
    $checkSources += @((Get-ChildItem -LiteralPath (Join-Path $preview 'tests') -Filter '*.cs' -File).FullName)
    if ($PrivateSearchDirectory) {
        $checkSources += (Get-Item -LiteralPath (Join-Path $PrivateSearchDirectory 'CustomSearchProgramChecks.cs')).FullName
    }
    & $compiler @compilerArgs '/target:exe' '/main:SurfacePenPeek.Checks' "/out:$checks" @sources @checkSources
    if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek checks could not be compiled.' }
    Copy-Item -LiteralPath $appConfig -Destination "${checks}.config" -Force
    Copy-Item -LiteralPath $cadRuntime -Destination $checkOutput -Force
    & $checks
    if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek checks failed.' }
}
Write-Output $app
