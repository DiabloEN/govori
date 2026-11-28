param(
    [string] $Package = (Join-Path $PSScriptRoot 'dist\portable'),
    [string] $OutputDir = (Join-Path $PSScriptRoot 'dist'),
    [string] $Compiler = 'ISCC.exe'
)
$ErrorActionPreference = 'Stop'
$Package = (Resolve-Path -LiteralPath $Package).Path
$exe = Get-Item -LiteralPath (Join-Path $Package 'Govori.exe')
foreach ($item in @('runtime\python.exe', 'README.md', 'LICENSE', 'Govori-logo.svg', 'assets\download-windows.svg', 'assets\download-portable.svg', 'assets\govori-screen.png')) {
    if (!(Test-Path -LiteralPath (Join-Path $Package $item) -PathType Leaf)) { throw "Missing package file: $item" }
}
$version = [Version]$exe.VersionInfo.FileVersion
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$OutputDir = (Resolve-Path -LiteralPath $OutputDir).Path
& $Compiler /Q "/DPackageRoot=$Package" "/DGovoriVersion=$($version.ToString(3))" "/O$OutputDir" (Join-Path $PSScriptRoot 'installer.iss')
if ($LASTEXITCODE -ne 0) { throw ('Installer compilation failed: ' + $LASTEXITCODE) }
