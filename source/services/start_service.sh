#!/usr/bin/env bash
# 启动 StudyMoon 外部识别引擎服务模板（Linux / macOS）
set -e
cd "$(dirname "$0")"
PY=python3
if [ -x ".venv/bin/python" ]; then PY=".venv/bin/python"; fi
exec "$PY" studymoon_engine_service.py --port "${SM_PORT:-8767}" "$@"
