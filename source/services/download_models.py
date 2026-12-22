#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""下载外部识别服务所需的可选开源模型权重到 source/services/models/。

默认下载：
  - BAAI/bge-small-zh-v1.5      -> models/bge-small-zh-v1.5   （/embed）
  - microsoft/trocr-base-handwritten -> models/trocr-handwritten（/handwriting）
OCR 由 pip 包 rapidocr-onnxruntime 自带 ONNX 权重；公式可用 pix2tex 包（weights 随包/首次运行下载）。
国内网络可加 --mirror https://hf-mirror.com。模型较大，请确保磁盘与网络可用。
"""
import argparse
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
TARGETS = {
    "embed": ("BAAI/bge-small-zh-v1.5", "bge-small-zh-v1.5"),
    "trocr": ("microsoft/trocr-base-handwritten", "trocr-handwritten"),
}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="embed,trocr", help="逗号分隔：embed,trocr")
    ap.add_argument("--mirror", default="", help="例如 https://hf-mirror.com")
    ap.add_argument("--models-dir", default=os.path.join(HERE, "models"))
    args = ap.parse_args()
    if args.mirror:
        os.environ["HF_ENDPOINT"] = args.mirror.rstrip("/")
    try:
        from huggingface_hub import snapshot_download  # type: ignore
    except Exception as ex:  # noqa: BLE001
        print("请先安装依赖：python setup_service.py --profile embed / handwriting（缺少 huggingface_hub：%s）" % ex)
        return 2
    os.makedirs(args.models_dir, exist_ok=True)
    wanted = [x.strip() for x in args.only.split(",") if x.strip()]
    for key in wanted:
        if key not in TARGETS:
            print("跳过未知模型：%s（可选：%s）" % (key, ", ".join(TARGETS)))
            continue
        repo, folder = TARGETS[key]
        dest = os.path.join(args.models_dir, folder)
        print("下载 %s -> %s ..." % (repo, dest))
        snapshot_download(repo_id=repo, local_dir=dest)
        print("完成：%s" % dest)
    print("模型目录：%s" % args.models_dir)
    print("OCR(rapidocr-onnxruntime) 权重由 pip 包提供；公式 pix2tex 用 setup_service.py --profile formula 安装。")
    return 0


if __name__ == "__main__":
    sys.exit(main())
