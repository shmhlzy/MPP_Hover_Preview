param([switch]$Tests, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$preview = Join-Path $PSScriptRoot 'shared-preview'
$destination = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $PSScriptRoot 'release' }
$null = New-Item -ItemType Directory -Force -Path $destination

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

$previewFiles = @(
    'Preview.cs', 'PreviewPreparation.cs', 'PreviewSession.cs', 'ShellSelection.cs', 'PreviewNative.cs',
    'PreviewWindowLayout.cs', 'WarmPeek.cs', 'ShellPreviewItem.cs', 'CommonPickerSelection.cs', 'PickerShellLocation.cs', 'RetainedPreviewMouseHook.cs',
    'PeekImageWindow.cs', 'PreviewCloseButtonStyle.cs', 'PeekImagePreviewer.cs', 'PeekImageAnchor.cs', 'PeekCachedThumbnail.cs',
    'PeekRawPreview.cs', 'PeekShellArtwork.cs', 'LocalPreviewView.cs', 'LocalPreviewContent.cs',
    'LocalPreviewOffice.cs', 'LocalPreviewPowerPoint.cs', 'PreviewPackageLimits.cs', 'PowerPointDrawing.cs', 'PowerPointDrawingPaint.cs',
    'PowerPointDrawingImage.cs', 'PowerPointDrawingText.cs', 'LocalPreviewPdf.cs', 'LocalPreviewRecycleBin.cs', 'LocalPreviewSevenZip.cs',
    'LocalPreviewIssue.cs', 'PreviewFileAvailability.cs', 'PreviewIssueEvidence.cs', 'LocalPreviewVisio.cs', 'LocalPreviewVisioDrawing.cs'
)
$sources = @((Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs').FullName)
$sources += @($previewFiles | ForEach-Object { Join-Path $preview "src\$_" })
$icon = Join-Path $PSScriptRoot 'assets\SurfacePenPeek.ico'
$compilerArgs = @('/nologo','/codepage:65001','/platform:x64','/define:SURFACE_PEN_PEEK','/optimize+','/warn:4','/warnaserror+',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\app.manifest')), ('/r:' + $windowsMetadata),
    ('/resource:' + $icon + ',SurfacePenPeek.App.ico'),
    ('/resource:' + (Join-Path $PSScriptRoot 'assets\7zip-26.06.sha256') + ',SurfacePenPeek.7zip.sha256'))
foreach ($assembly in @('System.Windows.Forms','System.Drawing','System.Core','System.Xml','Microsoft.CSharp',
    'System.IO.Compression','System.Xaml','System.Runtime','System.Runtime.WindowsRuntime')) {
    $compilerArgs += "/r:$assembly.dll"
}
foreach ($assembly in @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes')) {
    $compilerArgs += ('/r:' + (Join-Path $framework "WPF\$assembly.dll"))
}

$app = Join-Path $destination 'SurfacePenPeek.exe'
& $compiler @compilerArgs '/target:winexe' '/main:SurfacePenPeek.Program' ('/win32icon:' + $icon) "/out:$app" @sources
if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek build failed.' }
if ($Tests) {
    $obj = Join-Path $PSScriptRoot 'obj'
    $null = New-Item -ItemType Directory -Force -Path $obj
    $checks = Join-Path $obj 'SurfacePenPeek.Checks.exe'
    $checkSources = @((Join-Path $PSScriptRoot 'tests\Checks.cs'),
        (Join-Path $preview 'tests\CommonPickerSelectionChecks.cs'),
        (Join-Path $preview 'tests\PreviewLimitChecks.cs'),
        (Join-Path $preview 'tests\LocalPreviewChecks.cs'))
    & $compiler @compilerArgs '/target:exe' '/main:SurfacePenPeek.Checks' "/out:$checks" @sources @checkSources
    if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek checks could not be compiled.' }
    & $checks
    if ($LASTEXITCODE -ne 0) { throw 'Surface Pen Peek checks failed.' }
}
Write-Output $app
