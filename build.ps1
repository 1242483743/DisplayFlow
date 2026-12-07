param([string]$OutputPath, [switch]$UiChecks)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$compiler = Join-Path $framework 'csc.exe'
$output = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } elseif ($UiChecks) {
    Join-Path $root 'obj\DisplayFlow.UiChecks.exe'
} else { Join-Path $root 'dist\DisplayFlow.exe' }
New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
$icon = Join-Path $root 'assets\DisplayFlow.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'assets\make-icon.ps1') }
$references = @('WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
    'WPF\WindowsBase.dll', 'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll', 'System.Xaml.dll', 'System.Management.dll',
    'System.Runtime.Serialization.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
$entry = 'DisplayFlow.Program'
$target = '/target:winexe'
if ($UiChecks) {
    $sources += Join-Path $root 'verification\UiChecks.cs'
    $entry = 'DisplayFlow.UiChecks'
    $target = '/target:exe'
}
$arguments = @('/nologo', $target, '/platform:anycpu', '/optimize+', '/codepage:65001',
    '/warn:4', "/main:$entry", "/out:$output", "/win32icon:$icon",
    ('/win32manifest:' + (Join-Path $root 'assets\app.manifest')),
    ('/resource:' + (Join-Path $root 'assets\Controls.xaml') + ',DisplayFlow.Controls.xaml'))
& $compiler @arguments @references @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-Item -LiteralPath $output | Select-Object FullName, Length
