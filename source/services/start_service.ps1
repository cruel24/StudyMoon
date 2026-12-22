# 启动 StudyMoon 外部识别引擎服务模板（Windows PowerShell）
# 首次使用推荐：python setup_service.py --profile core
# 完整依赖：     python setup_service.py --profile full
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$py = "python"
if (Test-Path ".venv\Scripts\python.exe") { $py = ".venv\Scripts\python.exe" }
$port = if ($env:SM_PORT) { $env:SM_PORT } else { "8767" }
& $py "studymoon_engine_service.py" --port $port @args
