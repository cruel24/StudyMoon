# StudyMoon V10.6-M 外部识别引擎服务（可选 GPU：需要自行使用带 CUDA 的基础镜像）
# 默认安装核心真实 OCR（RapidOCR ONNX）；完整后端可改用 requirements-full.txt 并下载模型。
FROM python:3.11-slim
WORKDIR /app
COPY requirements*.txt ./
RUN pip install --no-cache-dir -r requirements.txt
COPY studymoon_engine_service.py download_models.py ./
ENV SM_HOST=0.0.0.0 SM_PORT=8767 SM_MODELS_DIR=/models
VOLUME ["/models"]
EXPOSE 8767
CMD ["python", "studymoon_engine_service.py", "--host", "0.0.0.0", "--port", "8767"]
