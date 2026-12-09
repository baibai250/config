<#
.SYNOPSIS
    按 config.csproj 中的 <Version> 发布 AOI初始化配置工具（单文件 win-x64，框架依赖）。
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\publish.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'config.csproj'

[xml]$xml = Get-Content -LiteralPath $project
$version = ($xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).ToString().Trim()
$appName = ($xml.Project.PropertyGroup.AssemblyName | Where-Object { $_ } | Select-Object -First 1).ToString().Trim()
$outDir = Join-Path $root ("dist\{0}-{1}" -f $appName, $version)

Write-Host "==> 发布 $appName v$version" -ForegroundColor Cyan

if (Test-Path -LiteralPath $outDir) {
    Remove-Item -LiteralPath $outDir -Recurse -Force
}

dotnet publish $project -c $Configuration -r win-x64 --self-contained false -o $outDir --nologo
if ($LASTEXITCODE -ne 0) {
    throw "发布失败：$appName"
}

$exe = Join-Path $outDir "$appName.exe"
if (-not (Test-Path -LiteralPath $exe)) {
    throw "未找到产物：$exe"
}

$file = Get-Item -LiteralPath $exe
$size = [math]::Round($file.Length / 1MB, 1)
Write-Host "    产物路径: $exe" -ForegroundColor Green
Write-Host "    文件大小: $size MB · FileVersion $($file.VersionInfo.FileVersion)" -ForegroundColor Green
