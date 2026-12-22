param(
    [string]$WebView2Version = '1.0.4402.50',
    [string]$SqliteVersion = '1.0.119'
)
# 下载 StudyMoon 宿主（C# / .NET Framework）编译所需的两套 NuGet 依赖到 <仓库根目录>\_deps
# 用法：powershell -ExecutionPolicy Bypass -File source\host\fetch-deps.ps1

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$depsDir = Join-Path $repoRoot '_deps'

function Get-NuGetPackage {
    param([string]$Id, [string]$Version, [string]$TargetDir)
    $lower = $Id.ToLowerInvariant()
    $url = "https://api.nuget.org/v3-flatcontainer/$lower/$Version/$lower.$Version.nupkg"
    $tmp = Join-Path $env:TEMP ("studymoon_" + $lower + "_" + [Guid]::NewGuid().ToString('N') + ".zip")
    Write-Host "下载 $Id $Version ..."
    try {
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
        if (Test-Path -LiteralPath $TargetDir) { Remove-Item -LiteralPath $TargetDir -Recurse -Force }
        Expand-Archive -LiteralPath $tmp -DestinationPath $TargetDir -Force
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
    }
}

New-Item -ItemType Directory -Force -Path $depsDir | Out-Null
Get-NuGetPackage -Id 'Microsoft.Web.WebView2' -Version $WebView2Version -TargetDir (Join-Path $depsDir 'wv2')
Get-NuGetPackage -Id 'Stub.System.Data.SQLite.Core.NetFramework' -Version $SqliteVersion -TargetDir (Join-Path $depsDir 'sqlite-stub')

# 校验关键文件是否齐全
$required = @(
    'wv2\lib\net462\Microsoft.Web.WebView2.Core.dll',
    'wv2\lib\net462\Microsoft.Web.WebView2.WinForms.dll',
    'wv2\runtimes\win-x64\native\WebView2Loader.dll',
    'sqlite-stub\lib\net46\System.Data.SQLite.dll',
    'sqlite-stub\build\net46\x64\SQLite.Interop.dll'
)
$missing = $required | Where-Object { -not (Test-Path -LiteralPath (Join-Path $depsDir $_)) }
if ($missing) { throw ("依赖文件不完整，缺少：" + ($missing -join ', ')) }
Write-Host "依赖已就绪：$depsDir"