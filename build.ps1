$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $projectRoot 'dist'
$exePath = Join-Path $distDir 'InputBridge.exe'
$agentExePath = Join-Path $distDir 'InputBridgeAgent.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework C# 编译器。'
}

$sources = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) {
    throw 'src 目录下没有 .cs 文件。'
}

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$arguments = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    "/win32icon:$(Join-Path $projectRoot 'assets\app.ico')",
    "/out:$exePath",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll'
) + $sources

& $csc @arguments
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

Copy-Item -LiteralPath $exePath -Destination $agentExePath -Force
Write-Host "编译完成: $exePath"
Write-Host "辅机端副本: $agentExePath"
