# Third-Party Notices / 第三方许可声明

## 鲸鱼娘 · 大肥鱼 三视图精灵（whale 形态）

- 来源：GitHub 项目 [`1190fasheqi/dafeiyu-pet`](https://github.com/1190fasheqi/dafeiyu-pet)
  （Python + PySide6 桌面宠物，MIT License）
- 使用素材：`sprites/正面.png`、`sprites/侧面.png`、`sprites/背面.png`
  （透明背景 Q 版鲸鱼娘三视图；在 StudyMoon 中重命名为
  `source/resources/whale/whale_front.png`、`whale_side.png`、`whale_back.png`，
  并复制一份 `whale-front.png` 到 `source/web/src/assets/` 用于桌宠工作室预览）
- 使用方式：作为 StudyMoon 宿主 `PetWhaleRenderer.cs` 的内嵌资源（Manifest Resource）。
  渲染（三视图切换 / 镜像 / 呼吸摇摆 / 行走起伏 / 喂饭 / Zzz / 专注进度环 / 庆祝 / 眩晕）、
  自由散步、轮廓 Region 与状态机接线均为 StudyMoon 侧重新实现；
  「自由散步」「喂饭」「单击蹦跳」等交互设计参考了原项目的玩法。
- 许可：MIT License（原文见 `source/resources/whale/LICENSE-dafeiyu-pet.txt`）

## V11.8.0 功能对齐移植（同一上游项目）

- 玩法逻辑：`PetWindow.cs` 的三种模式（自由散步 / 跟随鼠标 / 原地待着）、待机小动作、转向交叉淡化、
  加减速惯性、`PetFoodPanel.cs` 五格零食盘（小鱼干 / 蛋糕 / 棒棒糖 / 三色团子 / 钻石）、
  `PetSpeechBubble.cs` 气泡样式（白底圆角 10px、尾巴 12×8、11pt 微软雅黑 UI、最大文字宽 240、
  2.8 秒自动消失、思维链心声灰底斜体全角括号）、`PetSystemMonitor.cs` 硬件阈值巡检、
  `PetWhaleWeather.cs` wttr.in 天气查询，均按上游项目 `1190fasheqi/dafeiyu-pet`（MIT）的
  `桌宠.py` 行为与视觉规格在 StudyMoon 侧用 C# / WinForms 重写实现。
- 台词文本：`PetWhaleLines.cs` 的日常 / 回嘴 / 心声 / 拖拽 / 零食台词改写自上游 `LINES`、
  `REACT_LINES`、`INNER_LINES`、`DRAG_LINES`、`FOOD_LINES`；对粗口、冒犯称谓与低俗/性暗示语句
  做了社区梗化清理（详见 `WHALE_FEATURE_MATRIX.md` 文末说明）。
- V11.8.0 时 StudyMoon 既有的学习状态机、专注番茄钟、信息气泡与提醒体系与上述台词气泡并行；
  V11.9.0 起旧「星月桌宠信息气泡」（余额/用量/学习计时/专注倒计时等）已按用户要求整体移除，
  仅保留上游风格的台词气泡 `PetSpeechBubble`，学习状态机与专注番茄钟继续保留。

## V11.9.0 皮肤系统与上游素材复核（同一上游项目）

- 复核范围：GitHub `1190fasheqi/dafeiyu-pet` 的 `main` 完整文件树、分支、标签、Release 与 `sprites/` 提交历史。
  **结论：该上游仓库只有一套鲸鱼娘角色素材**（`sprites/正面.png` / `侧面.png` / `背面.png` 及其 `_187/_238/_306`
  尺寸预处理副本），没有多套官方换装皮肤；README 的「更换形象」是让用户自备 PNG 的 DIY 说明，不是内置皮肤。
- V11.9.0 内置 4 套可切换皮肤（`PetWhaleRenderer.SkinIds`）：
  - `original` 原版蓝鲸：直接使用上游 MIT 三视图；
  - `sakura` 樱花粉 / `mint` 薄荷青 / `amber` 琥珀金：StudyMoon 在 MIT 许可下，以原版三视图的蓝色系像素为基准
    做的换色衍生（保留肤色、白色围裙与线条，不改变角色身份）。**它们不是上游现成皮肤**，仅为本项目在原画基础上的配色扩展。
- 资源位置：`source/resources/skins/{original,sakura,mint,amber}/{front,side,back}.png`，
  前端缩略图 `source/web/src/assets/skin-{original,sakura,mint,amber}-front.png`；
  宿主内嵌名 `skin_<id>_<front|side|back>.png`；许可见上方 MIT 原文与 `source/resources/whale/LICENSE-dafeiyu-pet.txt`。
- 详细核对记录见 `SKINS.md`。

### MIT License（原文）

```
MIT License

Copyright (c) 2026

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## 构建期工具（不分发运行时）

- `Microsoft.Net.Compilers.Toolset 4.14.0`（Roslyn csc.exe）仅用于本地编译宿主
  （源码使用 C# 6+ 语法，Framework 自带 csc 只支持 C# 5）；已解压至
  `E:\StudyMoon\project\_deps\roslyn\`，不随安装包分发。

## V11.10.0 多来源皮肤、帧动作素材与行为参考

V11.10.0 按用户要求移植同生态桌宠项目的真实皮肤与动作素材（V11.9.0 自调的三套衍生图已删除）：

### 1. `Gjs9178U/dsh-pet-indesktop`（BSD-3-Clause）

- 来源：https://github.com/Gjs9178U/dsh-pet-indesktop （main 源码 zip；package v0.5.0；Copyright (c) 2026 Gjs9178U）。
- 使用内容：`assets/skins/{deepsea,sakura,mint,twilight,caramel,silver,ink,ember}.png` 八张 420×409 RGBA 插画，原样用作 8 套单图皮肤；
  `deepsea` 为原色，其余由同一幅插画改色。插画带「好棒…」文字、爱心与画师 **OleapCrow** 签名，原样保留未裁改。
- 原作声明（LICENSE artwork note）：八张图非仓库原创，来自仓库所有者提供的同一幅画（作者标记 OleapCrow），
  非 DeepSeek 资产/官方品牌；许可按仓库 LICENSE（BSD-3-Clause）随包分发。
- 另参考其桌宠性格与行为（连点躺平、叫「大肥鱼」生气 / 叫「鲸鲸」开心、10 分钟漂角落、首见 shy / 久别 reunited、每日问候、
  切换皮肤台词、触摸 4px 阈值等），在 StudyMoon `PetBehavior.cs` / `PetWindow.cs` 中以 C# 重新实现逻辑，并改用 StudyMoon 语境台词；
  未复制其 JavaScript 源码。
- 许可全文：`source/resources/thirdparty/LICENSE-dsh-pet-indesktop-BSD-3-Clause.txt` 与 `source/LICENSE-dsh-pet-indesktop-BSD-3-Clause.txt`。

```
BSD 3-Clause License

Copyright (c) 2026, Gjs9178U
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

Note on the artwork: the eight pet images are NOT original drawings of this
project. All eight are derived from ONE drawing (colour variants) carrying an
"OleapCrow" artist mark and supplied by the repository owner; see LICENSE.
```

### 2. `@linxin666/dsh-pet` / `zhu1090093659/dsh-pet`（Apache-2.0）与 stushansusu 的 jyn / jyn-foxtail 素材（MIT）

- 来源：npm `@linxin666/dsh-pet@0.4.33`（Apache-2.0，包根 LICENSE 原文见 `LICENSE-dsh-pet-Apache-2.0.txt`）；
  GitHub `https://github.com/zhu1090093659/dsh-pet` main 全仓（`assets/jyn/`、`assets/jyn-foxtail/`）。
- `assets/jyn/`（女仆鲸鱼娘，作者 11726 / GitHub stushansusu）：三套皮肤 `暗夜鎏金 / 蓝海霓裳 / 冰晶公主`；本项目取：
  三张 idle 预览裁边缩放为静态封面 `front.png`；从 `anyejinjin-idle/angry/rest`、`lanhainishang-idle/lift-skirt`、
  `bingjing-gongzhu-idle/rest/staff/tsundere/angry` 共 10 条轨道各等间隔抽 25 帧做成 5×5 图集（`frames/jyn/`）。
- `assets/jyn-foxtail/`（鲸鱼娘·狗尾巴草，stushansusu）：13 条 3.00s 轨道，各 25 帧 120ms，原样缩为 240×230 拼 5×5 图集（`frames/foxtail/`）；
  封面取 idle 第 0 帧。
- 行为参考：jyn 的皮肤点击概率动作、触摸分区（head/body/legs 概率与好感）、打工 10s/50% 成功、睡觉每 30s +4 能量、数值衰减；
  StudyMoon 在现有 `PetGrowth` / `PetWindow` 上做轻量实现，未复制上游 JS/TS 代码。
- **同人非商业声明**：jyn 与 jyn-foxtail 是 DeepSeek 鲸鱼娘的非官方同人形象，与 DeepSeek 官方无关、未获官方背书；
  角色相关权利归 DeepSeek。素材仅限个人非商业使用，不得出售、不得冒充官方；如需商业用途请自行向权利方取得授权。
  MIT 许可仅覆盖 stushansusu 的原始帧创作。完整说明见 `LICENSE-jyn-MIT.txt`。

```
MIT License

Copyright (c) 2026 stushansusu

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### 3. 本版移除

- V11.9.0 的 `source/resources/skins/{sakura,mint,amber}` 自调衍生图与 `skin-amber-front.png` 已删除；`sakura`/`mint` 现为 indesktop 真实插画，
  `amber` 旧偏好自动迁移 `caramel`。详细清单与核对记录见 `SKINS.md`。

## V11.11.0 素材与许可说明

- V11.11.0 **未新增**第三方皮肤、帧动作素材、字体或构建期工具；上方 V11.8.0 / V11.9.0 / V11.10.0 各节所列来源、许可与同人非商业声明继续有效，4 份 LICENSE 原文随包分发：
  `LICENSE-dafeiyu-pet.txt`（MIT）、`LICENSE-dsh-pet-indesktop-BSD-3-Clause.txt`（BSD-3-Clause）、`LICENSE-dsh-pet-Apache-2.0.txt`（Apache-2.0）、`LICENSE-jyn-MIT.txt`（stushansusu MIT + 同人非商业说明）。
- 本版改动集中在总结/整理图文核对纯函数、提问浮窗本地视图状态与桌宠喂食冷却/库存逻辑，不引入新的外部版权材料；jyn 与 jyn-foxtail 仍为 DeepSeek 鲸鱼娘非官方同人二创，仅限个人非商业使用。

## V12.0.0 / V12.1.0 扫描版 PDF OCR 新增依赖（本地推理链路）

V12.0.0 起为扫描版 PDF 本地批量 OCR 引入下列托管库、模型与原生运行时，V12.1.0 起扩展为所有 OCR 入口的本地主引擎；均随完整版 win-x64 包分发（`dist\inference` 与运行 DLL），源码包不含上述二进制与模型。实际版本与目录：PaddleOCRSharp 6.2.0；`inference\PP-OCRv6_medium_det_infer`、`PP-OCRv6_medium_rec_infer`（首选），库自带 `PP-OCRv6_small_det_infer` / `PP-OCRv6_small_rec_infer` 与 `ch_PP-OCRv4_det_infer` / `ch_PP-OCRv4_rec_infer` 回退；`ch_ppocr_mobile_v2.0_cls_infer` + `ppocr_keys.txt`；Paddle.Runtime.win_x64 3.3.0.1（`paddle_inference.dll` 文件版本 3.3.0.0）。

### 1. PaddleOCRSharp 6.2.0（Apache-2.0）

- 来源：GitHub [`raoyutian/PaddleOCRSharp`](https://github.com/raoyutian/PaddleOCRSharp)（C# / C++ 封装，封装 PaddleOCR 推理引擎）。
- 版本：**6.2.0**（Apache-2.0；`PaddleOCRSharp.dll` FileVersion 6.2.0，ProductVersion `6.2.0+1176e45b9f5b1a08edbb1d21eb59a2596ac2da74`）。
- 使用方式：宿主 `PaddleOcr.cs` 通过该托管库调用本地 OCR 引擎；当前仅在资料库扫描 PDF 批量 fast 单遍链路启用，截图 / Alt+Q / 拍照仍走系统 OCR + 外部 OCR 对照；fast 失败 / 空结果时回退 Windows OCR 链路。
- 许可原文：`LICENSE-PaddleOCRSharp-Apache-2.0.txt`（Apache License 2.0 全文）。

### 2. PaddleOCR PP-OCRv6_medium 中文模型（Apache-2.0）

- 来源：百度飞桨 [`PaddlePaddle/PaddleOCR`](https://github.com/PaddlePaddle/PaddleOCR)。
- 模型：**PP-OCRv6_medium（PaddleOCR 3.7+ / PP-OCRv6）** 高精度中文检测 / 识别模型，首选目录 `inference\PP-OCRv6_medium_det_infer`、`PP-OCRv6_medium_rec_infer`；包内另含库自带 PP-OCRv6_small 与 PP-OCRv4 mobile 兼容回退模型、方向分类器 `ch_ppocr_mobile_v2.0_cls_infer` 与 `ppocr_keys.txt`。
- 许可：Apache-2.0；模型权重版权归 PaddlePaddle Authors。
- 许可原文：`LICENSE-PaddleOCR-model-Apache-2.0.txt`（Apache License 2.0 全文）。

### 3. Paddle.Runtime.win_x64（Paddle Inference 原生运行时，Apache-2.0）

- 来源：PaddlePaddle Paddle Inference win-x64 原生运行库（`paddle_inference.dll`、`PaddleOCR.dll`、OpenCV / MKL-DNN / oneMKL / TBB / VC++ 运行库等原生 DLL）。
- 包名：**Paddle.Runtime.win_x64 3.3.0.1**（NuGet 包版本；`paddle_inference.dll` 文件版本 3.3.0.0；含 `PaddleOCR.dll`、`paddle_yt_common.dll`、`paddle_yt_phi.dll`、OpenCV / MKL-DNN / oneMKL / TBB / VC++ 运行库等原生 DLL）。
- 许可：Apache-2.0；版权归 PaddlePaddle Authors。
- 许可原文：`LICENSE-Paddle.Runtime-Apache-2.0.txt`（Apache License 2.0 全文）。

### 4. Newtonsoft.Json 13.0.3（MIT）

- 来源：GitHub [`JamesNK/Newtonsoft.Json`](https://github.com/JamesNK/Newtonsoft.Json)；版本 **13.0.3**（`Newtonsoft.Json.dll` 文件信息 13.0.3.27908）。
- 使用方式：PaddleOCRSharp 托管库依赖的 JSON 序列化组件，随完整版分发。
- 许可：MIT License，Copyright (c) James Newton-King；许可原文：`LICENSE-Newtonsoft.Json-MIT.txt`。

### 许可分发说明

- V12.0.0 / V12.1.0 完整版随包共 8 份 LICENSE 文本：上方 4 份历史素材许可 + 本节 4 份 OCR 链路许可（`LICENSE-PaddleOCRSharp-Apache-2.0.txt`、`LICENSE-PaddleOCR-model-Apache-2.0.txt`、`LICENSE-Paddle.Runtime-Apache-2.0.txt`、`LICENSE-Newtonsoft.Json-MIT.txt`）。
- Apache License 2.0 全文见 https://www.apache.org/licenses/LICENSE-2.0 ；模型与运行时仅限随 StudyMoon 完整版按上游许可条款分发，未对模型权重做修改。
- 本节 OCR 链路为本地推理，不上传题目图片到第三方模型；OCR 文本纠错 / 公式 LaTeX 化如启用外部模型，走既有已链接的 DeepSeek 外部模型配置，与本节本地 OCR 组件无关。
