param([string]$OutDir = "")
$ErrorActionPreference = 'Stop'
$hostDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Split-Path -Parent $hostDir
$projDir = Split-Path -Parent $sourceDir
$root = Split-Path -Parent $projDir
$deps = Join-Path $projDir '_deps'
if (!(Test-Path $deps)) { $deps = Join-Path $root '_deps' }
if (!(Test-Path $deps)) { $deps = 'E:\StudyMoon\project\_deps' }
if ([string]::IsNullOrWhiteSpace($OutDir)) { $dist = Join-Path $projDir 'dist' }
elseif ([System.IO.Path]::IsPathRooted($OutDir)) { $dist = $OutDir }
else { $dist = Join-Path $projDir $OutDir }
$webDist = Join-Path $sourceDir 'web\dist'
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
# V11.7.0：宿主源码使用 C# 6+ 语法（索引初始化器等），优先使用 Roslyn csc（Microsoft.Net.Compilers.Toolset，
# 已解压到 _deps\roslyn）；找不到时回退 Framework 自带 csc。
foreach ($rc in @((Join-Path $deps 'roslyn\extract\tasks\net472\csc.exe'), 'E:\StudyMoon\project\_deps\roslyn\extract\tasks\net472\csc.exe')) {
  if (Test-Path -LiteralPath $rc) { $csc = $rc; break }
}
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
if ((Split-Path -Parent ([IO.Path]::GetFullPath($svcStage))) -eq ([IO.Path]::GetFullPath($env:TEMP)).TrimEnd('\') -and (Split-Path -Leaf $svcStage) -match '^sm_svc_bundle_[0-9a-f]{32}$') {
  Remove-Item -LiteralPath $svcStage -Recurse -Force -ErrorAction SilentlyContinue
}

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

# 2a) V12.1.0：PaddleOCRSharp 6.2.0（Apache-2.0，支持 PP-OCRv4/V5/V6 中文 OCR）托管库 + 原生运行时 + 模型
$paddleDir = Join-Path $deps 'paddleocr'
$paddleManaged = Join-Path $paddleDir 'PaddleOCRSharp.dll'
$paddleJson = Join-Path $paddleDir 'Newtonsoft.Json.dll'
if (-not (Test-Path -LiteralPath $paddleManaged) -or -not (Test-Path -LiteralPath (Join-Path $paddleDir 'PaddleOCR.dll'))) {
    throw "PaddleOCR dependency is missing: $paddleDir（需要 PaddleOCRSharp.dll / PaddleOCR.dll / inference）"
}
Get-ChildItem -LiteralPath $paddleDir -Filter '*.dll' -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $dist -Force }
Get-ChildItem -LiteralPath $paddleDir -Filter '*.exe' -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $dist -Force }
$paddleInfSrc = Join-Path $paddleDir 'inference'
$paddleInfDst = Join-Path $dist 'inference'
New-Item -ItemType Directory -Force -Path $paddleInfDst | Out-Null
# V12.1.0：优先打包 PP-OCRv6 medium 高精度 det/rec；库自带 v6 small 作为兼容兜底；v4 mobile 为最后回退；cls 仍用移动端方向分类器。
# 宿主 PaddleOcr.cs 解析顺序：medium → small → v4 server → v4 mobile，任一目录模型文件完整即采用。
$modelSets = @(
    @{ name = 'PP-OCRv6_medium_det_infer'; required = $false },
    @{ name = 'PP-OCRv6_medium_rec_infer'; required = $false },
    @{ name = 'PP-OCRv6_small_det_infer'; required = $false },
    @{ name = 'PP-OCRv6_small_rec_infer'; required = $false },
    @{ name = 'ch_PP-OCRv4_det_server_infer'; required = $false },
    @{ name = 'ch_PP-OCRv4_rec_server_infer'; required = $false },
    @{ name = 'ch_PP-OCRv4_det_infer'; required = $false },
    @{ name = 'ch_PP-OCRv4_rec_infer'; required = $false },
    @{ name = 'ch_ppocr_mobile_v2.0_cls_infer'; required = $true }
)
foreach ($m in $modelSets) {
    $srcSub = Join-Path $paddleInfSrc $m.name
    if (-not (Test-Path -LiteralPath $srcSub)) {
        if ($m.required) { throw "PaddleOCR model folder missing: $srcSub" }
        continue
    }
    $dstSub = Join-Path $paddleInfDst $m.name
    New-Item -ItemType Directory -Force -Path $dstSub | Out-Null
    Copy-Item -Path (Join-Path $srcSub '*') -Destination $dstSub -Recurse -Force
}
Copy-Item -LiteralPath (Join-Path $paddleInfSrc 'ppocr_keys.txt') -Destination $paddleInfDst -Force

# 2b) 枚举内嵌图片资源：skins\<id>\*.png → skin_<id>_<file>；
#     frames\foxtail\*.png → fox_<横杠换下划线>.png；frames\jyn\*.png → jyn_<横杠换下划线>.png。
#     缺失目录 / 文件自动跳过，资源未就绪不阻塞宿主代码编译。
$resLines = New-Object System.Collections.Generic.List[string]
$skinsRoot = Join-Path $projDir 'source\resources\skins'
if (Test-Path -LiteralPath $skinsRoot) {
  Get-ChildItem -LiteralPath $skinsRoot -Directory | ForEach-Object {
    $skinDir = $_.Name
    Get-ChildItem -LiteralPath $_.FullName -Filter '*.png' -File | ForEach-Object {
      $resName = 'skin_' + $skinDir + '_' + $_.Name
      $resLines.Add('/resource:"' + $_.FullName + '",' + $resName)
    }
  }
}
$framesRoot = Join-Path $projDir 'source\resources\frames'
foreach ($group in @('foxtail', 'jyn')) {
  $groupDir = Join-Path $framesRoot $group
  if (Test-Path -LiteralPath $groupDir) {
    $prefix = $(if ($group -eq 'foxtail') { 'fox_' } else { 'jyn_' })
    Get-ChildItem -LiteralPath $groupDir -Filter '*.png' -File | ForEach-Object {
      $base = [IO.Path]::GetFileNameWithoutExtension($_.Name)
      $resName = $prefix + ($base -replace '-', '_') + '.png'
      $resLines.Add('/resource:"' + $_.FullName + '",' + $resName)
    }
  }
}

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
/resource:"$projDir\source\resources\whale\whale_front.png",whale_front.png
/resource:"$projDir\source\resources\whale\whale_side.png",whale_side.png
/resource:"$projDir\source\resources\whale\whale_back.png",whale_back.png
$($resLines -join "`r`n")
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
/r:"$paddleManaged"
/r:"$paddleJson"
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
PaddleOcr.cs
FormulaOcr.cs
FormulaNormalizer.cs
RecognitionPolicy.cs
EngineClient.cs
LocalEngineGateway.cs
HardwareProfile.cs
ServiceInstaller.cs
QuestionAnalyzer.cs
HandwritingRecognizer.cs
NoteSemantics.cs
Documents.cs
PetAutoHide.cs
PetAvatar.cs
PetDataProvider.cs
PetFocus.cs
PetGeometry.cs
PetGrowth.cs
PetBehavior.cs
PetLines.cs
PetPack.cs
PetPhysics.cs
PetPreferences.cs
PetRenderer.cs
PetWhaleRenderer.cs
LayeredSurface.cs
PetWhaleLines.cs
PetSpeechBubble.cs
PetFoodPanel.cs
PetTextPrompt.cs
PetSystemMonitor.cs
PetWhaleWeather.cs
PetStateMachine.cs
PetTimeline.cs
PetWindow.cs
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