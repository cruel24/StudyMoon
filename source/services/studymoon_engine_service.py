#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
StudyMoon V10.8-M 外部识别引擎服务（单进程、多端点、本地 HTTP JSON 协议）。

提供 5 个与 StudyMoon「设置 → 识别设置中心」完全兼容的端点：
  GET  /                    探活 {ok, engine, version, mode, capabilities, models, providers}
  GET  /<key>               单引擎探活（ocr / layout / formula / handwriting / embed）
  POST /ocr                 {imageBase64, mode, preprocess?, wantLines?}
                            -> {ok, text, raw, confidence, boxes, lines, tables, engine, model, preprocessed}
  POST /layout              {text?, boxes?} -> {ok, stem, options, correctAnswer, analysis, knowledgePoints, ...}
  POST /formula             {imageBase64?, text?} -> {ok, formulas:[{original, latex, confidence, source}], engine}
  POST /handwriting         {imageBase64, strokes, bounds} -> {ok, text, latex, latexCandidates, category, confidence}
  POST /embed               {text} -> {ok, vector, model, dim, fallback}

V10.8-M 新增：
  - GET / 与 /<key> 返回 engineCatalog（可选库/模型、体积、许可、适用场景）与 profiles（5 套搭配方案及本机就绪度/缺什么）；
  - SM_OCR_BACKEND=fusion 时同时运行 RapidOCR 与 PaddleOCR，按“置信度×文本覆盖”选主结果，并补充另一引擎的高置信独立行（双引擎互补）；
  - 图像预处理增加低对比度锐化（UnsharpMask）与预处理版本标记；
  - /layout 学科猜测扩展到 12 学科并返回章节与候选置信度。

V10.6-M 变化：
  - /ocr 同时适配 rapidocr-onnxruntime 与 PaddleOCR（含 PaddleOCR 2.x / 3.x 返回格式），
    自动做小图放大、低对比度增强，按版面阅读顺序把检测框合并成行，返回 lines + boxes；
  - /formula 的规则回退支持 Unicode 上下标、电荷、配合物方括号、反应箭头，并给出更准确的候选；
  - /layout 支持多行解析/知识点/追问，接收 OCR boxes 时可按几何顺序重建文本，并猜测学科；
  - GET / 返回各端点模型就绪状态，StudyMoon 探活时可直接展示后端、模型与未就绪原因。

