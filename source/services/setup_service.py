#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""StudyMoon V10.6-M 外部引擎服务安装助手（Windows / Linux / macOS 通用）。

示例：
  python setup_service.py                      # 核心：创建 .venv + 安装真实 OCR（RapidOCR ONNX）
  python setup_service.py --profile embed      # 追加语义向量（BGE，可选下载模型）
  python setup_service.py --profile full       # 全部依赖 + BGE/TrOCR 模型
  python setup_service.py --profile paddle     # 使用 PaddleOCR 作为 OCR 后端
  python setup_service.py --no-venv --profile core   # 直接安装到当前 Python 环境

说明：
  - 默认在脚本目录创建 .venv，不改动系统 Python；重复执行会复用已有 .venv。
  - --mirror 可指定 pip 镜像（如 https://pypi.tuna.tsinghua.edu.cn/simple）；
    --hf-mirror 可指定模型镜像（如 https://hf-mirror.com）。
  - 不传 --skip-models 时，embed 会下载 bge-small-zh-v1.5，handwriting 会下载 TrOCR。
"""
import argparse
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROFILES = {
    "core": ["requirements.txt"],
    "embed": ["requirements-embed.txt"],
    "formula": ["requirements-formula.txt"],
    "handwriting": ["requirements-handwriting.txt"],
    "paddle": ["requirements-paddle.txt"],
    "full": ["requirements-full.txt"],
}
MODELS_FOR = {"embed": ["embed"], "handwriting": ["trocr"], "full": ["embed", "trocr"]}
CHECKS = {
    "core": ["PIL", "numpy", "onnxruntime", "rapidocr_onnxruntime"],
    "embed": ["sentence_transformers"],
    "formula": ["pix2tex"],
    "handwriting": ["torch", "transformers"],
    "paddle": ["paddleocr", "paddle"],
    "full": ["PIL", "rapidocr_onnxruntime", "sentence_transformers", "pix2tex", "torch", "transformers"],
}


def run(cmd, env=None):
    print("$ " + " ".join(cmd), flush=True)
    return subprocess.call(cmd, cwd=HERE, env=env)


def venv_python(venv_dir):
    if os.name == "nt":
        return os.path.join(venv_dir, "Scripts", "python.exe")
    return os.path.join(venv_dir, "bin", "python")


def main():
    ap = argparse.ArgumentParser(description="StudyMoon 外部引擎服务安装助手")
    ap.add_argument("--profile", default="core", choices=sorted(PROFILES.keys()), help="安装档位，默认 core（真实 OCR，轻量）")
    ap.add_argument("--venv", default=os.path.join(HERE, ".venv"), help="虚拟环境目录，默认同目录 .venv")
    ap.add_argument("--no-venv", action="store_true", help="不使用虚拟环境，直接安装到当前 Python")
    ap.add_argument("--mirror", default="", help="pip 镜像地址，例如 https://pypi.tuna.tsinghua.edu.cn/simple")
    ap.add_argument("--hf-mirror", default="", help="Hugging Face 镜像地址，例如 https://hf-mirror.com")
    ap.add_argument("--skip-models", action="store_true", help="不下载 BGE / TrOCR 模型权重")
    ap.add_argument("--check", action="store_true", help="只检查当前环境的依赖与模型，不安装")
    args = ap.parse_args()

    if args.no_venv:
        py = sys.executable
    else:
        py = venv_python(args.venv)
        if not os.path.isfile(py):
            print("创建虚拟环境：%s" % args.venv, flush=True)
            rc = subprocess.call([sys.executable, "-m", "venv", args.venv])
            if rc != 0:
                print("创建虚拟环境失败，请检查 Python 是否包含 venv 模块。", file=sys.stderr)
                return rc
        else:
            print("复用虚拟环境：%s" % args.venv, flush=True)

    if args.check:
        mods = CHECKS.get(args.profile, CHECKS["core"])
        code = "import importlib.util as u; mods=%r; print({m:(u.find_spec(m) is not None) for m in mods})" % mods
        return run([py, "-c", code])

    req_files = PROFILES[args.profile]
    pip_base = [py, "-m", "pip", "install"]
    if args.mirror:
        pip_base += ["-i", args.mirror]
    for rf in req_files:
        path = os.path.join(HERE, rf)
        rc = run(pip_base + ["-r", path])
        if rc != 0:
            print("依赖安装失败：%s\n可尝试加 --mirror https://pypi.tuna.tsinghua.edu.cn/simple 或检查网络。", file=sys.stderr)
            return rc

    models = MODELS_FOR.get(args.profile, [])
    if models and not args.skip_models:
        dl = [py, os.path.join(HERE, "download_models.py"), "--only", ",".join(models)]
        if args.hf_mirror:
            dl += ["--mirror", args.hf_mirror]
        rc = run(dl)
        if rc != 0:
            print("模型下载未完成（服务仍可启动，未就绪的端点会自动回退/提示）：rc=%d" % rc, flush=True)

    # 依赖自检
    mods = CHECKS.get(args.profile, CHECKS["core"])
    code = "import importlib.util as u; mods=%r; res={m:(u.find_spec(m) is not None) for m in mods}; print('依赖检查：', res); raise SystemExit(0 if all(res.values()) else 1)" % mods
    run([py, "-c", code])

    print("\n安装完成。启动服务：", flush=True)
    if os.name == "nt":
        print("  .\\.venv\\Scripts\\python.exe studymoon_engine_service.py --port 8767", flush=True)
        print("  或直接运行  .\\install_and_start.ps1", flush=True)
    else:
        print("  .venv/bin/python studymoon_engine_service.py --port 8767", flush=True)
    print("然后在 StudyMoon → 设置 → 模型内核 → 识别设置中心点「填入外部服务模板（8767）」并探活。", flush=True)
    if args.profile == "core":
        print("说明：core 档位提供真实 OCR（RapidOCR）与规则公式/版面/哈希向量；语义向量/公式图片/手写需 --profile embed|formula|handwriting 或 --profile full。", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
