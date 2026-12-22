#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""StudyMoon V10.8-M 本地大模型安装/拉取助手（Ollama / LM Studio）

用法：
  python setup_local_llm.py --list
  python setup_local_llm.py --profile balanced --check     # 只检查环境与模型缺失，不下载
  python setup_local_llm.py --profile balanced --pull      # 实际执行 ollama pull（需要已安装 Ollama）
  python setup_local_llm.py --profile full --pull          # 拉取 7B+14B+R1 14B+32B（约 43GB，按需）
  python setup_local_llm.py --model qwen2.5:7b --pull      # 指定单个模型
"""
import argparse, json, os, shutil, subprocess, sys, urllib.request

VERSION = "V10.8-M"
PROFILES = {
    "light": {"name": "轻量本地", "models": ["qwen2.5:7b"], "desc": "8GB 内存可用，截图整理与日常答疑"},
    "balanced": {"name": "均衡推荐", "models": ["qwen2.5:7b", "qwen2.5:14b"], "desc": "日常整理 7B，错题/长题用 14B"},
    "reasoning": {"name": "深度推理", "models": ["qwen2.5:7b", "deepseek-r1:14b"], "desc": "理科计算与错因分析用 R1 14B"},
    "full": {"name": "不妥协全量", "models": ["qwen2.5:7b", "qwen2.5:14b", "deepseek-r1:14b", "qwen2.5:32b"], "desc": "本地质量优先，体积约 43GB"},
    "lmstudio": {"name": "LM Studio", "models": ["qwen2.5-14b-instruct"], "desc": "在 LM Studio 内手动加载 GGUF，默认 http://127.0.0.1:1234"},
}

def http_get(url, timeout=2.0):
    try:
        with urllib.request.urlopen(url, timeout=timeout) as r:
            return json.loads(r.read().decode("utf-8", errors="ignore"))
    except Exception:
        return None

def installed_models():
    data = http_get("http://127.0.0.1:11434/api/tags")
    if not data:
        return None
    out = []
    for m in data.get("models", []) or []:
        name = m.get("name") or m.get("model") or ""
        if name:
            out.append(name)
    return out

def check(profile_key, extra_models):
    pm = PROFILES[profile_key]
    print(f"StudyMoon {VERSION} 本地大模型检查 · 方案：{pm['name']}（{pm['desc']}）")
    if profile_key == "lmstudio":
        data = http_get("http://127.0.0.1:1234/v1/models")
        print("  LM Studio 127.0.0.1:1234:", "已连接" if data else "未检测到（请在 LM Studio 中启动 Local Server 并加载模型）")
        return True
    exe = shutil.which("ollama") or (os.path.exists(os.path.expandvars(r"%LOCALAPPDATA%\Programs\Ollama\ollama.exe")))
    print("  Ollama 可执行文件:", exe or "未安装（Windows: winget install Ollama.Ollama；Linux/macOS: curl -fsSL https://ollama.com/install.sh | sh）")
    models = installed_models()
    print("  Ollama 服务 127.0.0.1:11434:", "已连接" if models is not None else "未启动（请先运行 ollama serve 或打开 Ollama 桌面端）")
    have = set((m or "").split(":")[0] for m in (models or []))
    need = list(pm["models"]) + list(extra_models or [])
    ok = True
    for m in need:
        base = m.split(":")[0]
        present = models is not None and (m in models or base in have)
        print(f"    - {m}: {'已安装' if present else '未安装'}")
        if not present: ok = False
    return ok and models is not None

def pull(profile_key, extra_models):
    pm = PROFILES[profile_key]
    if profile_key == "lmstudio":
        print("LM Studio 请在应用内搜索并下载 qwen2.5-14b-instruct GGUF，然后启动 Local Server（端口 1234）。")
        return 0
    exe = shutil.which("ollama")
    if not exe:
        print("未找到 ollama 命令。请先安装 Ollama 并重启终端，再重新运行本脚本。")
        return 2
    for m in list(pm["models"]) + list(extra_models or []):
        print(f"==> ollama pull {m}")
        rc = subprocess.call([exe, "pull", m])
        if rc != 0:
            print(f"拉取 {m} 失败（退出码 {rc}），可稍后重试。")
            return rc
    print("全部模型拉取完成。可在 StudyMoon 设置 → AI 中点击本地大模型搭配卡片并「测试连接」。")
    return 0

def main():
    ap = argparse.ArgumentParser(description="StudyMoon 本地大模型（Ollama / LM Studio）安装与拉取助手")
    ap.add_argument("--version", action="version", version=VERSION)
    ap.add_argument("--list", action="store_true", help="列出搭配方案")
    ap.add_argument("--profile", default="balanced", choices=list(PROFILES.keys()))
    ap.add_argument("--model", action="append", default=[], help="额外指定要检查/拉取的模型，可重复")
    ap.add_argument("--check", action="store_true", help="只检查环境与已安装模型")
    ap.add_argument("--pull", action="store_true", help="实际调用 ollama pull 拉取缺失模型")
    args = ap.parse_args()
    if args.list:
        for k, v in PROFILES.items():
            print(f"{k:10s} {v['name']}：{v['desc']} -> {', '.join(v['models'])}")
        return 0
    if args.pull:
        return pull(args.profile, args.model)
    ok = check(args.profile, args.model)
    print("检查结果：", "已就绪" if ok else "尚有缺失（加上 --pull 自动拉取，或按提示安装）")
    return 0 if ok else 1

if __name__ == "__main__":
    sys.exit(main())