默认无需第三方库即可启动（/layout 启发式 + /embed 哈希向量可用），--demo 只做协议冒烟；
真实 OCR：pip install -r requirements.txt（rapidocr-onnxruntime + Pillow + numpy + onnxruntime）。
"""
import argparse
import base64
import hashlib
import hmac
import importlib.util
import io
import json
import math
import os
import re
import sys
import threading
import traceback
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

VERSION = "V10.9.2-M"
ENGINE_NAME = "StudyMoon 外部引擎服务模板"
KEYS = ("ocr", "layout", "formula", "handwriting", "embed")
DEMO = False
HERE = os.path.dirname(os.path.abspath(__file__))
MODELS_DIR = os.environ.get("SM_MODELS_DIR") or os.path.join(HERE, "models")
MAX_BODY = 32 * 1024 * 1024
# 服务令牌（SM_TOKEN 环境变量 / --token 传入）：为空时仅允许回环调用；配置后所有请求需带
# X-StudyMoon-Token 头。非回环绑定必须配置令牌，否则拒绝启动（fail-closed）。
SERVICE_TOKEN = os.environ.get("SM_TOKEN", "").strip()
LOOPBACK_HOSTS = ("127.0.0.1", "localhost", "::1")


# ----------------------------------------------------------------- 硬件专项优化（Intel 14 代混合架构 / NVIDIA RTX 50 系）
def _int_env(name, default=0):
    try:
        return int(str(os.environ.get(name, "")).strip())
    except Exception:
        return default


def configure_cpu_runtime():
    """Intel 12/13/14 代混合架构：只让计算线程占用性能核（P-core）物理核数，避免 24 线程全部抢跑导致 E 核拖慢与降频。"""
    logical = os.cpu_count() or 4
    threads = _int_env("SM_CPU_THREADS", 0)
    if threads <= 0:
        threads = min(8, logical) if logical >= 12 else logical
    threads = max(1, min(threads, logical))
    for k in ("OMP_NUM_THREADS", "MKL_NUM_THREADS", "OPENBLAS_NUM_THREADS",
              "NUMEXPR_NUM_THREADS", "VECLIB_MAXIMUM_THREADS", "ORT_NUM_THREADS"):
        os.environ.setdefault(k, str(threads))
    os.environ.setdefault("OMP_WAIT_POLICY", "PASSIVE")
    os.environ.setdefault("KMP_BLOCKTIME", "1")
    os.environ["SM_CPU_THREADS"] = str(threads)
    return threads


CPU_THREADS = configure_cpu_runtime()
_device_cache = None
_device_lock = threading.Lock()


def _torch_prepare(torch):
    try:
        torch.set_num_threads(CPU_THREADS)
    except Exception:
        pass
    try:
        torch.set_num_interop_threads(1)
    except Exception:
        pass


def resolve_torch_device():
    """SM_DEVICE=auto：有可用 CUDA 版 PyTorch 且显卡架构在内核支持列表内时用 GPU，否则自动回退 CPU。"""
    global _device_cache
    if _device_cache is not None:
        return _device_cache
    with _device_lock:
        if _device_cache is not None:
            return _device_cache
        want = (os.environ.get("SM_DEVICE", "auto") or "auto").strip().lower()
        info = {"requested": want, "device": "cpu", "backend": "cpu", "gpuName": "", "cudaVersion": "",
                "torchVersion": "", "computeCap": "", "reason": ""}
        if want in ("cpu", "off", "0", "false"):
            info["reason"] = "SM_DEVICE=cpu"
            _device_cache = info
            return info
        try:
            import torch  # type: ignore
            info["torchVersion"] = str(getattr(torch, "__version__", "") or "")
            _torch_prepare(torch)
            if not torch.cuda.is_available():
                info["reason"] = "CUDA 不可用（未安装 CUDA 版 PyTorch 或驱动不匹配），使用 CPU"
                _device_cache = info
                return info
            name = str(torch.cuda.get_device_name(0) or "")
            cap = torch.cuda.get_device_capability(0)
            arch = "sm_%d%d" % (int(cap[0]), int(cap[1]))
            archs = []
            try:
                archs = list(torch.cuda.get_arch_list())
            except Exception:
                archs = []
            if archs and arch not in archs and not any(a.startswith("compute_") and a[8:] == "%d%d" % (int(cap[0]), int(cap[1])) for a in archs):
                info["reason"] = "当前 PyTorch CUDA 内核不支持 %s（%s），回退 CPU" % (name, arch)
                _device_cache = info
                return info
            info.update({"device": "cuda:0", "backend": "cuda", "gpuName": name,
                         "cudaVersion": str(getattr(torch.version, "cuda", "") or ""),
                         "computeCap": "%d.%d" % (int(cap[0]), int(cap[1]))})
        except Exception as ex:  # noqa: BLE001
            info["reason"] = "CUDA 初始化失败：" + str(ex)[:140]
        _device_cache = info
        return info


def runtime_summary():
    """轻量硬件/运行时摘要，供探活页显示是否真正启用了显卡加速。"""
    info = dict(_device_cache) if _device_cache is not None else {
        "device": "cpu" if (os.environ.get("SM_DEVICE", "auto") or "auto").lower() in ("cpu", "off", "0", "false") else "pending",
        "backend": "cpu", "gpuName": os.environ.get("SM_GPU_NAME", ""), "cudaVersion": "", "torchVersion": "", "computeCap": os.environ.get("SM_GPU_CC", ""), "reason": "模型尚未加载"
    }
    return {
        "device": info.get("device", "cpu"),
        "backend": info.get("backend", "cpu"),
        "gpu": info.get("gpuName", "") or os.environ.get("SM_GPU_NAME", ""),
        "cuda": info.get("cudaVersion", ""),
        "torch": info.get("torchVersion", ""),
        "computeCap": info.get("computeCap", "") or os.environ.get("SM_GPU_CC", ""),
        "reason": info.get("reason", ""),
        "cpuThreads": CPU_THREADS,
        "pCores": _int_env("SM_CPU_P_CORES", 0),
        "eCores": _int_env("SM_CPU_E_CORES", 0),
        "logicalCpus": os.cpu_count() or 0,
        "cpuName": os.environ.get("SM_CPU_NAME", ""),
    }

_models = {}
_model_lock = threading.Lock()


def _lazy(name, builder):
    """线程安全懒加载模型；失败返回 (None, 错误字符串) 不抛出到服务进程。"""
    if name in _models:
        return _models[name]
    with _model_lock:
        if name in _models:
            return _models[name]
        try:
            _models[name] = (builder(), "")
        except Exception as ex:  # noqa: BLE001
            _models[name] = (None, str(ex))
        return _models[name]


def _has_module(name):
    try:
        return importlib.util.find_spec(name) is not None
    except Exception:  # noqa: BLE001
        return False


def _env_off(var):
    return os.environ.get(var, "auto").strip().lower() in ("off", "0", "false", "none", "disabled")


# ----------------------------------------------------------------- 向量（可替换为 BGE）
def _hash_embed(text, dim=384):
    """确定性字符/词混合哈希向量（无模型时的离线回退，不冒充 BGE）。"""
    s = (text or "").lower()
    feats = []
    cjk = re.findall(r"[\u4e00-\u9fff]", s)
    for i, c in enumerate(cjk):
        feats.append("c:" + c)
        if i + 1 < len(cjk):
            feats.append("b:" + cjk[i] + cjk[i + 1])
    for w in re.findall(r"[a-z0-9_+\-\\^{}()\[\]]+", s):
        feats.append("w:" + w)
    if not feats:
        feats = ["raw:" + s]
    vec = [0.0] * dim
    for f in feats:
        h = hashlib.sha256(f.encode("utf-8")).digest()
        for k in range(4):
            idx = int.from_bytes(h[k * 4:k * 4 + 4], "little") % dim
            sign = 1.0 if (h[(k * 4 + 17) % len(h)] & 1) else -1.0
            vec[idx] += sign
    norm = math.sqrt(sum(v * v for v in vec)) or 1.0
    return [round(v / norm, 6) for v in vec]


def get_embedder():
    if DEMO or os.environ.get("SM_EMBED_BACKEND", "auto").lower() == "hash":
        return None, "demo/hash"
    model_dir = os.environ.get("SM_EMBED_MODEL") or os.path.join(MODELS_DIR, "bge-small-zh-v1.5")
    model_ref = model_dir if os.path.isdir(model_dir) else (os.environ.get("SM_EMBED_MODEL") or "BAAI/bge-small-zh-v1.5")

    def build():
        from sentence_transformers import SentenceTransformer  # type: ignore
        dinfo = resolve_torch_device()
        device = dinfo.get("device", "cpu")
        m = SentenceTransformer(model_ref, device=device)
        return (m, model_ref, device)

    m, err = _lazy("embed", build)
    if m is None:
        return None, err
    return m, ""


def embed_text(text):
    wrap, err = get_embedder()
    if wrap is not None:
        try:
            m, ref, device = wrap
            v = m.encode([text or ""], normalize_embeddings=True)[0]
            name = os.path.basename(ref.rstrip("/\\")) or ref
            return {"ok": True, "vector": [float(x) for x in v], "model": name, "dim": len(v), "fallback": False, "engine": "sentence-transformers", "device": device}
        except Exception as ex:  # noqa: BLE001
            err = str(ex)
    return {"ok": True, "vector": _hash_embed(text), "model": "studymoon-hash-zh-py-v1", "dim": 384, "fallback": True, "engine": "hash-fallback", "note": "未启用 BGE 模型：" + (err or "hash 模式")}


# ----------------------------------------------------------------- 图像预处理
def decode_image(image_b64):
    from PIL import Image  # type: ignore
    b64 = image_b64 or ""
    b64 = re.sub(r"^\s*data:image/[^;]+;base64,", "", b64.strip(), flags=re.I)
    raw = base64.b64decode(b64)
    return Image.open(io.BytesIO(raw)).convert("RGB")


def prepare_image(img, enabled=True):
    """小图放大 + 低对比度增强；返回 (新图, 预处理说明列表)。"""
    flags = []
    if not enabled:
        return img, flags
    try:
        from PIL import Image, ImageEnhance, ImageOps  # type: ignore
        w, h = img.size
        long_side = max(w, h) or 1
        if long_side < 900:
            scale = min(2.0, 1600.0 / long_side)
            if scale > 1.05:
                img = img.resize((max(1, int(round(w * scale))), max(1, int(round(h * scale)))), Image.LANCZOS)
                flags.append("upscale_x%.2f" % scale)
        elif long_side > 2800:
            scale = 2800.0 / long_side
            img = img.resize((max(1, int(round(w * scale))), max(1, int(round(h * scale)))), Image.LANCZOS)
            flags.append("downscale_x%.2f" % scale)
        try:
            import numpy as np  # type: ignore
            gray = img.convert("L")
            arr = np.asarray(gray, dtype=np.float32)
            p5, p95 = np.percentile(arr, [5, 95])
            if p95 - p5 < 95:
                auto = ImageOps.autocontrast(gray, cutoff=0.5)
                auto_rgb = Image.merge("RGB", (auto, auto, auto))
                img = Image.blend(img, auto_rgb, 0.45)
                img = ImageEnhance.Contrast(img).enhance(1.08)
                flags.append("contrast")
                try:
                    from PIL import ImageFilter  # type: ignore
                    img = img.filter(ImageFilter.UnsharpMask(radius=1.2, percent=70, threshold=3))
                    flags.append("unsharp")
                except Exception:  # noqa: BLE001
                    pass
        except Exception:  # noqa: BLE001
            pass
    except Exception as ex:  # noqa: BLE001
        flags.append("preprocess-skipped:" + str(ex)[:30])
    return img, flags


# ----------------------------------------------------------------- OCR 后端
def _ocr_backend_pref():
    return os.environ.get("SM_OCR_BACKEND", "auto").strip().lower() or "auto"


def get_ocr_backend():
    """返回 ((kind, name, model, inst), err) 或 (None, err)。支持 rapidocr / paddleocr。"""
    if DEMO or _env_off("SM_OCR_BACKEND"):
        return None, "demo/off"

    def build():
        pref = _ocr_backend_pref()
        errors = []
        order = []
        if pref in ("auto", "rapidocr", "rapidocr-onnxruntime"):
            order.append("rapidocr")
        if pref in ("auto", "paddle", "paddleocr"):
            order.append("paddleocr")
        if pref in ("fusion", "multi", "best", "rapidocr+paddle", "paddle+rapidocr"):
            order = ["rapidocr", "paddleocr"]

        def build_one(kind):
            if kind == "rapidocr":
                from rapidocr_onnxruntime import RapidOCR  # type: ignore
                try:
                    inst = RapidOCR(intra_op_num_threads=CPU_THREADS, inter_op_num_threads=1)
                except Exception:
                    inst = RapidOCR()
                return {"kind": "rapidocr", "name": "rapidocr-onnxruntime", "model": "PP-OCRv4 (ONNX)", "inst": inst}
            from paddleocr import PaddleOCR  # type: ignore
            inst = None
            try:
                inst = PaddleOCR(use_angle_cls=True, lang="ch", show_log=False)
            except Exception:  # noqa: BLE001
                try:
                    inst = PaddleOCR(lang="ch", use_doc_orientation_classify=False, use_doc_unwarping=False, use_textline_orientation=True)
                except Exception:  # noqa: BLE001
                    inst = PaddleOCR(lang="ch")
            return {"kind": "paddleocr", "name": "paddleocr", "model": "PP-OCR (PaddleOCR)", "inst": inst}

        if not order:
            raise RuntimeError("未知的 SM_OCR_BACKEND=" + pref)
        if pref in ("fusion", "multi", "best", "rapidocr+paddle", "paddle+rapidocr"):
            insts = []
            for kind in order:
                try:
                    insts.append(build_one(kind))
                except Exception as ex:  # noqa: BLE001
                    errors.append(kind + ": " + str(ex))
            if not insts:
                raise RuntimeError("; ".join(errors))
            names = [x["name"] for x in insts]
            models = [x["model"] for x in insts]
            return {"kind": "fusion", "name": "fusion(" + "+".join(names) + ")", "model": " + ".join(models), "inst": insts}
        for kind in order:
            try:
                return build_one(kind)
            except Exception as ex:  # noqa: BLE001
                errors.append(kind + ": " + str(ex))
        raise RuntimeError("; ".join(errors))

    wrap, err = _lazy("ocr", build)
    return wrap, err


def _looks_box(obj):
    if not isinstance(obj, (list, tuple)) or len(obj) < 4:
        return False
    first = obj[0]
    if isinstance(first, (list, tuple)):
        return True
    try:
        float(first)
        return len(obj) in (4, 8)
    except Exception:  # noqa: BLE001
        return False


def _collect_detections(obj, out):
    """兼容 RapidOCR 与 PaddleOCR 2.x / 3.x 的不同返回结构，收集 (box, text, score)。"""
    if obj is None:
        return
    if isinstance(obj, dict):
        texts = obj.get("rec_texts") or obj.get("texts")
        if isinstance(texts, (list, tuple)):
            scores = obj.get("rec_scores") or obj.get("scores") or []
            polys = obj.get("rec_polys") or obj.get("dt_polys") or obj.get("polys") or obj.get("boxes") or []
            for i, t in enumerate(texts):
                pol = polys[i] if i < len(polys) else None
                try:
                    sc = float(scores[i]) if i < len(scores) else 0.8
                except Exception:  # noqa: BLE001
                    sc = 0.8
                out.append((pol, str(t), sc))
            return
        if "res" in obj and obj.get("res") is not obj:
            _collect_detections(obj.get("res"), out)
        j = obj.get("json")
        if j is not None and j is not obj:
            _collect_detections(j, out)
        return
    if isinstance(obj, (list, tuple)):
        if len(obj) in (2, 3) and _looks_box(obj[0]):
            box = obj[0]
            if isinstance(obj[1], str):
                # RapidOCR: [box, "text", 0.98]
                try:
                    score = float(obj[2]) if len(obj) > 2 else 0.8
                except Exception:  # noqa: BLE001
                    score = 0.8
                out.append((box, obj[1], score))
                return
            if isinstance(obj[1], (list, tuple)) and len(obj[1]) >= 1 and isinstance(obj[1][0], str):
                # PaddleOCR 2.x: [box, ("text", 0.98)]
                txt = obj[1][0]
                try:
                    score = float(obj[1][1]) if len(obj[1]) > 1 else 0.8
                except Exception:  # noqa: BLE001
                    score = 0.8
                out.append((box, txt, score))
                return
        for it in obj:
            _collect_detections(it, out)
        return
    j = getattr(obj, "json", None)
    if callable(j):
        try:
            j = j()
        except Exception:  # noqa: BLE001
            j = None
    if isinstance(j, dict):
        _collect_detections(j, out)
        return
    res_attr = getattr(obj, "res", None)
    if res_attr is not None and res_attr is not obj:
        _collect_detections(res_attr, out)


def _box_to_rect(box, img_w=0, img_h=0):
    """把 4 点多边形 / [x1,y1,x2,y2] / 扁平 8 元素转成 (x, y, w, h)。"""
    if box is None:
        return 0.0, 0.0, 0.0, 0.0
    try:
        if hasattr(box, "tolist"):
            box = box.tolist()
        if isinstance(box, (list, tuple)) and len(box) == 4 and not isinstance(box[0], (list, tuple)):
            nums = [float(v) for v in box]
            return nums[0], nums[1], max(0.0, nums[2] - nums[0]), max(0.0, nums[3] - nums[1])
        if isinstance(box, (list, tuple)) and len(box) == 8 and not isinstance(box[0], (list, tuple)):
            xs = [float(box[i]) for i in range(0, 8, 2)]
            ys = [float(box[i]) for i in range(1, 8, 2)]
            return min(xs), min(ys), max(xs) - min(xs), max(ys) - min(ys)
        xs, ys = [], []
        for p in box:
            if isinstance(p, (list, tuple)) and len(p) >= 2:
                xs.append(float(p[0])); ys.append(float(p[1]))
            elif hasattr(p, "tolist"):
                q = p.tolist(); xs.append(float(q[0])); ys.append(float(q[1]))
        if xs and ys:
            return min(xs), min(ys), max(xs) - min(xs), max(ys) - min(ys)
    except Exception:  # noqa: BLE001
        pass
    return 0.0, 0.0, 0.0, 0.0


def _group_lines(raw_items, img_w=0, img_h=0):
    """按阅读顺序将 OCR 检测框合并成行，返回 (lines, boxes)。"""
    items = []
    for box, txt, score in raw_items:
        t = (txt or "").strip()
        if not t:
            continue
        x, y, w, h = _box_to_rect(box, img_w, img_h)
        items.append({"text": t, "confidence": round(max(0.0, min(1.0, score)), 4), "x": round(x, 1), "y": round(y, 1), "w": round(w, 1), "h": round(h, 1)})
    if not items:
        return [], []
    items.sort(key=lambda b: (b["y"] + b["h"] / 2.0, b["x"]))
    rows = []
    for it in items:
        cy = it["y"] + max(1.0, it["h"]) / 2.0
        placed = False
        for row in rows:
            if abs(cy - row["cy"]) <= max(6.0, 0.55 * max(it["h"], row["h"], 1.0)):
                row["items"].append(it)
                n = len(row["items"])
                row["cy"] = (row["cy"] * (n - 1) + cy) / n
                row["h"] = max(row["h"], it["h"])
                placed = True
                break
        if not placed:
            rows.append({"cy": cy, "h": it["h"], "items": [it]})
    rows.sort(key=lambda r: r["cy"])
    lines, boxes = [], []
    for li, row in enumerate(rows):
        row_items = sorted(row["items"], key=lambda b: b["x"])
        pieces = []
        prev = None
        for it in row_items:
            if prev is not None:
                gap = it["x"] - (prev["x"] + prev["w"])
                if gap > max(prev["h"], it["h"], 1.0) * 0.55:
                    pieces.append("  ")
                elif prev["text"][-1:].isascii() and it["text"][:1].isascii():
                    pieces.append(" ")
            pieces.append(it["text"])
            prev = it
        line_text = "".join(pieces).strip()
        if not line_text:
            continue
        x0 = min(it["x"] for it in row_items); y0 = min(it["y"] for it in row_items)
        x1 = max(it["x"] + it["w"] for it in row_items); y1 = max(it["y"] + it["h"] for it in row_items)
        weights = [max(1, len(it["text"])) for it in row_items]
        conf = sum(it["confidence"] * wt for it, wt in zip(row_items, weights)) / float(sum(weights) or 1)
        lines.append({"text": line_text, "confidence": round(conf, 4), "x": round(x0, 1), "y": round(y0, 1), "w": round(x1 - x0, 1), "h": round(y1 - y0, 1), "boxCount": len(row_items)})
        for it in row_items:
            b = dict(it); b["line"] = li
            boxes.append(b)
    return lines, boxes


def _ocr_once(wrap, arr, img):
    raw = None
    if wrap["kind"] == "rapidocr":
        raw, _elapse = wrap["inst"](arr)
    else:
        try:
            raw = wrap["inst"].ocr(arr)
        except Exception:  # noqa: BLE001
            raw = wrap["inst"].predict(arr)
    dets = []
    _collect_detections(raw, dets)
    lines, boxes = _group_lines(dets, img.size[0], img.size[1])
    text = "\n".join(ln["text"] for ln in lines)
    if lines:
        total_w = sum(max(1, len(ln["text"])) for ln in lines)
        confidence = sum(ln["confidence"] * max(1, len(ln["text"])) for ln in lines) / float(total_w or 1)
    else:
        confidence = 0.0
    return {"engine": wrap["name"], "model": wrap.get("model", ""), "text": text, "confidence": confidence,
            "lines": lines, "boxes": boxes, "detected": len(dets), "kind": wrap.get("kind", "")}


def _norm_line(s):
    return re.sub(r"\s+", "", s or "").lower()


def _line_close(a, b):
    try:
        from difflib import SequenceMatcher
        return SequenceMatcher(None, _norm_line(a), _norm_line(b)).ratio() >= 0.72
    except Exception:  # noqa: BLE001
        na, nb = _norm_line(a), _norm_line(b)
        return bool(na and nb and (na in nb or nb in na))


def _fuse_ocr_results(results):
    """双引擎融合：按置信度×文本覆盖选主结果，再把另一引擎中高置信且主结果没有的行补到末尾。"""
    def score(r):
        text_len = len(r.get("text") or "")
        return float(r.get("confidence") or 0) * (0.62 + 0.38 * min(1.0, text_len / 360.0)) + min(0.08, len(r.get("lines") or []) * 0.006)
    ranked = sorted(results, key=score, reverse=True)
    primary = ranked[0]
    out_lines = list(primary.get("lines") or [])
    out_boxes = list(primary.get("boxes") or [])
    extras = []
    base_y = max([float(b.get("y", 0)) + float(b.get("h", 0)) for b in out_boxes] or [0.0]) + 8.0
    for other in ranked[1:]:
        added = 0
        for i, ln in enumerate(other.get("lines") or []):
            txt = (ln.get("text") or "").strip()
            if not txt or float(ln.get("confidence") or 0) < 0.72:
                continue
            if any(_line_close(txt, x.get("text", "")) for x in out_lines):
                continue
            bx = dict((other.get("boxes") or [{}])[min(i, max(0, len(other.get("boxes") or []) - 1))] or {})
            bx["text"] = txt; bx["confidence"] = ln.get("confidence"); bx["y"] = base_y + i * 30.0; bx["line"] = len(out_lines); bx["fusionSource"] = other.get("engine", "")
            out_boxes.append(bx); out_lines.append({"text": txt, "confidence": ln.get("confidence"), "x": bx.get("x", 10.0), "y": bx.get("y", 0.0), "w": bx.get("w", 400.0), "h": bx.get("h", 24.0), "boxCount": 1, "fusionSource": other.get("engine", "")})
            extras.append(txt); added += 1
        base_y += added * 30.0 + 8.0
    text = "\n".join(ln["text"] for ln in out_lines)
    total_w = sum(max(1, len(ln["text"])) for ln in out_lines)
    conf = sum(float(ln.get("confidence") or 0) * max(1, len(ln["text"])) for ln in out_lines) / float(total_w or 1) if out_lines else 0.0
    return {"ok": True, "engine": "fusion(" + " + ".join(r["engine"] for r in ranked) + ")", "model": " + ".join(r.get("model", "") for r in ranked),
            "text": text, "raw": primary.get("text", ""), "confidence": round(conf, 4), "boxes": out_boxes, "lines": out_lines,
            "tables": [], "detected": sum(int(r.get("detected") or 0) for r in results),
            "engines": [{"engine": r["engine"], "model": r.get("model", ""), "confidence": round(float(r.get("confidence") or 0), 4), "lines": len(r.get("lines") or []), "textLength": len(r.get("text") or ""), "score": round(score(r), 4)} for r in ranked],
            "fusion": {"primary": primary["engine"], "extraLines": len(extras), "extras": extras[:8], "mode": "confidence-coverage + line complement"}}


def run_ocr(body):
    if DEMO:
        text = body.get("demoText") or "示例题目：2H2 + O2 -> 2H2O\nA. 化合反应  B. 分解反应"
        lines = [{"text": x, "confidence": 0.91, "x": 10.0, "y": 10.0 + i * 40.0, "w": 420.0, "h": 24.0, "boxCount": 1} for i, x in enumerate(text.split("\n"))]
        boxes = [{"text": ln["text"], "confidence": 0.91, "x": ln["x"], "y": ln["y"], "w": ln["w"], "h": ln["h"], "line": i} for i, ln in enumerate(lines)]
        return {"ok": True, "engine": "studymoon-demo-ocr", "model": "demo", "text": text, "raw": text, "confidence": 0.91,
                "boxes": boxes, "lines": lines, "tables": [], "preprocessed": [], "demo": True}
    wrap, err = get_ocr_backend()
    if wrap is None:
        return {"ok": False, "error": "OCR 模型不可用：" + (err or "未安装 rapidocr-onnxruntime / paddleocr") + "。请执行 python setup_service.py（或 pip install -r requirements.txt），或使用 --demo 做协议冒烟。"}
    if not body.get("imageBase64"):
        return {"ok": False, "error": "缺少 imageBase64"}
    try:
        import numpy as np  # type: ignore
        img = decode_image(body["imageBase64"])
        img, flags = prepare_image(img, body.get("preprocess", True) is not False)
        arr = np.array(img)[:, :, ::-1]  # RGB -> BGR
        if wrap["kind"] == "fusion":
            results = []
            errors = []
            for sub in wrap.get("inst") or []:
                try:
                    results.append(_ocr_once(sub, arr, img))
                except Exception as ex:  # noqa: BLE001
                    errors.append(sub.get("name", "?") + ": " + str(ex))
            if not results:
                return {"ok": False, "error": "双引擎 OCR 全部失败：" + "; ".join(errors)}
            fused = _fuse_ocr_results(results)
            fused["preprocessed"] = flags
            fused["fusionErrors"] = errors
            return fused
        one = _ocr_once(wrap, arr, img)
        return {"ok": True, "engine": one["engine"], "model": one["model"], "text": one["text"], "raw": one["text"],
                "confidence": round(one["confidence"], 4), "boxes": one["boxes"], "lines": one["lines"],
                "tables": [], "preprocessed": flags, "detected": one["detected"]}
    except Exception as ex:  # noqa: BLE001
        return {"ok": False, "error": "OCR 失败：" + str(ex)}


# ----------------------------------------------------------------- 版面启发式（真实可用）
OPT_RE = re.compile(r"(?<![A-Za-z])([A-D])[\.、．:：]\s*")


def _text_from_boxes(boxes):
    if not isinstance(boxes, list) or not boxes:
        return ""
    items = []
    for b in boxes:
        if not isinstance(b, dict):
            continue
        t = str(b.get("text") or "").strip()
        if not t:
            continue
        try:
            items.append((float(b.get("x", 0)), float(b.get("y", 0)), float(b.get("w", 0)), float(b.get("h", 0)), t))
        except Exception:  # noqa: BLE001
            items.append((0.0, 0.0, 0.0, 0.0, t))
    items.sort(key=lambda z: (z[1] + max(1.0, z[3]) / 2.0, z[0]))
    rows = []
    for x, y, w, h, t in items:
        cy = y + max(1.0, h) / 2.0
        if rows and abs(cy - rows[-1]["cy"]) <= max(6.0, 0.55 * max(h, rows[-1]["h"], 1.0)):
            rows[-1]["items"].append((x, max(1.0, w), max(1.0, h), t)); rows[-1]["h"] = max(rows[-1]["h"], h)
            n = len(rows[-1]["items"]); rows[-1]["cy"] = (rows[-1]["cy"] * (n - 1) + cy) / n
        else:
            rows.append({"cy": cy, "h": h, "items": [(x, max(1.0, w), max(1.0, h), t)]})
    out = []
    for r in rows:
        pieces, prev_end, prev_h, prev_t = [], None, 0.0, ""
        for x, w, h, t in sorted(r["items"], key=lambda z: z[0]):
            if prev_end is not None:
                gap = x - prev_end
                if gap > max(prev_h, h, 1.0) * 0.55:
                    pieces.append("  ")
                elif prev_t[-1:].isascii() and t[:1].isascii():
                    pieces.append(" ")
            pieces.append(t); prev_end = x + w; prev_h = h; prev_t = t
        out.append("".join(pieces).strip())
    return "\n".join(x for x in out if x)


SUBJECT_RULES = [
    ("化学", r"化学|离子|电极|配体|配合物|配位|杂化|溶液|摩尔|氧化|还原|反应|\[[A-Z][a-z]?\(|H2O|CO2|O2|NaCl|Zn|Cu2\+|Fe3\+|pH|平衡常数", []),
    ("数学", r"函数|方程|导数|微分|积分|数列|几何|概率|期望|方差|向量|矩阵|特征值|sin|cos|log|lim|∑|∫", ["极限与微积分", "线性代数", "概率统计", "解析几何", "微分方程"]),
    ("物理", r"速度|加速度|电场|磁场|电路|电阻|功率|动能|势能|动量|力学|透镜|电压|洛伦兹|安培|热力学|光电效应|磨损", ["力学", "电磁学", "振动与波", "热学", "近代物理"]),
    ("生物", r"细胞|DNA|RNA|基因|光合|呼吸|酶|蛋白|遗传|染色体|生态|组织|免疫|抗原|激素|反射弧", ["细胞与代谢", "遗传与进化", "稳态与调节", "生态学"]),
    ("英语", r"grammar|clause|tense|passive|relative clause|vocabulary|reading comprehension|writing|translation|英语|作文|写作|完形|语法|词汇|从句|时态|语态|非谓语|虚拟语气|定语从句|阅读理解|翻译", ["语法与句法", "时态与语态", "非谓语与情态", "词汇与搭配", "阅读理解", "写作与翻译"]),
    ("语文", r"文言文|文言|古诗|诗歌|鉴赏|修辞|成语|病句|议论文|散文|小说|记叙文|说明文|字音|字形|默写|通假字", ["古诗文阅读", "现代文阅读", "语言文字运用", "写作与论证"]),
    ("政治", r"经济生活|政治与法治|哲学|文化生活|国际政治|宏观调控|财政政策|货币政策|全国人大|政协|依法治国|唯物论|辩证法|历史唯物主义|合同|侵权|诉讼", ["经济与社会", "政治与法治", "哲学与文化", "当代国际政治与经济", "法律与生活"]),
    ("历史", r"古代史|近代史|现代史|鸦片战争|辛亥革命|五四运动|抗日战争|改革开放|工业革命|文艺复兴|新航路|启蒙运动|十月革命|冷战|科举制|郡县制|史料", ["中国古代史", "中国近现代史", "世界史", "史料实证"]),
    ("地理", r"大气|气压带|风带|气候|季风|洋流|水循环|地貌|板块|等高线|地形|土壤|植被|自然带|人口|城市化|区位|荒漠化|GIS|遥感", ["自然地理", "人文地理", "区域地理", "地理信息技术"]),
    ("计算机", r"算法|复杂度|递归|链表|二叉树|哈希|排序|动态规划|TCP|UDP|HTTP|路由|进程|线程|死锁|数据库|SQL|补码|寄存器|面向对象", ["数据结构与算法", "计算机网络", "操作系统", "数据库", "计算机组成", "编程语言"]),
    ("专业课", r"机械设计|材料力学|理论力学|齿轮|轴强度|校核|应力|应变|电路分析|模拟电子|数字电子|信号与系统|自动控制|传递函数|PID|工程热力学|流体力学|传热学|微观经济学|宏观经济学|管理学|会计学|运筹学", ["机械与材料", "电子电气与信号", "经济管理", "工程热物理与流体"]),
]


# V10.8-M：与前端 subjects.js 章节规则对齐的关键词回退（正则）
CHAPTER_RULES = {
    "化学": [("配位化学", r"配合物|配位|配体|中心离子|配离子|内轨|外轨|晶体场|分裂能|CFSE"), ("物质结构", r"杂化|电子排布|电子构型|原子轨道|分子轨道|VSEPR|价层电子对|轨道|能级|波函数"), ("化学原理", r"化学平衡|平衡常数|勒夏特列|转化率|电化学|原电池|电解|电极|能斯特|氧化还原|热化学|焓|熵|吉布斯|反应速率|活化能|pH|水解|溶度积"), ("有机化学", r"有机|官能团|同分异构|烃|醇|醛|酮|羧酸|酯|苯|加聚|缩聚"), ("元素化学", r"元素周期|主族|过渡金属|卤素|碱金属|碱土金属|稀有气体|氮族|氧族|碳族"), ("化学实验", r"实验|滴定|蒸馏|萃取|除杂|检验|误差|NMR|红外|质谱|XRD|色谱")],
    "数学": [("极限与微积分", r"极限|导数|微分|积分|级数|泰勒|洛必达|偏导|连续|中值定理"), ("线性代数", r"矩阵|行列式|特征值|特征向量|线性方程组|向量|秩"), ("概率统计", r"概率|期望|方差|分布|正态|贝叶斯|条件概率|统计|回归|假设检验"), ("解析几何", r"解析几何|圆锥曲线|椭圆|双曲线|抛物线|直线|圆"), ("微分方程", r"微分方程|通解|特解|傅里叶|拉普拉斯")],
    "物理": [("力学", r"受力|牛顿|速度|加速度|动量|动能|势能|功|机械能|圆周运动|万有引力|磨损|摩擦"), ("电磁学", r"电场|磁场|电路|电阻|电容|电流|电压|洛伦兹|安培|法拉第|电磁感应|交流电"), ("振动与波", r"振动|波动|波的|干涉|衍射|折射|反射|透镜|多普勒|简谐"), ("热学", r"热力学|温度|内能|理想气体|压强|分子动理论|熵"), ("近代物理", r"光电效应|相对论|量子|原子核|衰变|波粒二象性|能级")],
    "生物": [("细胞与代谢", r"细胞|细胞器|光合|呼吸|酶|ATP|膜|代谢"), ("遗传与进化", r"DNA|RNA|基因|遗传|染色体|减数|有丝|突变|进化|基因型"), ("稳态与调节", r"稳态|调节|激素|神经|反射弧|免疫|抗原|血糖|体温|水盐"), ("生态学", r"生态|种群|群落|食物链|能量流动|物质循环|环境")],
    "英语": [("语法与句法", r"grammar|clause|从句|句子成分|定语|状语|宾语|主语"), ("时态与语态", r"tense|时态|语态|passive|完成时|进行时"), ("非谓语与情态", r"non-finite|infinitive|gerund|participle|非谓语|不定式|动名词|分词|情态|虚拟语气|subjunctive"), ("词汇与搭配", r"vocabulary|单词|词性|固定搭配|短语|phrase"), ("阅读理解", r"reading|阅读|完形"), ("写作与翻译", r"writing|translation|写作|翻译|作文|composition")],
    "语文": [("古诗文阅读", r"文言|古诗|诗歌|鉴赏|默写|通假字|实词|虚词"), ("现代文阅读", r"现代文|散文|小说|记叙文|说明文|议论文|论述类|文学类"), ("语言文字运用", r"字音|字形|成语|病句|修辞|标点|衔接|语用"), ("写作与论证", r"写作|作文|论证|立意|素材")],
    "政治": [("经济与社会", r"经济生活|经济与社会|宏观调控|财政|货币|市场|消费|生产|分配|高质量发展"), ("政治与法治", r"政治与法治|全国人大|政协|依法治国|法治|政府|党|民主|公民"), ("哲学与文化", r"哲学|唯物论|辩证法|历史唯物主义|认识论|文化|价值观"), ("当代国际政治与经济", r"国际政治|国际关系|联合国|外交|主权|世界多极化|经济全球化"), ("法律与生活", r"合同|侵权|诉讼|民事|刑事|婚姻|继承|劳动法")],
    "历史": [("中国古代史", r"古代史|先秦|秦汉|隋唐|宋元|明清|科举制|郡县制|分封制|宗法"), ("中国近现代史", r"近代史|鸦片战争|辛亥革命|五四运动|抗日战争|解放战争|改革开放|新中国"), ("世界史", r"世界史|古希腊|罗马|文艺复兴|新航路|启蒙运动|工业革命|十月革命|冷战|世界大战"), ("史料实证", r"史料|实证|唯物史观|历史解释|时空观念")],
    "地理": [("自然地理", r"大气|气压带|风带|气候|季风|洋流|水循环|地貌|板块|等高线|地形|土壤|植被|自然带"), ("人文地理", r"人口|城市化|城市|农业|工业|区位|交通|产业|文化地理"), ("区域地理", r"区域|中国地理|世界地理|流域|荒漠化|水土流失|区域发展"), ("地理信息技术", r"GIS|遥感|RS|GPS|北斗|地理信息")],
    "计算机": [("数据结构与算法", r"算法|复杂度|递归|链表|二叉树|哈希|排序|动态规划|栈|队列|图论"), ("计算机网络", r"TCP|UDP|HTTP|路由|IP|DNS|子网|传输层|网络层"), ("操作系统", r"进程|线程|死锁|调度|内存管理|文件系统|操作系统"), ("数据库", r"数据库|SQL|范式|事务|索引|关系模型"), ("计算机组成", r"补码|寄存器|指令|CPU|Cache|流水线|总线"), ("编程语言", r"面向对象|继承|多态|封装|指针|编译|解释器|泛型")],
    "专业课": [("机械与材料", r"机械设计|材料力学|理论力学|强度|刚度|齿轮|轴|应力|应变"), ("电子电气与信号", r"电路分析|模拟电子|数字电子|信号与系统|自动控制|传递函数|PID|运放|滤波"), ("经济管理", r"微观经济学|宏观经济学|管理学|会计学|运筹学|财务|营销|博弈"), ("工程热物理与流体", r"工程热力学|流体力学|传热学|导热|对流|辐射|伯努利|雷诺数")]
}

def _guess_chapter(subject, text):
    for ch, pat in CHAPTER_RULES.get(subject, []):
        if re.search(pat, text or "", re.I):
            return ch
    return "未分类"

def _guess_subject_detail(text):
    t = text or ""
    hits = []
    for idx, (name, pat, chapters) in enumerate(SUBJECT_RULES):
        matches = re.findall(pat, t, re.I)
        if matches:
            score = len(matches) + sum(min(2, len(m)) * 0.15 for m in matches if isinstance(m, str))
            hits.append((score, idx, name, chapters, matches[:5]))
    if not hits:
        return {"subject": "其他", "confidence": 0.2, "candidates": [], "chapter": "未分类", "keywords": []}
    hits.sort(key=lambda x: (-x[0], x[1]))
    best = hits[0]
    second = hits[1][0] if len(hits) > 1 else 0
    conf = max(0.3, min(0.99, 0.42 + 0.14 * min(best[0], 3) + 0.1 * min(best[0] - second, 3)))
    chapter = _guess_chapter(best[2], t)
    if chapter == "未分类" and best[3]:
        for ch in best[3]:
            if ch in t or any(tok in t for tok in ch.replace("与", " ").replace("和", " ").split()):
                chapter = ch; break
    if chapter == "未分类" and best[3]:
        chapter = best[3][0]
    return {"subject": best[2], "confidence": round(conf, 2), "candidates": [{"subject": h[2], "score": round(h[0], 2), "keywords": h[4]} for h in hits[:4]], "chapter": chapter, "keywords": best[4]}


def _guess_subject(text):
    return _guess_subject_detail(text)["subject"]


def analyze_layout(text, boxes=None):
    raw = (text or "").strip()
    if not raw and boxes:
        raw = _text_from_boxes(boxes)
    lines = [l.strip() for l in re.split(r"\r?\n", raw) if l.strip()]
    answer_like = re.compile(r"^(我的答案|正确答案|答案|解析|知识点|追问|易错|变式|考点|分析)\s*[：:]")
    opt_line = re.compile(r"^(?:[A-D])[\.、．:：]\s*")
    flat = "\n".join(l for l in lines if not answer_like.match(l))
    opts = []
    marks = []
    for m in OPT_RE.finditer(flat):
        marks.append((m.group(1), m.start(1), m.end()))
    for i, (label, st, en) in enumerate(marks):
        end = marks[i + 1][1] if i + 1 < len(marks) else len(flat)
        body = flat[en:end].strip()
        if body:
            opts.append({"label": label, "text": body})
    stem = flat
    if marks:
        stem = flat[:marks[0][1]].strip()
    stem = re.sub(r"^\s*\d+\s*[\.、．]\s*", "", stem).strip() or flat

    def find_section(regex, multiline=False):
        out = []
        for i, l in enumerate(lines):
            m = re.match(regex, l)
            if not m:
                continue
            head = (m.group(1) or "").strip()
            if head:
                out.append(head)
            while multiline and i + 1 < len(lines):
                nxt = lines[i + 1]
                if answer_like.match(nxt) or opt_line.match(nxt):
                    break
                out.append(nxt)
                i += 1
            break
        return " ".join(x.strip() for x in out if x.strip())

    user_answer = find_section(r"^我的答案\s*[：:]\s*(.*)$")
    correct_answer = find_section(r"^(?:正确答案|答案)\s*[：:]\s*(.*)$")
    analysis = find_section(r"^解析\s*[：:]\s*(.*)$", multiline=True)
    kp_raw = find_section(r"^知识点\s*[：:]\s*(.*)$")
    kps = [x.strip() for x in re.split(r"[，,、;；]+", kp_raw) if x.strip()]
    mistakes = []
    for l in lines:
        if re.match(r"^易错\s*[：:]", l):
            mistakes.extend([x.strip() for x in re.split(r"[；;]", re.sub(r"^易错\s*[：:]\s*", "", l)) if x.strip()])
    follow = []
    for l in lines:
        if re.match(r"^追问\s*[：:]", l):
            follow.append(re.sub(r"^追问\s*[：:]\s*", "", l).strip())
    detail = _guess_subject_detail(raw)
    return {
        "ok": True, "engine": "studymoon-layout-heuristic-v3", "version": VERSION,
        "stem": stem, "options": opts, "optionCount": len(opts),
        "userAnswer": user_answer, "correctAnswer": correct_answer, "analysis": analysis,
        "knowledgePoints": kps, "mistakes": mistakes, "followUps": follow,
        "subject": detail["subject"], "chapter": detail["chapter"], "subjectConfidence": detail["confidence"],
        "subjectCandidates": detail["candidates"], "subjectKeywords": detail["keywords"], "formulas": [],
        "readingOrder": bool(boxes), "sourceTextLength": len(raw),
    }


# ----------------------------------------------------------------- 公式
_SUB_MAP = str.maketrans("₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎", "0123456789+-=()")
_SUP_MAP = str.maketrans("⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾", "0123456789+-=()")


def _unicode_scripts_to_latex(t):
    def sub(m):
        return "_{" + m.group(0).translate(_SUB_MAP) + "}"

    def sup(m):
        return "^{" + m.group(0).translate(_SUP_MAP) + "}"

    t = re.sub(r"[₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎]+", sub, t)
    t = re.sub(r"[⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾]+", sup, t)
    return t


def simple_formula_latex(s):
    t = (s or "").strip()
    if not t:
        return ""
    # 保护已写好的 LaTeX 片段，避免二次转换
    guarded = []
    def hold(m):
        guarded.append(m.group(0))
        return "\x00%d\x00" % (len(guarded) - 1)
    t = re.sub(r"\\(?:ce|mathrm|text)\{[^{}]*(?:\{[^{}]*\}[^{}]*)*\}", hold, t)
    t = _unicode_scripts_to_latex(t)
    t = t.replace("->", r"\to ").replace("→", r"\to ").replace("⇌", r"\rightleftharpoons ").replace("<=>", r"\rightleftharpoons ")
    t = t.replace("△", r"\triangle ").replace("°C", r"^{\circ}\mathrm{C}")

    def hold_latex(val):
        guarded.append(val)
        return "\x00%d\x00" % (len(guarded) - 1)

    # 单原子离子电荷：Fe3+ / Cu2+ / Zn2+（先保护，避免被当成下标）
    t = re.sub(r"(?<![A-Za-z])([A-Z][a-z]?)(\d+)([+-])(?![A-Za-z0-9])", lambda m: hold_latex(m.group(1) + "^{" + m.group(2) + m.group(3) + "}"), t)
    # 方括号/圆括号后的电荷，如 [Ni(CN)4]2- / Fe(CN)63-
    t = re.sub(r"([\])])\s*(\d*)([+-])(?![A-Za-z0-9])", lambda m: hold_latex(m.group(1) + "^{" + (m.group(2) or "") + m.group(3) + "}"), t)
    # 多原子离子电荷：NH4+ / SO42- / CO32-
    t = re.sub(r"(?<=[A-Za-z\)\]])(\d)(\d?[+-])(?![A-Za-z0-9])", lambda m: "_{" + m.group(1) + "}^{" + m.group(2) + "}", t)
    # 电子 e- / e+
    t = re.sub(r"(?<![A-Za-z])e([+-])(?![A-Za-z0-9])", lambda m: hold_latex("e^{" + m.group(1) + "}"), t)
    # 幂次：x^2 -> x^{2}（已有 ^{...} 不重复处理）
    t = re.sub(r"\^(?!\{)\s*([0-9]*[+-]?[0-9]*[+-]?)", lambda m: "^{" + m.group(1) + "}" if m.group(1) else "^{}", t)
    # 下划线保持并规范花括号：H_2O -> H_{2}O
    t = re.sub(r"_\s*([A-Za-z0-9+-])", lambda m: "_{" + m.group(1) + "}", t)
    # 化学式元素后的数字转下标（避开行首系数与已处理的上下标）
    t = re.sub(r"(?<=[A-Za-z\)\]])(?<![_^])(\d+)", r"_{\1}", t)
    t = re.sub(r"\s+", " ", t).strip()
    for i, g in enumerate(guarded):
        t = t.replace("\x00%d\x00" % i, g)
    return t


def extract_formula_candidates(text):
    out = []
    seen = set()
    segments = []
    for line in re.split(r"\r?\n|；|;", text or ""):
        cand = line.strip()
        if not cand:
            continue
        if len(cand) <= 80 and re.search(r"->|→|⇌|[A-Z][a-z]?\d|\^|_|\\ce|\\frac|=|[$]|[²³₀₁₂⁺⁻]|\[[A-Z][a-z]?\([^\]]+\]\d*[+-]?", cand):
            segments.append(cand)
        else:
            # 长句子中提取公式样片段
            for m in re.finditer(r"(?:[A-Z][a-z]?\d*[A-Za-z0-9()\[\]]*(?:\s*[+\-]\s*[A-Za-z0-9()\[\]]+)*\s*(?:->|→|⇌|=)\s*[A-Za-z0-9()\[\]+\-^{}]+|\[[A-Z][a-z]?\([^\]]{1,24}\]\d*[+-]?|(?:[A-Z][a-z]?\d+){1,4})", cand):
                seg = m.group(0).strip()
                if len(seg) >= 3:
                    segments.append(seg)
    for cand in segments:
        if len(cand) > 120 or cand in seen:
            continue
        seen.add(cand)
        confirmed = bool(re.search(r"->|→|⇌|=|\^|_|\\ce|\[[A-Z][a-z]?\([^\]]+\]", cand))
        out.append({"original": cand, "latex": simple_formula_latex(cand), "confidence": 0.66 if confirmed else 0.55, "source": "regex-fallback", "needsConfirm": True, "kind": "chem" if re.search(r"[A-Z][a-z]?\d|\[[A-Z]", cand) else "formula"})
    return out[:10]


def get_pix2tex():
    if DEMO or _env_off("SM_FORMULA_BACKEND"):
        return None, "demo/off"

    def build():
        from pix2tex.cli import LatexOCR  # type: ignore
        eng = LatexOCR()
        try:
            dinfo = resolve_torch_device()
            dev = dinfo.get("device", "cpu")
            if hasattr(eng, "args"):
                eng.args.no_cuda = not dev.startswith("cuda")
                eng.args.device = dev
            if dev.startswith("cuda"):
                model = getattr(eng, "model", None)
                if model is not None and hasattr(model, "to"):
                    model.to(dev)
                resizer = getattr(eng, "image_resizer", None)
                if resizer is not None and hasattr(resizer, "to"):
                    resizer.to(dev)
        except Exception as ex:  # noqa: BLE001
            sys.stderr.write("[StudyMoon] pix2tex GPU 初始化失败，继续 CPU：" + str(ex)[:160] + "\n")
        return eng

    m, err = _lazy("formula", build)
    return m, err


def run_formula(body):
    if DEMO:
        return {"ok": True, "engine": "studymoon-demo-formula", "model": "demo", "demo": True,
                "formulas": [{"original": "2H2 + O2 -> 2H2O", "latex": r"2H_{2}+O_{2}\to 2H_{2}O", "confidence": 0.9, "kind": "chem", "source": "demo"}]}
    text = body.get("text") or ""
    formulas = []
    eng, err = get_pix2tex()
    if eng is not None and body.get("imageBase64"):
        try:
            img = decode_image(body["imageBase64"])
            img, _flags = prepare_image(img, True)
            latex = eng(img)
            if latex:
                formulas.append({"original": text.strip(), "latex": str(latex).strip(), "confidence": 0.86, "kind": "formula", "source": "pix2tex"})
        except Exception as ex:  # noqa: BLE001
            err = str(ex)
    regex_cands = extract_formula_candidates(text)
    seen_latex = {f["latex"] for f in formulas}
    for c in regex_cands:
        if c["latex"] not in seen_latex:
            formulas.append(c)
            seen_latex.add(c["latex"])
    if not formulas:
        return {"ok": False, "error": "公式引擎不可用：" + (err or "未安装 pix2tex") + "。请在 StudyMoon 设置页点击「公式强化」一键下载并应用，或使用含公式的 text 走规则回退。"}
    used_pix = any(f.get("source") == "pix2tex" for f in formulas)
    return {"ok": True, "engine": "pix2tex+regex" if used_pix and len(formulas) > 1 else ("pix2tex" if used_pix else "studymoon-formula-regex"),
            "model": "pix2tex" if used_pix else "rule-fallback", "formulas": formulas, "text": text,
            "note": ("pix2tex 结果 + 文本规则候选" if used_pix else "pix2tex 未启用，已按文本规则回退：" + (err or ""))}


# ----------------------------------------------------------------- 手写
def get_trocr():
    if DEMO or _env_off("SM_HANDWRITING_BACKEND"):
        return None, "demo/off"
    local = os.path.join(MODELS_DIR, "trocr-handwritten")
    ref = os.environ.get("SM_TROCR_MODEL") or (local if os.path.isdir(local) else "microsoft/trocr-base-handwritten")

    def build():
        import torch  # type: ignore
        from transformers import TrOCRProcessor, VisionEncoderDecoderModel  # type: ignore
        dinfo = resolve_torch_device()
        dev = dinfo.get("device", "cpu")
        proc = TrOCRProcessor.from_pretrained(ref)
        model = VisionEncoderDecoderModel.from_pretrained(ref)
        model.eval()
        if dev.startswith("cuda"):
            model = model.to(dev)
        return (proc, model, torch, ref, dev)

    m, err = _lazy("trocr", build)
    return m, err


def run_handwriting(body):
    if DEMO:
        return {"ok": True, "engine": "studymoon-demo-trocr", "text": "x^2 + 1 = 0", "latex": "x^{2}+1=0",
                "category": "formula", "confidence": 0.86, "latexCandidates": [{"original": "x^2 + 1 = 0", "latex": "x^{2}+1=0", "score": 0.86, "kind": "formula"}], "demo": True}
    wrap, err = get_trocr()
    if wrap is None:
        return {"ok": False, "error": "手写模型不可用：" + (err or "未安装 transformers/torch 或 TrOCR 权重") + "。请在 StudyMoon 设置页点击「公式强化」一键下载并应用，或使用 --demo。"}
    if not body.get("imageBase64"):
        return {"ok": False, "error": "缺少手写区域图像 imageBase64（画板会随笔迹附带裁剪图）"}
    try:
        proc, model, torch, ref, dev = wrap
        img = decode_image(body["imageBase64"])
        img, _flags = prepare_image(img, True)
        pixel_values = proc(images=img, return_tensors="pt").pixel_values.to(dev)
        with torch.inference_mode():
            ids = model.generate(pixel_values)
        text = proc.batch_decode(ids, skip_special_tokens=True)[0].strip()
        category = "formula" if re.search(r"[\^_=+\-*/]|[A-Z][a-z]?\d", text) else "text"
        latex = simple_formula_latex(text) if category == "formula" else ""
        out = {"ok": True, "engine": "trocr", "text": text, "latex": latex, "category": category, "confidence": 0.82, "device": dev}
        if latex:
            out["latexCandidates"] = [{"original": text, "latex": latex, "score": 0.82, "kind": "formula"}]
        return out
    except Exception as ex:  # noqa: BLE001
        return {"ok": False, "error": "手写识别失败：" + str(ex)}


# ----------------------------------------------------------------- 能力 / 模型状态
ENGINE_CATALOG = [
    {"group": "ocr", "id": "rapidocr", "name": "RapidOCR (PP-OCRv4 ONNX)", "package": "rapidocr-onnxruntime", "license": "Apache-2.0", "size": "约 85 MB 依赖 + 轻量模型", "speed": "快（CPU 可用）", "quality": 86, "offline": True, "stage": "core", "bestFor": "日常题目/讲义截图，默认 OCR 首选", "note": "安装最简单、资源占用低，中英混合识别稳定"},
    {"group": "ocr", "id": "paddleocr", "name": "PaddleOCR (PP-OCR 中文)", "package": "paddleocr + paddlepaddle", "license": "Apache-2.0", "size": "约 600 MB–1 GB（含框架）", "speed": "中", "quality": 90, "offline": True, "stage": "paddle", "bestFor": "复杂版式、密集中文、与 RapidOCR 做双引擎互补", "note": "与 RapidOCR 同时启用时走 fusion 融合，主结果 + 高置信补充行"},
    {"group": "layout", "id": "layout-heuristic-v3", "name": "StudyMoon 版面启发式 v3", "package": "内置（无第三方依赖）", "license": "随应用", "size": "0 MB", "speed": "极快", "quality": 84, "offline": True, "stage": "builtin", "bestFor": "题干/选项/答案/解析拆分，12 学科识别与章节猜测", "note": "接收 OCR boxes 时按几何顺序重建阅读顺序"},
    {"group": "formula", "id": "formula-regex", "name": "公式规则回退", "package": "内置", "license": "随应用", "size": "0 MB", "speed": "极快", "quality": 72, "offline": True, "stage": "builtin", "bestFor": "文本中已有化学式/上下标/方程时快速转 LaTeX", "note": "支持 Unicode 上下标、配合物电荷、反应箭头、mhchem 保护"},
    {"group": "formula", "id": "pix2tex", "name": "pix2tex (LaTeX-OCR)", "package": "pix2tex[gui]", "license": "MIT", "size": "约 1.1–1.8 GB（PyTorch + 权重）", "speed": "慢（CPU 数秒/图）", "quality": 92, "offline": True, "stage": "formula", "bestFor": "手写/印刷公式截图、复杂分式矩阵识别", "note": "输出与规则候选合并，不覆盖原文"},
    {"group": "handwriting", "id": "handwriting-stroke", "name": "StudyMoon 手写 M3 本地模型", "package": "内置（笔迹几何特征 + 字符纠错）", "license": "随应用", "size": "0 MB", "speed": "实时", "quality": 80, "offline": True, "stage": "builtin", "bestFor": "画板手写演算、选择题选项识别、离线兜底", "note": "不上传原始笔迹；与 TrOCR 结果融合"},
    {"group": "handwriting", "id": "trocr", "name": "TrOCR 手写识别", "package": "torch + transformers", "license": "MIT", "size": "约 1.3–2.0 GB（权重 + 运行库）", "speed": "慢（CPU）", "quality": 88, "offline": True, "stage": "handwriting", "bestFor": "拍照手写笔记、整行英文/数字手写", "note": "模型放在 models/trocr-handwritten，或设置 SM_TROCR_MODEL"},
    {"group": "embed", "id": "embed-hash", "name": "本地哈希向量 384 维", "package": "内置", "license": "随应用", "size": "0 MB", "speed": "极快", "quality": 73, "offline": True, "stage": "builtin", "bestFor": "完全零依赖离线检索与分桶", "note": "无模型也能做相似笔记/错题关联"},
    {"group": "embed", "id": "bge", "name": "BGE-small-zh-v1.5", "package": "sentence-transformers", "license": "MIT", "size": "约 100–400 MB（含依赖）", "speed": "中", "quality": 92, "offline": True, "stage": "embed", "bestFor": "语义检索、关联笔记、错题相似度与 RAG", "note": "模型目录 models/bge-small-zh-v1.5"},
]

ENGINE_PROFILES = [
    {"id": "lite", "name": "极简离线", "badge": "零大模型", "desc": "只保留内置算法与 RapidOCR，启动快、依赖少，所有识别和整理都在本机完成。", "composer": ["rapidocr", "layout-heuristic-v3", "formula-regex", "handwriting-stroke", "embed-hash"], "requires": ["rapidocr"], "size": "约 120 MB", "bestFor": "轻薄本 / 只想快速收题", "setupCommand": "python service_installer.py --profile lite", "envHint": "SM_OCR_BACKEND=auto"},
    {"id": "balanced", "name": "均衡推荐", "badge": "大多数用户", "desc": "RapidOCR + 规则公式 + 本地手写 M3 + BGE 语义向量（未安装时自动回退哈希）。", "composer": ["rapidocr", "layout-heuristic-v3", "formula-regex", "handwriting-stroke", "bge"], "requires": ["rapidocr"], "optional": ["bge"], "size": "约 220 MB–500 MB", "bestFor": "理科题目 + 笔记关联 + 语义检索", "setupCommand": "python service_installer.py --profile balanced", "envHint": "SM_OCR_BACKEND=auto"},
    {"id": "formula", "name": "公式强化", "badge": "理科推荐", "desc": "在均衡基础上加入 pix2tex 公式识别与 TrOCR 手写识别，公式截图和手写演算都能转 LaTeX。", "composer": ["rapidocr", "layout-heuristic-v3", "pix2tex", "trocr", "bge"], "requires": ["rapidocr", "pix2tex"], "optional": ["trocr", "bge"], "size": "约 2.5–3.5 GB", "bestFor": "化学/数学/物理大量公式与手写演算", "setupCommand": "python service_installer.py --profile formula", "envHint": "SM_OCR_BACKEND=auto"},
    {"id": "full", "name": "全量离线融合", "badge": "不妥协", "desc": "RapidOCR + PaddleOCR 双引擎融合、pix2tex、TrOCR、BGE 全部启用，识别质量优先、不介意体积与耗时。", "composer": ["rapidocr", "paddleocr", "layout-heuristic-v3", "pix2tex", "trocr", "bge"], "requires": ["rapidocr", "paddleocr", "pix2tex", "trocr", "bge"], "size": "约 5–7 GB", "bestFor": "离线重度使用 / 复杂版式与手写公式", "setupCommand": "python service_installer.py --profile full", "envHint": "SM_OCR_BACKEND=fusion"},
    {"id": "custom", "name": "自定义当前配置", "badge": "高级", "desc": "保留你已经配置好的引擎地址与开关；可在下方逐个模块单独启停。", "composer": ["current"], "requires": [], "size": "按已选模型", "bestFor": "已有自定义服务或混合部署", "setupCommand": "", "envHint": ""},
]


def _modules_readiness(caps, models):
    pref = _ocr_backend_pref()
    rapid = _has_module("rapidocr_onnxruntime") and not _env_off("SM_OCR_BACKEND")
    paddle = _has_module("paddleocr") and not _env_off("SM_OCR_BACKEND")
    pix = _has_module("pix2tex") and not _env_off("SM_FORMULA_BACKEND")
    trocr_local = os.path.isdir(os.path.join(MODELS_DIR, "trocr-handwritten"))
    trocr = (not _env_off("SM_HANDWRITING_BACKEND")) and _has_module("torch") and _has_module("transformers") and (trocr_local or bool(os.environ.get("SM_TROCR_MODEL", "").strip()))
    bge_local = os.path.isdir(os.path.join(MODELS_DIR, "bge-small-zh-v1.5"))
    bge = (os.environ.get("SM_EMBED_BACKEND", "auto").lower() != "hash") and _has_module("sentence_transformers") and bge_local
    return {
        "rapidocr": {"ready": bool(rapid), "label": "RapidOCR", "hint": "" if rapid else "在设置页点击搭配卡片「一键下载并应用」，或运行 service_installer.py --profile lite"},
        "paddleocr": {"ready": bool(paddle), "label": "PaddleOCR", "hint": "" if paddle else "在设置页点击「全量离线融合」一键下载并应用"},
        "layout-heuristic-v3": {"ready": True, "label": "版面启发式 v3", "hint": "内置可用"},
        "formula-regex": {"ready": True, "label": "公式规则回退", "hint": "内置可用"},
        "pix2tex": {"ready": bool(pix), "label": "pix2tex", "hint": "" if pix else "在设置页点击「公式强化」一键下载并应用"},
        "handwriting-stroke": {"ready": True, "label": "本地手写 M3", "hint": "内置可用（画板笔迹）"},
        "trocr": {"ready": bool(trocr), "label": "TrOCR", "hint": "" if trocr else "在设置页点击「公式强化」一键下载并应用"},
        "embed-hash": {"ready": True, "label": "哈希向量", "hint": "内置可用"},
        "bge": {"ready": bool(bge), "label": "BGE 向量", "hint": "" if bge else "在设置页点击「均衡推荐」一键下载并应用"},
        "ocrFusion": {"ready": bool(rapid and paddle), "label": "双引擎 OCR 融合", "hint": "" if (rapid and paddle) else "同时安装 RapidOCR 与 PaddleOCR 后可启用 SM_OCR_BACKEND=fusion"},
    }


def build_profiles(caps, models):
    ready_map = _modules_readiness(caps, models)
    profiles = []
    for prof in ENGINE_PROFILES:
        p2 = dict(prof)
        req = [m for m in prof.get("composer", []) if m != "current"]
        if prof["id"] == "full":
            req = ["rapidocr", "paddleocr", "pix2tex", "trocr", "bge", "ocrFusion"]
        missing = [m for m in req if not ready_map.get(m, {}).get("ready")]
        optional = prof.get("optional", [])
        opt_missing = [m for m in optional if not ready_map.get(m, {}).get("ready")]
        p2["required"] = req
        p2["missing"] = missing
        p2["optionalMissing"] = opt_missing
        p2["readyCount"] = len(req) - len(missing)
        p2["totalCount"] = len(req) if req else 0
        p2["ready"] = len(missing) == 0
        p2["usable"] = True if prof["id"] == "custom" else (("rapidocr" in req and "rapidocr" not in missing) or ("paddleocr" in req and "paddleocr" not in missing) or not req)
        p2["missingLabels"] = [ready_map.get(m, {}).get("label", m) for m in missing]
        p2["hints"] = [{"module": m, "label": ready_map.get(m, {}).get("label", m), "hint": ready_map.get(m, {}).get("hint", "")} for m in missing]
        p2["activeHint"] = prof.get("envHint", "")
        profiles.append(p2)
    # 推荐：全量就绪优先推荐 full（回应“不在乎大小”）；否则公式就绪推荐 formula；否则 balanced / lite
    full_ok = next((p for p in profiles if p["id"] == "full" and p["ready"]), None)
    formula_ok = next((p for p in profiles if p["id"] == "formula" and p["ready"]), None)
    balanced_ok = next((p for p in profiles if p["id"] == "balanced" and p["usable"]), None)
    rec_id = "full" if full_ok else ("formula" if formula_ok else ("balanced" if balanced_ok else "lite"))
    for p in profiles:
        p["recommended"] = p["id"] == rec_id
    reasons = {
        "full": "所有组件已就绪：双 OCR 融合 + pix2tex + TrOCR + BGE，识别质量上限最高。",
        "formula": "公式与 OCR 核心已就绪：RapidOCR + pix2tex，可选 TrOCR/BGE 可按需补齐。",
        "balanced": "RapidOCR 已就绪，BGE 未就绪时自动回退哈希向量，均衡且稳定。",
        "lite": "当前仅内置能力 + 可选 OCR；建议先应用「极简离线」或安装 RapidOCR。"
    }
    return profiles, ready_map, rec_id, reasons.get(rec_id, "")


def capability_report():
    """返回 (capabilities 简表, models 详情, providers 说明)，不加载大模型，仅检查安装与本地权重。"""
    if DEMO:
        caps = {k: "demo" for k in KEYS}
        models = {k: {"ready": True, "backend": "demo", "model": "demo", "note": "演示模式"} for k in KEYS}
        profiles_info = [dict(x, ready=True, usable=True, recommended=(x["id"] == "balanced"), readyCount=len([m for m in x.get("composer", []) if m != "current"]), totalCount=len([m for m in x.get("composer", []) if m != "current"]), missing=[], optionalMissing=[], missingLabels=[], hints=[]) for x in ENGINE_PROFILES]
        return caps, models, {"mode": "demo", "catalog": ENGINE_CATALOG, "profiles": profiles_info, "recommendedProfile": "balanced", "recommendedReason": "演示模式展示全部搭配；真实环境会按本机已安装模型计算就绪度。", "readiness": {}}
    pref = _ocr_backend_pref()
    rapid_ok = (pref in ("auto", "rapidocr", "rapidocr-onnxruntime")) and _has_module("rapidocr_onnxruntime")
    paddle_ok = (pref in ("auto", "paddle", "paddleocr")) and _has_module("paddleocr")
    if _env_off("SM_OCR_BACKEND"):
        ocr_ready, ocr_backend, ocr_model, ocr_note = False, "off", "", "SM_OCR_BACKEND=off"
    elif pref in ("rapidocr", "rapidocr-onnxruntime"):
        ocr_ready, ocr_backend, ocr_model, ocr_note = rapid_ok, "rapidocr-onnxruntime", "PP-OCRv4 (ONNX)", ("" if rapid_ok else "未安装 rapidocr-onnxruntime，请运行 setup_service.py --profile core")
    elif pref in ("paddle", "paddleocr"):
        ocr_ready, ocr_backend, ocr_model, ocr_note = paddle_ok, "paddleocr", "PP-OCR (PaddleOCR)", ("" if paddle_ok else "未安装 paddleocr，请运行 setup_service.py --profile paddle")
    elif rapid_ok:
        ocr_ready, ocr_backend, ocr_model, ocr_note = True, "rapidocr-onnxruntime", "PP-OCRv4 (ONNX)", ""
    elif paddle_ok:
        ocr_ready, ocr_backend, ocr_model, ocr_note = True, "paddleocr", "PP-OCR (PaddleOCR)", ""
    else:
        ocr_ready, ocr_backend, ocr_model, ocr_note = False, "not-installed", "", "未安装 OCR 后端，请运行 python setup_service.py --profile core"

    pix_ok = (not _env_off("SM_FORMULA_BACKEND")) and _has_module("pix2tex")
    trocr_local = os.path.isdir(os.path.join(MODELS_DIR, "trocr-handwritten"))
    trocr_env = os.environ.get("SM_TROCR_MODEL", "").strip()
    trocr_ok = (not _env_off("SM_HANDWRITING_BACKEND")) and (_has_module("torch") and _has_module("transformers") and (trocr_local or bool(trocr_env)))
    bge_local = os.path.isdir(os.path.join(MODELS_DIR, "bge-small-zh-v1.5"))
    embed_forced_hash = os.environ.get("SM_EMBED_BACKEND", "auto").lower() == "hash"
    embed_ready_bge = (not embed_forced_hash) and _has_module("sentence_transformers") and bge_local

    caps = {
        "ocr": ocr_backend,
        "layout": "heuristic-v2",
        "formula": "pix2tex+regex" if pix_ok else "regex-fallback",
        "handwriting": "trocr" if trocr_ok else "not-ready",
        "embed": "bge-local" if embed_ready_bge else "hash-fallback",
    }
    models = {
        "ocr": {"ready": ocr_ready, "backend": ocr_backend, "model": ocr_model, "note": ocr_note},
        "layout": {"ready": True, "backend": "heuristic-v2", "model": "built-in", "note": "题干/选项/答案/解析/知识点/追问/学科猜测，可接收 OCR boxes 重建阅读顺序"},
        "formula": {"ready": True, "backend": "pix2tex" if pix_ok else "regex-fallback", "model": "pix2tex" if pix_ok else "rule-fallback", "note": "pix2tex 已安装；文本规则回退同时可用" if pix_ok else "仅规则回退；安装 requirements-formula.txt 可识别公式图片"},
        "handwriting": {"ready": trocr_ok, "backend": "trocr" if trocr_ok else "not-ready", "model": "microsoft/trocr-base-handwritten" if trocr_ok else "", "note": "" if trocr_ok else "在设置页点击「公式强化」一键下载并应用（或设置 SM_TROCR_MODEL）"},
        "embed": {"ready": True, "backend": "bge-local" if embed_ready_bge else "hash-fallback", "model": "bge-small-zh-v1.5" if embed_ready_bge else "studymoon-hash-zh-py-v1", "note": "" if embed_ready_bge else "使用 384 维哈希向量回退；安装 requirements-embed.txt 并下载 BGE 模型后自动切换"},
    }
    hw = runtime_summary()
    providers = {"ocrPreference": pref, "device": "cuda:0" if str(hw.get("device", "")).startswith("cuda") else hw.get("device", "cpu"),
                 "modelsDir": MODELS_DIR, "hardware": hw, "accelerated": str(hw.get("device", "")).startswith("cuda")}
    try:
        profiles_info, readiness, rec_id, rec_reason = build_profiles(caps, models)
        providers["catalog"] = ENGINE_CATALOG
        providers["profiles"] = profiles_info
        providers["readiness"] = readiness
        providers["recommendedProfile"] = rec_id
        providers["recommendedReason"] = rec_reason
    except Exception as ex:  # noqa: BLE001
        providers["profilesError"] = str(ex)[:120]
    return caps, models, providers


# ----------------------------------------------------------------- HTTP
class Handler(BaseHTTPRequestHandler):
    server_version = "StudyMoonEngine/" + VERSION

    def log_message(self, fmt, *args):  # noqa: N802
        if os.environ.get("SM_SERVICE_QUIET", "1") == "1":
            return
        sys.stderr.write("[studymoon-engine] " + (fmt % args) + "\n")

    def _send(self, code, obj):
        raw = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        try:
            self.wfile.write(raw)
        except BrokenPipeError:
            pass

    def _key(self):
        return (self.path or "/").split("?", 1)[0].strip("/").lower()

    def _authorized(self):
        if not SERVICE_TOKEN:
            return True
        provided = self.headers.get("X-StudyMoon-Token", "") or ""
        return hmac.compare_digest(provided, SERVICE_TOKEN)

    def do_GET(self):  # noqa: N802
        key = self._key()
        if not self._authorized():
            self._send(401, {"ok": False, "error": "未授权：缺少或无效的服务令牌"})
            return
        caps, models, providers = capability_report()
        if key in ("", "health", "status"):
            self._send(200, {"ok": True, "engine": ENGINE_NAME, "version": VERSION, "mode": "demo" if DEMO else "auto",
                             "endpoints": ["/" + k for k in KEYS], "capabilities": caps,
                             "models": models, "providers": providers, "catalog": providers.get("catalog", []),
                             "profiles": providers.get("profiles", []), "recommendedProfile": providers.get("recommendedProfile", ""),
                             "recommendedReason": providers.get("recommendedReason", ""), "readiness": providers.get("readiness", {}),
                             "modelsDir": MODELS_DIR, "note": "StudyMoon V10.8-M 兼容协议（V10.6-M 字段保留）；/ocr /layout /formula /handwriting /embed"})
            return
        if key in KEYS:
            mi = models.get(key, {})
            self._send(200, {"ok": True, "engine": ENGINE_NAME + " · " + key, "version": VERSION, "endpoint": key,
                             "mode": "demo" if DEMO else "auto", "capability": caps.get(key, ""),
                             "model": mi.get("model", ""), "ready": mi.get("ready", False), "note": mi.get("note", ""),
                             "capabilities": caps, "models": models, "providers": providers,
                             "catalog": providers.get("catalog", []), "profiles": providers.get("profiles", []),
                             "recommendedProfile": providers.get("recommendedProfile", ""),
                             "recommendedReason": providers.get("recommendedReason", ""), "readiness": providers.get("readiness", {})})
            return
        self._send(404, {"ok": False, "error": "未知端点：" + key})

    def do_POST(self):  # noqa: N802
        key = self._key()
        if key not in KEYS:
            self._send(404, {"ok": False, "error": "未知端点：" + key})
            return
        if not self._authorized():
            self._send(401, {"ok": False, "error": "未授权：缺少或无效的服务令牌"})
            return
        try:
            length = int(self.headers.get("Content-Length") or "0")
        except ValueError:
            length = 0
        if length > MAX_BODY:
            self._send(413, {"ok": False, "error": "请求体超过 32MB 上限"})
            return
        try:
            body = json.loads(self.rfile.read(length).decode("utf-8") or "{}")
            if not isinstance(body, dict):
                body = {}
        except Exception as ex:  # noqa: BLE001
            self._send(400, {"ok": False, "error": "无效 JSON：" + str(ex)})
            return
        try:
            if key == "ocr":
                res = run_ocr(body)
            elif key == "layout":
                res = analyze_layout(body.get("text", ""), body.get("boxes"))
            elif key == "formula":
                res = run_formula(body)
            elif key == "handwriting":
                res = run_handwriting(body)
            else:
                res = embed_text(body.get("text", ""))
            self._send(200, res)
        except Exception:  # noqa: BLE001
            traceback.print_exc()
            self._send(500, {"ok": False, "error": "服务内部错误（详情见服务日志）"})


def _boost_priority():
    """Windows 下把服务进程提到高于正常，并绑定到性能核逻辑处理器，OCR 抢占时不被后台任务与 E 核拖慢。"""
    if os.name != "nt":
        return
    try:
        import ctypes  # type: ignore
        from ctypes import wintypes  # type: ignore
        k32 = ctypes.windll.kernel32
        # 64 位下必须声明句柄/掩码类型，否则 GetCurrentProcess 返回的伪句柄会被截断为 32 位，调用静默失败
        k32.GetCurrentProcess.restype = wintypes.HANDLE
        k32.SetPriorityClass.argtypes = [wintypes.HANDLE, wintypes.DWORD]
        k32.SetPriorityClass.restype = wintypes.BOOL
        k32.SetProcessAffinityMask.argtypes = [wintypes.HANDLE, ctypes.c_size_t]
        k32.SetProcessAffinityMask.restype = wintypes.BOOL
        h = k32.GetCurrentProcess()
        k32.SetPriorityClass(h, 0x00008000)  # ABOVE_NORMAL_PRIORITY_CLASS
        pmask = os.environ.get("SM_CPU_P_MASK", "").strip()
        if pmask:
            m = int(pmask, 16)
            if m > 0:
                k32.SetProcessAffinityMask(h, ctypes.c_size_t(m))
    except Exception:
        pass


def warmup(keys):
    for k in [x.strip() for x in (keys or "").split(",") if x.strip()]:
        try:
            if k == "ocr":
                wrap, err = get_ocr_backend()
                print("warmup ocr:", "ready " + wrap["name"] if wrap else "FAILED " + str(err), flush=True)
            elif k == "formula":
                eng, err = get_pix2tex()
                print("warmup formula:", "ready pix2tex" if eng is not None else "fallback regex (" + str(err) + ")", flush=True)
            elif k == "handwriting":
                wrap, err = get_trocr()
                print("warmup handwriting:", "ready" if wrap else "FAILED " + str(err), flush=True)
            elif k == "embed":
                wrap, err = get_embedder()
                print("warmup embed:", "ready BGE" if wrap else "fallback hash (" + str(err) + ")", flush=True)
        except Exception as ex:  # noqa: BLE001
            print("warmup " + k + " error:", str(ex)[:200], flush=True)


def main():
    global DEMO, MODELS_DIR, SERVICE_TOKEN
    ap = argparse.ArgumentParser(description="StudyMoon V10.6-M engine service")
    ap.add_argument("--host", default=os.environ.get("SM_HOST", "127.0.0.1"))
    ap.add_argument("--port", type=int, default=int(os.environ.get("SM_PORT", "8767")))
    ap.add_argument("--token", default=os.environ.get("SM_TOKEN", ""), help="服务令牌；非回环绑定必须配置")
    ap.add_argument("--demo", action="store_true", help="演示模式：不加载任何模型，返回协议样例")
    ap.add_argument("--models-dir", default=MODELS_DIR)
    ap.add_argument("--warmup", default="", help="启动前预热指定引擎，逗号分隔：ocr,embed,formula,handwriting")
    args = ap.parse_args()
    SERVICE_TOKEN = (args.token or "").strip()
    DEMO = bool(args.demo or os.environ.get("SM_DEMO", "") == "1")
    MODELS_DIR = args.models_dir
    os.makedirs(MODELS_DIR, exist_ok=True)
    is_loopback = args.host in LOOPBACK_HOSTS
    if not is_loopback and not SERVICE_TOKEN:
        sys.stderr.write(
            "拒绝绑定非回环地址 %s：未配置服务令牌。仅 127.0.0.1 / localhost / ::1 可无令牌启动；"
            "如需局域网访问，请先通过 SM_TOKEN 或 --token 配置令牌。\n" % args.host)
        sys.exit(2)
    if not is_loopback:
        sys.stderr.write("警告：服务绑定非回环地址 %s，将对同一局域网可见；令牌校验已启用。\n" % args.host)
    _boost_priority()
    print("runtime: cpu_threads=%s p_cores=%s e_cores=%s device=%s gpu=%s" % (
        CPU_THREADS, os.environ.get("SM_CPU_P_CORES", "?"), os.environ.get("SM_CPU_E_CORES", "?"),
        os.environ.get("SM_DEVICE", "auto"), os.environ.get("SM_GPU_NAME", "")), flush=True)
    if args.warmup:
        # 后台预热：先让健康检查立即通过，同时提前加载 OCR/BGE 等模型，避免首次截图/整理冷启动超时
        threading.Thread(target=warmup, args=(args.warmup,), daemon=True, name="sm-warmup").start()
    server = ThreadingHTTPServer((args.host, args.port), Handler)
    server.daemon_threads = True
    caps, _models_info, _providers = capability_report()
    print("StudyMoon engine service %s listening on http://%s:%d (mode=%s)" % (VERSION, args.host, args.port, "demo" if DEMO else "auto"), flush=True)
    print("capabilities: " + json.dumps(caps, ensure_ascii=False), flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()