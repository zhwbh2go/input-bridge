$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$source = Join-Path $projectRoot 'spike\InputBridgeSpike.cs'
$distDir = Join-Path $projectRoot 'dist'
$exePath = Join-Path $distDir 'InputBridgeSpike.exe'
$agentExePath = Join-Path $distDir 'InputBridgeSpikeAgent.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework C# 编译器。'
}

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$arguments = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    "/out:$exePath",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    $source
)

& $csc @arguments
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

Copy-Item -LiteralPath $exePath -Destination $agentExePath -Force
Write-Host "编译完成: $exePath"
Write-Host "辅机端副本: $agentExePath"
