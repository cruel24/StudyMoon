#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""StudyMoon V10.9-M 外部识别服务全链路安装器（由 StudyMoon.exe 调用，也可命令行运行）。

职责：
  1. 按搭配方案（lite / balanced / formula / full）增量检查并安装 Python 依赖；
  2. 从可配置镜像下载 BGE / TrOCR 模型与 pix2tex 权重（支持断点续传与多镜像回退）；
  3. 向宿主输出机器可读的进度事件：@@SM_PROGRESS@@ {...}，用于设置页进度条。

示例：
  python service_installer.py --profile balanced --models-dir <data>/services/models
"""
import argparse
import importlib
import importlib.util
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
UA = "StudyMoon/10.9 (Windows; local engine installer)"
PROFILE_LABELS = {"lite": "极简离线", "balanced": "均衡推荐", "formula": "公式强化", "full": "全量离线融合"}

CORE_REQ = ("requirements.txt", ["PIL", "numpy", "onnxruntime", "rapidocr_onnxruntime"], "RapidOCR 核心依赖")
EMBED_REQ = ("requirements-embed.txt", ["sentence_transformers"], "BGE 语义向量依赖")
FORMULA_REQ = ("requirements-formula.txt", ["pix2tex"], "pix2tex 公式识别依赖")
HANDWRITING_REQ = ("requirements-handwriting.txt", ["torch", "transformers"], "TrOCR 手写识别依赖")
PADDLE_REQ = ("requirements-paddle.txt", ["paddleocr", "paddle"], "PaddleOCR 双引擎依赖")

PROFILE_PLAN = {
    "lite": {"reqs": [CORE_REQ], "models": [], "pix2tex": False},
    "balanced": {"reqs": [CORE_REQ, EMBED_REQ], "models": ["embed"], "pix2tex": False},
    "formula": {"reqs": [CORE_REQ, EMBED_REQ, FORMULA_REQ, HANDWRITING_REQ], "models": ["embed", "trocr"], "pix2tex": True},
    "full": {"reqs": [CORE_REQ, EMBED_REQ, FORMULA_REQ, HANDWRITING_REQ, PADDLE_REQ], "models": ["embed", "trocr"], "pix2tex": True},
}

HF_REPOS = {
    "embed": ("BAAI/bge-small-zh-v1.5", "bge-small-zh-v1.5", "BGE 语义向量模型"),
    "trocr": ("microsoft/trocr-base-handwritten", "trocr-handwritten", "TrOCR 手写识别模型"),
}
# API 被限流或不可达时的兜底文件清单（与实际仓库一致，优先 safetensors，不拉 pytorch_model.bin）
MODEL_FILES = {
    "embed": [
        "1_Pooling/config.json", "config.json", "config_sentence_transformers.json",
        "model.safetensors", "modules.json", "sentence_bert_config.json",
        "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "vocab.txt",
    ],
    "trocr": [
        "config.json", "generation_config.json", "merges.txt", "model.safetensors",
        "preprocessor_config.json", "special_tokens_map.json", "tokenizer_config.json", "vocab.json",
    ],
}
PIX2TEX_FILES = [("weights.pth", 102113875), ("image_resizer.pth", 19441973)]
# NVIDIA RTX 50 系（Blackwell / sm_120）需要 CUDA 12.8 版 PyTorch；Windows 轮子自带 CUDA 运行库。
CUDA_TORCH_VER = "2.9.1"
CUDA_TV_VER = "0.24.1"
CUDA_TAG = "cu128"
DEFAULT_TORCH_INDEX = (
    "https://mirrors.nju.edu.cn/pytorch/whl/cu128,"
    "https://mirror.sjtu.edu.cn/pytorch-wheels/cu128,"
    "https://download.pytorch.org/whl/cu128"
)


def emit(stage, percent, message, done=False, ok=True, error="", bytes_done=None, bytes_total=None):
    payload = {
        "stage": stage,
        "percent": int(max(0, min(100, round(percent)))),
        "message": message,
        "done": bool(done),
        "ok": bool(ok),
    }
    if error:
        payload["error"] = error
    if bytes_done is not None:
        payload["bytes"] = int(bytes_done)
    if bytes_total is not None:
        payload["totalBytes"] = int(bytes_total)
    sys.stdout.write("@@SM_PROGRESS@@ " + json.dumps(payload, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def log(*parts):
    sys.stdout.write(" ".join(str(x) for x in parts) + "\n")
    sys.stdout.flush()


def has_module(name):
    try:
        importlib.invalidate_caches()
        return importlib.util.find_spec(name) is not None
    except Exception:
        return False


def _base_headers(extra=None):
    h = {"User-Agent": UA, "Accept": "*/*"}
    if extra:
        h.update(extra)
    return h


def _probe_size(url, timeout=20):
    try:
        req = urllib.request.Request(url, method="HEAD", headers=_base_headers())
        with urllib.request.urlopen(req, timeout=timeout) as r:
            n = r.headers.get("Content-Length")
            if n and int(n) > 0:
                return int(n)
    except Exception:
        pass
    try:
        req = urllib.request.Request(url, headers=_base_headers({"Range": "bytes=0-0"}))
        with urllib.request.urlopen(req, timeout=timeout) as r:
            cr = r.headers.get("Content-Range", "")
            if "/" in cr:
                return int(cr.rsplit("/", 1)[-1])
            n = r.headers.get("Content-Length")
            if n:
                # 206 返回 1 字节，总长度不一定是 n；仅当不是 206 时可用
                return int(n) if getattr(r, "status", 200) == 200 else 0
    except Exception:
        pass
    return 0


def download_resume(urls, dest, on_bytes, label="文件", min_size=1024, timeout=30, attempts=8):
    """从多个镜像依次尝试下载，支持 .part 断点续传与连接中断自动续传；返回实际来源 URL。"""
    os.makedirs(os.path.dirname(os.path.abspath(dest)), exist_ok=True)
    part = dest + ".part"
    last_err = ""
    for url in urls:
        if not url:
            continue
        for attempt in range(max(1, int(attempts))):
            before = os.path.getsize(part) if os.path.isfile(part) else 0
            try:
                existing = before
                headers = _base_headers()
                if existing > 0:
                    headers["Range"] = "bytes=%d-" % existing
                req = urllib.request.Request(url, headers=headers)
                with urllib.request.urlopen(req, timeout=timeout) as r:
                    status = getattr(r, "status", 200)
                    clen = r.headers.get("Content-Length")
                    if status == 206 and existing > 0:
                        mode = "ab"
                        done = existing
                        total = existing + int(clen) if clen and clen.isdigit() else 0
                    else:
                        mode = "wb"
                        done = 0
                        total = int(clen) if clen and clen.isdigit() else 0
                    with open(part, mode) as f:
                        while True:
                            chunk = r.read(256 * 1024)
                            if not chunk:
                                break
                            f.write(chunk)
                            done += len(chunk)
                            on_bytes(done, total)
                size = os.path.getsize(part) if os.path.isfile(part) else 0
                if size < min_size:
                    raise RuntimeError("下载内容不完整（%d 字节）" % size)
                if os.path.isfile(dest):
                    try:
                        os.remove(dest)
                    except Exception:
                        pass
                os.replace(part, dest)
                return url
            except Exception as ex:  # noqa: BLE001
                last_err = str(ex)
                code = getattr(ex, "code", None)
                after = os.path.getsize(part) if os.path.isfile(part) else 0
                progressed = after > before
                if code in (403, 404):
                    log("[下载] %s 失败：%s（%s）" % (label, url, last_err))
                    break
                # 连接被重置 / 读取超时 / 429/5xx：只要已写入数据就断点续传重试同一镜像
                if attempt < int(attempts) - 1 and (progressed or code in (429, 500, 502, 503, 504) or code is None):
                    log("[下载] %s 连接中断（%s），已下载 %.1f MB，1 秒后续传重试…" % (label, last_err, after / 1048576.0))
                    time.sleep(1.0)
                    continue
                log("[下载] %s 失败：%s（%s）" % (label, url, last_err))
                break
    raise RuntimeError("下载 %s 失败，所有镜像均不可用：%s" % (label, last_err or "未知错误"))


def _file_url(base, repo, fname):
    base = base.rstrip("/")
    if "modelscope.cn" in base:
        return "%s/models/%s/resolve/master/%s" % (base, repo, urllib.parse.quote(fname))
    return "%s/%s/resolve/main/%s" % (base, repo, urllib.parse.quote(fname))


def _hf_api_files(repo, mirrors):
    last = ""
    for base in mirrors:
        try:
            url = base.rstrip("/") + "/api/models/" + repo
            req = urllib.request.Request(url, headers=_base_headers({"Accept": "application/json"}))
            with urllib.request.urlopen(req, timeout=8) as r:
                data = json.loads(r.read().decode("utf-8", "replace"))
            files = [s.get("rfilename") for s in (data.get("siblings") or []) if s.get("rfilename")]
            if files:
                return files
        except urllib.error.HTTPError as ex:  # noqa: PERF203
            last = str(ex)
            if ex.code == 429:
                time.sleep(2.0)
                try:
                    with urllib.request.urlopen(req, timeout=8) as r:
                        data = json.loads(r.read().decode("utf-8", "replace"))
                    files = [s.get("rfilename") for s in (data.get("siblings") or []) if s.get("rfilename")]
                    if files:
                        return files
                except Exception as ex2:  # noqa: BLE001
                    last = str(ex2)
        except Exception as ex:  # noqa: BLE001
            last = str(ex)
        log("[模型] 获取 %s 文件列表失败（%s）：%s" % (repo, base, last))
    return None


def model_ready(folder, key=None):
    if not os.path.isdir(folder):
        return False
    if not os.path.isfile(os.path.join(folder, "config.json")):
        return False
    if not (os.path.isfile(os.path.join(folder, "model.safetensors")) or os.path.isfile(os.path.join(folder, "pytorch_model.bin"))):
        return False
    # 关键文件逐个校验：分词器/词表等缺失时 BGE/TrOCR 无法加载，不能只凭权重文件存在就判定就绪
    for f in MODEL_FILES.get(key or "", []):
        p = os.path.join(folder, *f.split("/"))
        if not os.path.isfile(p) or os.path.getsize(p) <= 0:
            return False
    return True


def download_hf_model(key, models_dir, mirrors, progress_cb):
    repo, sub, label = HF_REPOS[key]
    dest = os.path.join(models_dir, sub)
    if model_ready(dest, key):
        progress_cb(1.0, "模型已存在，跳过下载：%s" % label)
        return
    os.makedirs(dest, exist_ok=True)
    files = _hf_api_files(repo, mirrors)
    if not files:
        files = list(MODEL_FILES[key])
        log("[模型] 使用内置文件清单（%d 个文件）" % len(files))
    skip_names = {".gitattributes", "README.md", "README_zh.md"}
    has_safetensors = any(f.endswith("model.safetensors") for f in files)
    files = [f for f in files if f not in skip_names and not f.startswith(".")]
    if has_safetensors:
        files = [f for f in files if not f.endswith("pytorch_model.bin")]
    if not files:
        files = list(MODEL_FILES[key])
    progress_cb(0.02, "正在获取模型信息：%s" % label)
    sizes = {}
    total = 0
    probe_base = None
    for f in files:
        n = 0
        order = ([probe_base] + [b for b in mirrors if b != probe_base]) if probe_base else list(mirrors)
        for base in order:
            n = _probe_size(_file_url(base, repo, f), timeout=6)
            if n > 0:
                probe_base = base
                break
        sizes[f] = max(0, n)
        total += sizes[f]
    if total <= 0:
        total = 1
    done_base = 0
    for f in files:
        target = os.path.join(dest, *f.split("/"))
        fsize = sizes.get(f, 0)
        if os.path.isfile(target) and fsize > 0 and os.path.getsize(target) == fsize:
            done_base += fsize
            progress_cb(done_base / total, "已存在：%s / %s" % (sub, f))
            continue
        urls = [_file_url(b, repo, f) for b in mirrors]

        def on_bytes(done, tot, base=done_base, fname=f, exp=fsize):
            denom = total if total > 1 else (base + (tot or exp or 1))
            progress_cb(min(0.985, (base + done) / float(denom)), "正在下载模型：%s · %s" % (sub, os.path.basename(fname)))

        download_resume(urls, target, on_bytes, label="%s/%s" % (repo, f), min_size=1 if fsize < 1024 else max(512, int(fsize * 0.98)))
        done_base += fsize if fsize > 0 else (os.path.getsize(target) if os.path.isfile(target) else 0)
    if not model_ready(dest, key):
        raise RuntimeError("模型下载后校验失败：%s" % dest)
    progress_cb(1.0, "模型已就绪：%s" % label)


def pix2tex_checkpoint_dir():
    spec = importlib.util.find_spec("pix2tex")
    if not spec:
        return None
    roots = list(spec.submodule_search_locations or [])
    if not roots:
        return None
    return os.path.join(roots[0], "model", "checkpoints")


def download_pix2tex_weights(checkpoint_dir, bases, progress_cb):
    if not checkpoint_dir:
        raise RuntimeError("未找到 pix2tex 包目录")
    os.makedirs(checkpoint_dir, exist_ok=True)
    pending = [(n, exp) for n, exp in PIX2TEX_FILES if not (os.path.isfile(os.path.join(checkpoint_dir, n)) and os.path.getsize(os.path.join(checkpoint_dir, n)) > 1024 * 1024)]
    if not pending:
        progress_cb(1.0, "pix2tex 权重已存在，跳过下载")
        return
    total = max(1, sum(exp for _, exp in pending))
    done_base = 0
    for name, exp in pending:
        dest = os.path.join(checkpoint_dir, name)
        urls = [b.rstrip("/") + "/" + name for b in bases]

        def on_bytes(done, tot, base=done_base, fname=name, expected=exp):
            denom = total if total > 1 else expected
            progress_cb(min(0.985, (base + done) / float(denom)), "正在下载 pix2tex 权重：%s" % fname)

        download_resume(urls, dest, on_bytes, label="pix2tex/" + name, min_size=max(1024 * 1024, int(exp * 0.99)), timeout=30)
        got = os.path.getsize(dest) if os.path.isfile(dest) else 0
        if got < int(exp * 0.99) or got > int(exp * 1.01):
            try:
                os.remove(dest)
            except Exception:
                pass
            raise RuntimeError("pix2tex 权重 %s 大小异常：%d 字节（期望 %d）" % (name, got, exp))
        done_base += exp
    progress_cb(1.0, "pix2tex 权重已就绪")


def run_pip_install(req_name, mirrors, on_line, stage_label):
    req_path = os.path.join(HERE, req_name)
    if not os.path.isfile(req_path):
        raise RuntimeError("缺少依赖清单：%s" % req_path)
    base_args = ["-r", req_path]
    run_pip_args(base_args, mirrors, on_line, stage_label)


def run_pip_args(pip_args, mirrors, on_line, stage_label):
    last_err = ""
    for mirror in mirrors:
        emit("deps", on_line["base"] + on_line["span"] * 0.02, "正在安装 %s（源：%s）" % (stage_label, urllib.parse.urlparse(mirror).hostname or mirror))
        cmd = [sys.executable, "-m", "pip", "install"] + list(pip_args) + ["-i", mirror,
               "--disable-pip-version-check", "--no-input", "--progress-bar", "off",
               "--timeout", "60", "--retries", "2", "--prefer-binary", "--no-warn-script-location"]
        log("$ " + " ".join(cmd))
        proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, cwd=HERE,
                                text=True, encoding="utf-8", errors="replace", bufsize=1)
        sub = 0.05
        last_lines = []
        if proc.stdout is not None:
            for raw in proc.stdout:
                line = (raw or "").rstrip()
                if not line:
                    continue
                log("  " + line[:500])
                last_lines.append(line)
                if len(last_lines) > 8:
                    last_lines.pop(0)
                low = line.lower()
                msg = ""
                if line.startswith("Collecting "):
                    sub = min(0.55, sub + 0.05)
                    msg = "正在解析依赖：" + line[len("Collecting "):].split(" (from")[0].strip()[:60]
                elif line.startswith("Downloading "):
                    sub = min(0.75, sub + 0.04)
                    msg = "正在下载依赖包：" + line[len("Downloading "):].split(" (")[0].strip()[:60]
                elif "Installing collected packages" in line:
                    sub = max(sub, 0.82)
                    msg = "正在安装：" + stage_label
                elif line.startswith("Successfully installed"):
                    sub = max(sub, 0.98)
                    msg = "安装完成：" + stage_label
                if msg:
                    emit("deps", on_line["base"] + on_line["span"] * sub, msg)
        rc = proc.wait()
        if rc == 0:
            return
        last_err = "\n".join(last_lines[-3:])
        log("[依赖] 源 %s 安装 %s 失败（rc=%s），尝试备用源…" % (mirror, stage_label, rc))
    raise RuntimeError("依赖安装失败（%s）：%s" % (stage_label, last_err or "所有镜像均失败"))


# ---------------------------------------------------------------- GPU 硬件加速（RTX 50 系 / CUDA 12.8）
def detect_gpu():
    """优先读取宿主探测结果，命令行单独运行时退回 nvidia-smi。"""
    name = (os.environ.get("SM_GPU_NAME") or "").strip()
    cc = (os.environ.get("SM_GPU_CC") or "").strip()
    driver = (os.environ.get("SM_NVIDIA_DRIVER") or "").strip()
    mem = (os.environ.get("SM_GPU_MEM_MB") or "").strip()
    if not name:
        exe = shutil.which("nvidia-smi")
        if not exe and os.name == "nt":
            cand = os.path.join(os.environ.get("SystemRoot", r"C:\Windows"), "System32", "nvidia-smi.exe")
            exe = cand if os.path.isfile(cand) else ""
        if exe:
            try:
                out = subprocess.run([exe, "--query-gpu=name,compute_cap,driver_version,memory.total",
                                      "--format=csv,noheader,nounits"], capture_output=True, text=True,
                                     encoding="utf-8", errors="replace", timeout=12).stdout or ""
                first = [x for x in out.replace("\r", "").split("\n") if x.strip()]
                if first:
                    parts = [p.strip() for p in first[0].split(",")]
                    if len(parts) >= 3:
                        name = parts[0]
                        cc = parts[1]
                        driver = parts[2]
                        mem = parts[3] if len(parts) > 3 else mem
            except Exception:
                pass
    try:
        drv_major = int(re.split(r"[.\s]", driver.strip())[0]) if driver else 0
    except Exception:
        drv_major = 0
    try:
        cc_major = int(float(cc)) if cc else 0
    except Exception:
        cc_major = 0
    ok = bool(name) and "nvidia" in name.lower() and drv_major >= 570 and cc_major >= 8
    return {"name": name, "cc": cc, "driver": driver, "mem": mem, "ok": ok, "driverMajor": drv_major}


def torch_cuda_state():
    """返回 (状态, 说明)：ready=已装且能调用 CUDA；missing/cpu/error 需要安装 CUDA 版。"""
    if not has_module("torch"):
        return "missing", "未安装 PyTorch"
    code = ("import json,torch;d={'v':torch.__version__,'cuda':torch.version.cuda or '','avail':bool(torch.cuda.is_available())};"
            "d['name']=torch.cuda.get_device_name(0) if d['avail'] else '';"
            "d['cap']='%d.%d'%tuple(torch.cuda.get_device_capability(0)) if d['avail'] else '';"
            "print('SM_TORCH_STATE='+json.dumps(d))")
    try:
        p = subprocess.run([sys.executable, "-c", code], capture_output=True, text=True,
                           encoding="utf-8", errors="replace", timeout=120)
        txt = (p.stdout or "") + "\n" + (p.stderr or "")
        for line in txt.replace("\r", "").split("\n"):
            if line.startswith("SM_TORCH_STATE="):
                d = json.loads(line[len("SM_TORCH_STATE="):])
                if d.get("avail"):
                    return "ready", "torch %s (CUDA %s) · %s sm_%s" % (d.get("v"), d.get("cuda"), d.get("name"), str(d.get("cap", "")).replace(".", ""))
                return "cpu", "已安装 CPU 版 torch %s，未检测到 CUDA" % d.get("v", "?")
        return "error", "无法读取 PyTorch 状态：%s" % (txt.strip().splitlines()[-1] if txt.strip() else "无输出")
    except Exception as ex:  # noqa: BLE001
        return "error", "检测 PyTorch 失败：" + str(ex)[:120]


def _http_get_text(url, timeout=25):
    req = urllib.request.Request(url, headers=_base_headers())
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read().decode("utf-8", "replace")


def _find_cuda_wheel(index_base, pkg, ver, tag):
    """在 cu128 镜像的 PEP 503 页面中找到 cp311 win_amd64 轮子直链并确认可用，返回 (url, size)。"""
    base = index_base.rstrip("/")
    page = base + "/" + pkg + "/"
    fname = "%s-%s+%s-cp311-cp311-win_amd64.whl" % (pkg, ver, tag)
    pat = re.compile(re.escape("%s-%s" % (pkg, ver)) + r"(?:%2[bB]|\+)" + re.escape(tag) + r"-cp311-cp311-win_amd64\.whl", re.I)
    try:
        html = _http_get_text(page)
    except Exception:
        return "", 0
    candidates = []
    for m in re.finditer(r'href=["\']([^"\']+)["\']', html, re.I):
        href = m.group(1).split("#", 1)[0]
        if not pat.search(href):
            continue
        full = urllib.parse.urljoin(page, href)
        if full not in candidates:
            candidates.append(full)
        if len(candidates) >= 3:
            break
    if not candidates:
        # 有些镜像页面用相对文件名，直接拼目录
        candidates.append(base + "/" + urllib.parse.quote(fname))
        candidates.append(page + fname)
    for url in candidates:
        size = _probe_size(url, timeout=20)
        if size > 1024 * 1024:
            return url, size
    return "", 0


def install_cuda_torch(models_dir, torch_indexes, mirrors, on_line, stage_label):
    """下载并安装 CUDA 12.8 版 torch + torchvision（约 2.5GB，仅首次），成功返回 True。"""
    cache_dir = os.environ.get("SM_TORCH_CACHE") or os.path.join(os.path.dirname(os.path.abspath(models_dir)), "cache", "torch")
    os.makedirs(cache_dir, exist_ok=True)
    wheels = []
    plans = [("torch", CUDA_TORCH_VER, 0.90), ("torchvision", CUDA_TV_VER, 0.10)]
    done_frac = 0.0
    for pkg, ver, share in plans:
        urls = []
        size = 0
        for idx in torch_indexes:
            url, sz = _find_cuda_wheel(idx, pkg, ver, CUDA_TAG)
            if url and url not in urls:
                urls.append(url)
                if not size:
                    size = sz
                log("[加速] %s 轮子来源：%s（%.1f MB）" % (pkg, url, sz / 1048576.0))
        if not urls:
            raise RuntimeError("所有 CUDA 12.8 镜像均未找到 %s-%s+%s 轮子" % (pkg, ver, CUDA_TAG))
        fname = "%s-%s+%s-cp311-cp311-win_amd64.whl" % (pkg, ver, CUDA_TAG)
        dest = os.path.join(cache_dir, fname)
        if os.path.isfile(dest) and abs(os.path.getsize(dest) - size) <= max(4096, int(size * 0.001)):
            log("[加速] 复用已下载的 %s" % fname)
        else:
            def _on(done, tot, b=done_frac, s=share, p=pkg, exp=size):
                den = tot if tot and tot > 1 else exp
                frac = min(1.0, done / float(den or 1))
                emit("deps", on_line["base"] + on_line["span"] * (b + s * frac),
                     "正在下载显卡加速版 %s（CUDA 12.8）：%.0f / %.0f MB（大文件仅首次，支持断点续传）" % (
                         "PyTorch" if p == "torch" else "torchvision", done / 1048576.0, den / 1048576.0),
                     bytes_done=done, bytes_total=den)
            # 2.8GB 大文件单镜像断线最多续传 24 次，仍失败则换下一个镜像继续续传
            download_resume(urls, dest, _on, label="CUDA " + pkg, min_size=max(1024 * 1024, int(size * 0.99)), timeout=90, attempts=24)
        wheels.append(dest)
        done_frac += share
    emit("deps", on_line["base"] + on_line["span"] * 0.92, "正在安装显卡加速组件（torch %s+%s / torchvision %s+%s）" % (CUDA_TORCH_VER, CUDA_TAG, CUDA_TV_VER, CUDA_TAG))
    run_pip_args(wheels, mirrors, {"base": on_line["base"] + on_line["span"] * 0.9, "span": on_line["span"] * 0.1},
                 "CUDA 12.8 PyTorch 显卡加速组件")
    importlib.invalidate_caches()
    state, detail = torch_cuda_state()
    if state != "ready":
        raise RuntimeError("CUDA 版 PyTorch 已安装但无法调用显卡：%s" % detail)
    log("[加速] CUDA PyTorch 已就绪：" + detail)
    # 安装成功后清理约 2.5GB 的本地安装包，不占 C 盘
    for w in wheels:
        try:
            os.remove(w)
        except Exception:
            pass
    return True


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    ap = argparse.ArgumentParser(description="StudyMoon 外部识别服务全量安装器")
    ap.add_argument("--profile", required=True, choices=sorted(PROFILE_PLAN.keys()))
    ap.add_argument("--models-dir", required=True)
    ap.add_argument("--mirror", default="https://pypi.tuna.tsinghua.edu.cn/simple,https://mirrors.aliyun.com/pypi/simple/,https://pypi.org/simple")
    ap.add_argument("--hf-mirror", default="https://www.modelscope.cn,https://hf-mirror.com,https://huggingface.co")
    ap.add_argument("--pix2tex-mirror", default="https://gh-proxy.org/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://ghproxy.net/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://ghproxy.cfd/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1")
    ap.add_argument("--torch-index", default=os.environ.get("SM_TORCH_INDEX") or DEFAULT_TORCH_INDEX)
    ap.add_argument("--no-gpu", action="store_true", help="不自动安装 CUDA 12.8 PyTorch，全部用 CPU 计算")
    args = ap.parse_args()
    plan = PROFILE_PLAN[args.profile]
    mirrors = [x.strip().rstrip("/") for x in args.mirror.split(",") if x.strip()]
    hf_mirrors = [x.strip().rstrip("/") for x in args.hf_mirror.split(",") if x.strip()]

    def _hf_rank(u):
        ul = u.lower()
        if "modelscope" in ul:
            return 0
        if "hf-mirror" in ul:
            return 1
        if "huggingface.co" in ul:
            return 2
        return 3

    # 无论调用方传入顺序如何，模型下载始终优先走实测更快的 ModelScope（约 1.5-3.5MB/s），hf-mirror 仅作回退
    hf_mirrors = sorted(hf_mirrors, key=_hf_rank)
    pix_mirrors = [x.strip().rstrip("/") for x in args.pix2tex_mirror.split(",") if x.strip()]
    torch_indexes = [x.strip().rstrip("/") for x in args.torch_index.split(",") if x.strip()]
    os.makedirs(args.models_dir, exist_ok=True)
    emit("deps", 0, "开始检查「%s」所需组件" % PROFILE_LABELS.get(args.profile, args.profile))

    # 含 torch 重模型的方案（公式强化 / 全量融合）自动启用 RTX 50 系显卡加速；安装失败自动回退 CPU，不阻断配置
    gpu_plan = None
    uses_torch = any(t is HANDWRITING_REQ for t in plan["reqs"])  # 仅公式强化 / 全量融合（含 TrOCR 重模型）自动装 CUDA 版 PyTorch
    if uses_torch and not args.no_gpu and (os.environ.get("SM_GPU_TORCH") or "1").strip() != "0":
        gpu_info = detect_gpu()
        if gpu_info.get("ok"):
            tstate, tdetail = torch_cuda_state()
            gpu_ready = (tstate == "ready")
            log("[加速] 检测到 %s（计算能力 %s，驱动 %s）：%s" % (gpu_info.get("name"), gpu_info.get("cc"), gpu_info.get("driver"), tdetail))
            gpu_plan = {"ready": gpu_ready, "detail": tdetail, "name": gpu_info.get("name")}

    # 计算待执行任务及权重，跳过已就绪依赖可以显著减少重复下载
    tasks = []
    if gpu_plan is not None:
        tasks.append({"kind": "gpu", "weight": 0 if gpu_plan["ready"] else 46, "ready": gpu_plan["ready"],
                      "detail": gpu_plan["detail"], "label": gpu_plan["name"]})
    for req_tuple in plan["reqs"]:
        req_file, mods, label = req_tuple
        ready = all(has_module(m) for m in mods)
        tasks.append({"kind": "req", "req": req_tuple, "weight": 16 if not ready else 0, "ready": ready})
    for mk in plan["models"]:
        folder = os.path.join(args.models_dir, HF_REPOS[mk][1])
        ready = model_ready(folder, mk)
        tasks.append({"kind": "model", "key": mk, "weight": (14 if mk == "embed" else 46) if not ready else 0, "ready": ready})
    ckpt_dir = None
    pix_ready = True
    if plan["pix2tex"]:
        # 注意：此时依赖任务可能还没安装 pix2tex，不能在这里把 None 缓存到后面；权重下载/校验前会重新探测目录
        probe_ckpt = pix2tex_checkpoint_dir()
        pix_ready = bool(probe_ckpt) and all(os.path.isfile(os.path.join(probe_ckpt, n)) and os.path.getsize(os.path.join(probe_ckpt, n)) > 1024 * 1024 for n, _ in PIX2TEX_FILES)
        tasks.append({"kind": "pix", "weight": 16 if not pix_ready else 0, "ready": pix_ready})
    tasks.append({"kind": "verify", "weight": 4, "ready": False})
    total_weight = sum(max(0, t["weight"]) for t in tasks) or 1
    cursor = 0

    def span_for(t):
        nonlocal cursor
        if t["weight"] <= 0:
            return cursor, 0
        base = cursor
        cursor = min(98, cursor + 98.0 * t["weight"] / total_weight)
        return base, max(1, cursor - base)

    for t in tasks:
        base, span = span_for(t)
        if t["kind"] == "gpu":
            if t["ready"]:
                emit("deps", base + span, "显卡加速已就绪（CUDA 12.8）：%s" % t["detail"])
                continue
            emit("deps", base, "正在准备显卡加速组件（%s，CUDA 12.8，约 2.5GB 仅首次下载）…" % t["label"])
            try:
                install_cuda_torch(args.models_dir, torch_indexes, mirrors, {"base": base, "span": span}, "CUDA 12.8 PyTorch")
                emit("deps", base + span, "显卡加速已启用：CUDA 12.8 PyTorch")
            except Exception as ex:  # noqa: BLE001
                log("[加速] 显卡加速组件未安装成功，自动继续 CPU 模式（不影响识别）：%s" % str(ex)[:300])
                emit("deps", base + span, "显卡加速未启用，已自动使用 CPU 模式（不影响使用）")
        elif t["kind"] == "req":
            req_file, mods, label = t["req"]
            if t["ready"]:
                emit("deps", base + span, "依赖已就绪，跳过：%s" % label)
                continue
            try:
                run_pip_install(req_file, mirrors, {"base": base, "span": span}, label)
            finally:
                importlib.invalidate_caches()
            missing = [m for m in mods if not has_module(m)]
            if missing:
                raise RuntimeError("依赖安装后仍缺少模块：%s（%s）" % (req_file, ", ".join(missing)))
            emit("deps", base + span, "依赖已就绪：%s" % label)
        elif t["kind"] == "model":
            mk = t["key"]
            if t["ready"]:
                emit("models", base + span, "模型已存在，跳过下载：%s" % HF_REPOS[mk][2])
                continue
            download_hf_model(mk, args.models_dir, hf_mirrors, lambda frac, msg, b=base, s=span: emit("models", b + s * frac, msg))
            emit("models", base + span, "模型已下载：%s" % HF_REPOS[mk][2])
        elif t["kind"] == "pix":
            # 依赖任务（pip install requirements-formula）可能刚刚装上 pix2tex，这里必须重新探测包目录
            ckpt_dir = pix2tex_checkpoint_dir()
            weights_ready = bool(ckpt_dir) and all(os.path.isfile(os.path.join(ckpt_dir, n)) and os.path.getsize(os.path.join(ckpt_dir, n)) > 1024 * 1024 for n, _ in PIX2TEX_FILES)
            if weights_ready:
                emit("models", base + span, "pix2tex 权重已存在，跳过下载")
            else:
                if not ckpt_dir:
                    raise RuntimeError("未找到 pix2tex 包目录（pix2tex 依赖未安装成功）")
                download_pix2tex_weights(ckpt_dir, pix_mirrors, lambda frac, msg, b=base, s=span: emit("models", b + s * frac, msg))
                emit("models", base + span, "pix2tex 权重已下载")
        elif t["kind"] == "verify":
            emit("verify", base + span * 0.4, "正在校验依赖与模型")
            missing_mods = []
            for req_file, mods, label in plan["reqs"]:
                for m in mods:
                    if not has_module(m):
                        missing_mods.append(m)
            missing_models = []
            for mk in plan["models"]:
                folder = os.path.join(args.models_dir, HF_REPOS[mk][1])
                if not model_ready(folder, mk):
                    missing_models.append(HF_REPOS[mk][2])
            if plan["pix2tex"]:
                ckpt_dir = pix2tex_checkpoint_dir()
                if not ckpt_dir or not all(os.path.isfile(os.path.join(ckpt_dir, n)) and os.path.getsize(os.path.join(ckpt_dir, n)) > 1024 * 1024 for n, _ in PIX2TEX_FILES):
                    missing_models.append("pix2tex 权重")
            if missing_mods or missing_models:
                raise RuntimeError("组件校验失败，缺少：%s" % "、".join(missing_mods + missing_models))
            if gpu_plan is not None:
                tstate, tdetail = torch_cuda_state()
                log("[加速] 最终 PyTorch 状态：%s（%s）" % (tstate, tdetail))
            emit("verify", base + span, "依赖与模型校验通过")
    emit("done", 100, "依赖与模型全部就绪", done=True, ok=True)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as ex:  # noqa: BLE001
        err = str(ex) or ex.__class__.__name__
        try:
            emit("error", 100, "安装失败：" + err[:200], done=True, ok=False, error=err[:500])
        except Exception:
            pass
        sys.stderr.write("INSTALL ERROR: " + err + "\n")
        sys.exit(1)