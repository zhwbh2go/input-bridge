$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework C# 编译器。'
}

& (Join-Path $projectRoot 'build.ps1')

$buildRoot = Join-Path $projectRoot 'build'
$stage = Join-Path $buildRoot 'bundle'
$bundleZip = Join-Path $buildRoot 'inputbridge-bundle.zip'
$distDir = Join-Path $projectRoot 'dist'
$setupExe = Join-Path $distDir 'InputBridge-Setup.exe'

New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

if (Test-Path -LiteralPath $stage) {
    [IO.Directory]::Delete((Resolve-Path -LiteralPath $stage).Path, $true)
}
New-Item -ItemType Directory -Path $stage -Force | Out-Null

Copy-Item -LiteralPath (Join-Path $distDir 'InputBridge.exe') -Destination (Join-Path $stage 'InputBridge.exe') -Force
$interceptionDir = Join-Path $projectRoot 'vendor\interception\Interception'
$interceptionDll = Join-Path $interceptionDir 'library\x64\interception.dll'
$interceptionInstaller = Join-Path $interceptionDir 'command line installer\install-interception.exe'
if (Test-Path -LiteralPath $interceptionDll) {
    Copy-Item -LiteralPath $interceptionDll -Destination (Join-Path $stage 'interception.dll') -Force
}
if (Test-Path -LiteralPath $interceptionInstaller) {
    Copy-Item -LiteralPath $interceptionInstaller -Destination (Join-Path $stage 'install-interception.exe') -Force
}
if (Test-Path -LiteralPath (Join-Path $interceptionDir 'licenses\non-commercial-usage\LGPL 3.0.txt')) {
    Copy-Item -LiteralPath (Join-Path $interceptionDir 'licenses\non-commercial-usage\LGPL 3.0.txt') -Destination (Join-Path $stage 'Interception-LGPL.txt') -Force
}
if (Test-Path -LiteralPath (Join-Path $projectRoot 'README.md')) {
    Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination (Join-Path $stage '使用说明.md') -Force
}

$uninstallerExe = Join-Path $stage 'Uninstall.exe'
$uninstallerArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    "/win32icon:$(Join-Path $projectRoot 'assets\app.ico')",
    "/out:$uninstallerExe",
    "/win32manifest:$(Join-Path $projectRoot 'installer\app.manifest')",
    '/reference:System.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    (Join-Path $projectRoot 'installer\InputBridgeUninstaller.cs')
)
& $csc @uninstallerArgs
if ($LASTEXITCODE -ne 0) {
    throw "卸载程序编译失败，退出码: $LASTEXITCODE"
}

if (Test-Path -LiteralPath $bundleZip) {
    [IO.File]::Delete($bundleZip)
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $bundleZip -CompressionLevel Optimal

$installerArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    "/win32icon:$(Join-Path $projectRoot 'assets\app.ico')",
    "/out:$setupExe",
    "/win32manifest:$(Join-Path $projectRoot 'installer\app.manifest')",
    "/resource:$bundleZip,inputbridge-bundle.zip",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll',
    '/reference:System.Windows.Forms.dll',
    (Join-Path $projectRoot 'installer\InputBridgeInstaller.cs')
)
& $csc @installerArgs
if ($LASTEXITCODE -ne 0) {
    throw "安装程序编译失败，退出码: $LASTEXITCODE"
}

Write-Host "安装包已生成: $setupExe"
