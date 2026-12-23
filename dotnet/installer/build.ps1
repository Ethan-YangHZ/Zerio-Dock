[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../../artifacts'),
    [string]$Wix = 'wix',
    [string]$UiExtension = 'WixToolset.UI.wixext',
    [string]$UtilExtension = 'WixToolset.Util.wixext',
    [string]$NuGetConfig
)
$ErrorActionPreference = 'Stop'
$source = Split-Path $PSScriptRoot -Parent
$project = Join-Path $source 'src/CedroModernDock/CedroModernDock.csproj'
$version = ([xml](Get-Content -Raw $project)).Project.PropertyGroup.Version
$output = (New-Item -Force -ItemType Directory -Path $OutputDirectory).FullName
$payload = Join-Path $output ('publish-' + [guid]::NewGuid().ToString('N'))
$msi = Join-Path $output "ZerioDock-$version-x64.msi"
$extra = @()
if ($NuGetConfig) { $extra = @('--configfile', $NuGetConfig) }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false "-p:Version=$version" -p:IncludeSourceRevisionInInformationalVersion=false -o $payload --disable-build-servers -m:1 @extra
if ($LASTEXITCODE) { throw 'dotnet publish failed' }
Copy-Item -LiteralPath "$source/../LICENSE" -Destination "$payload/LICENSE.txt"
Push-Location $PSScriptRoot
try {
    & $Wix build Installer.wxs -arch x64 -ext $UiExtension -ext $UtilExtension -culture zh-CN -d "ProductVersion=$version" -d "PayloadDirectory=$payload" -o $msi
    if ($LASTEXITCODE) { throw 'WiX build failed' }
} finally {
    Pop-Location
}
Get-FileHash -Algorithm SHA256 -LiteralPath $msi

