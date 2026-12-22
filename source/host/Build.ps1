param([string]$OutDir = "")
$ErrorActionPreference = 'Stop'
$hostDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Split-Path -Parent $hostDir
$projDir = Split-Path -Parent $sourceDir
$root = Split-Path -Parent $projDir
$deps = Join-Path $projDir '_deps'
if (-not (Test-Path -LiteralPath $deps)) { $deps = Join-Path $root '_deps' }
if ([string]::IsNullOrWhiteSpace($OutDir)) { $dist = Join-Path $projDir 'dist' }
elseif ([System.IO.Path]::IsPathRooted($OutDir)) { $dist = $OutDir }
else { $dist = Join-Path $projDir $OutDir }
$webDist = Join-Path $sourceDir 'web\dist'
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$md = Join-Path $env:windir 'System32\WinMetadata'

if (-not (Test-Path (Join-Path $webDist 'index.html'))) { throw 'Frontend dist is missing: run npm run build in source\web first' }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# 1) bundle web build into web.zip
$zip = Join-Path $hostDir 'web_bundle.zip'
if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($webDist, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# 1b) bundle external service scripts into services.zip（只打包脚本与依赖清单，模型/运行时会按搭配自动下载）
$svcSrc = Join-Path $sourceDir 'services'
$svcZip = Join-Path $hostDir 'services_bundle.zip'
if (Test-Path $svcZip) { Remove-Item -LiteralPath $svcZip -Force }
$svcStage = Join-Path $env:TEMP ('sm_svc_bundle_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $svcStage | Out-Null
foreach ($pat in @('studymoon_engine_service.py','service_installer.py','download_models.py','setup_service.py','requirements*.txt')) {
  Get-ChildItem -LiteralPath $svcSrc -Filter $pat -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $svcStage $_.Name) -Force }
}
if (-not (Test-Path (Join-Path $svcStage 'studymoon_engine_service.py')) -or -not (Test-Path (Join-Path $svcStage 'service_installer.py'))) { throw 'Service scripts are missing in source\services' }
[System.IO.Compression.ZipFile]::CreateFromDirectory($svcStage, $svcZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item -LiteralPath $svcStage -Recurse -Force -ErrorAction SilentlyContinue

# 2) copy runtime dependencies
$wv2Core = Join-Path $deps 'wv2\lib\net462\Microsoft.Web.WebView2.Core.dll'
$wv2Forms = Join-Path $deps 'wv2\lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$wv2Loader = Join-Path $deps 'wv2\runtimes\win-x64\native\WebView2Loader.dll'
$sqliteLib = Join-Path $deps 'sqlite-stub\lib\net46\System.Data.SQLite.dll'
$sqliteNative = Join-Path $deps 'sqlite-stub\build\net46\x64\SQLite.Interop.dll'
foreach ($f in @($wv2Core, $wv2Forms, $wv2Loader, $sqliteLib)) { Copy-Item -LiteralPath $f -Destination $dist -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $dist 'x64') | Out-Null
Copy-Item -LiteralPath $sqliteNative -Destination (Join-Path $dist 'x64\SQLite.Interop.dll') -Force
Copy-Item -LiteralPath $sqliteNative -Destination (Join-Path $dist 'SQLite.Interop.dll') -Force

# 3) response file
$rsp = @"
/nologo
/codepage:65001
/optimize+
/target:winexe
/platform:x64
/out:"$dist\StudyMoon_v9.exe"
/win32icon:"$projDir\source\resources\Moon.ico"
/win32manifest:"$hostDir\app.manifest"
/resource:"$zip",web.zip
/resource:"$svcZip",services.zip
/resource:"$projDir\source\resources\Moon.png",Moon.png
/r:"$fx\System.dll"
/r:"$fx\System.Core.dll"
/r:"$fx\System.Drawing.dll"
/r:"$fx\System.Windows.Forms.dll"
/r:"$fx\System.Data.dll"
/r:"$fx\System.Security.dll"
/r:"$fx\System.IO.Compression.dll"
/r:"$fx\System.IO.Compression.FileSystem.dll"
/r:"$fx\System.Runtime.dll"
/r:"$fx\System.Runtime.WindowsRuntime.dll"
/r:"$fx\System.Runtime.InteropServices.WindowsRuntime.dll"
/r:"$fx\System.Numerics.dll"
/r:"$fx\System.Numerics.Vectors.dll"
/r:"$fx\WPF\UIAutomationClient.dll"
/r:"$fx\WPF\UIAutomationTypes.dll"
/r:"$fx\WPF\WindowsBase.dll"
/lib:"$md"
/r:Windows.Foundation.winmd
/r:Windows.Media.winmd
/r:Windows.Graphics.winmd
/r:Windows.Devices.winmd
/r:Windows.Storage.winmd
/r:Windows.System.winmd
/r:Windows.Globalization.winmd
/r:Windows.UI.winmd
/r:"$wv2Core"
/r:"$wv2Forms"
/r:"$sqliteLib"
Store.cs
BackgroundTasks.cs
SearchRank.cs
Security.cs
AssemblyInfo.cs
ChemExpr.cs
ModelFusion.cs
BehaviorModel.cs
StudyStats.cs
StudyClassifier.cs
BrowserUrlReader.cs
StudyDetector.cs
AiBridge.cs
Snip.cs
WebCore.cs
Forms.cs
App.cs
MiniJson.cs
Ocr.cs
RecognitionPolicy.cs
EngineClient.cs
LocalEngineGateway.cs
HardwareProfile.cs
ServiceInstaller.cs
QuestionAnalyzer.cs
HandwritingRecognizer.cs
NoteSemantics.cs
Documents.cs
"@
$rspPath = Join-Path $hostDir 'build.rsp'
[System.IO.File]::WriteAllText($rspPath, $rsp, (New-Object System.Text.UTF8Encoding($false)))

Push-Location $hostDir
try {
    & $csc "@$rspPath"
    if ($LASTEXITCODE -ne 0) { throw "csc build failed (exit $LASTEXITCODE)" }
} finally { Pop-Location }
if (-not (Test-Path (Join-Path $dist 'StudyMoon_v9.exe'))) { throw 'StudyMoon_v9.exe was not produced' }
$info = Get-Item (Join-Path $dist 'StudyMoon_v9.exe')
Write-Host ("BUILD OK  {0}  {1:N0} bytes" -f $info.FullName, $info.Length)