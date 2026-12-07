param([string]$WixPath = (Join-Path $PSScriptRoot 'obj\wix-3.14.1'))

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$stage = Join-Path $root 'obj\payload'
$app = Join-Path $stage 'DisplayFlow.exe'
$candle = Join-Path $WixPath 'candle.exe'
$light = Join-Path $WixPath 'light.exe'
$netFx = Join-Path $WixPath 'WixNetFxExtension.dll'
$ui = Join-Path $WixPath 'WixUIExtension.dll'
if (-not ((Test-Path $candle) -and (Test-Path $light))) {
    throw 'Provide -WixPath pointing to the extracted WiX Toolset 3.14.1 binaries.'
}

& (Join-Path $root 'build.ps1') -OutputPath $app
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$version = [version](Get-Item -LiteralPath $app).VersionInfo.FileVersion
$version = $version.ToString(3)
$source = Join-Path $root 'installer\DisplayFlow.wxs'
$icon = Join-Path $root 'assets\DisplayFlow.ico'
$object = Join-Path $stage 'DisplayFlow.wixobj'
$output = Join-Path $root "dist\DisplayFlow-Setup-$version.msi"
& $candle -nologo "-dAppVersion=$version" "-dAppExe=$app" "-dAppIcon=$icon" -out $object $source
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# ICE91 applies to packages that can switch to a machine-wide installation.
& $light -nologo -spdb -ext $netFx -ext $ui -cultures:zh-CN -sice:ICE91 -out $output $object
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Get-Item -LiteralPath $output | Select-Object FullName, Length
