# V11.10.0 皮肤与帧动画接线契约（所有并行 agent 共同遵守）

最终版本号：**V11.10.0**（合并「真实皮肤移植」+「分层窗口逐像素 alpha」+「逐帧序列动画」）

## 1. 皮肤 id / 名称 / 类型（13 套，顺序即 SkinCode）
| 顺序 | id | 中文名 | 类型 | 资源 |
|---|---|---|---|---|
| 0 | original | 原版蓝鲸 | 三视图 | skins/original/{front,side,back}.png（沿用 V11.9 上游 dafeiyu-pet 原画） |
| 1 | deepsea | 深海蓝 | 单图 | skins/deepsea/front.png（Gjs9178U/dsh-pet-indesktop，BSD-3-Clause） |
| 2 | sakura | 樱花粉 | 单图 | skins/sakura/front.png（同上，替换 V11.9 自调版） |
| 3 | mint | 薄荷绿 | 单图 | skins/mint/front.png（同上，替换 V11.9 自调版） |
| 4 | twilight | 暮光紫 | 单图 | skins/twilight/front.png（同上） |
| 5 | caramel | 焦糖金 | 单图 | skins/caramel/front.png（同上） |
| 6 | silver | 雪白银 | 单图 | skins/silver/front.png（同上） |
| 7 | ink | 墨黑 | 单图 | skins/ink/front.png（同上） |
| 8 | ember | 余烬红 | 单图 | skins/ember/front.png（同上） |
| 9 | jyn-anyejinjin | 女仆·暗夜鎏金 | 单图 | skins/jyn-anyejinjin/front.png（@linxin666/dsh-pet jyn，stushansusu MIT） |
| 10 | jyn-lanhainishang | 女仆·蓝海霓裳 | 单图 | skins/jyn-lanhainishang/front.png（同上） |
| 11 | jyn-bingjing | 女仆·冰晶公主 | 单图 | skins/jyn-bingjing/front.png（同上） |
| 12 | foxtail | 狗尾巴草·帧动画 | 帧动画（单图封面 + 13 轨图集） | skins/foxtail/front.png + frames/foxtail/<track>.png（stushansusu MIT） |

- 旧自调 `amber` 皮肤资源删除；`PetWhaleRenderer.ResolveSkinId("amber")` 兼容映射到 `caramel`（旧存档不报错）。`sakura`/`mint` id 不变但换成真实素材。
- 单图皮肤：只有 front.png，side/back 缺失时渲染器回退到 front；左右朝向可水平镜像。
- foxtail：`front.png` 用于缩略图/静态回退；运行时按状态播放 13 条轨道图集。

## 2. 宿主资源名（Build.ps1 用 /resource 嵌入）
- 所有 `source/resources/skins/<id>/*.png` → 资源名 `skin_<id>_<front|side|back>.png`
- `source/resources/frames/foxtail/<track>.png` → 资源名 `fox_<track，横杠换下划线>.png`，例如 `fox_work_success.png`、`fox_idle.png`
- 13 轨：idle, tease, eat, heart, face, work, work_success, work_fail, sleep, sleeping, snack, sneeze, yawn
- 图集规格：5 列 × 5 行 = 25 帧，每格 240×230，PNG（RGBA 透明），行优先；帧时长 120ms；循环轨 idle/work/sleeping 循环，其余非循环（播完停末帧）。

## 3. 前端缩略图
- `source/web/src/assets/skin-<id>-front.png`：original + 上述 12 个 id 各一张（共 13 张）。
- 前端皮肤元数据放在 `source/web/src/components/PetSettings.vue` 或独立常量文件；每项含 id/label/kind（triple/single/frames）/desc。

## 4. 许可
- `source/resources/whale/LICENSE-dafeiyu-pet.txt`（原有 MIT）
- `source/resources/thirdparty/LICENSE-dsh-pet-indesktop-BSD-3-Clause.txt`（Gjs9178U 原文，含 artwork note）
- `source/resources/thirdparty/LICENSE-dsh-pet-Apache-2.0.txt`（@linxin666/dsh-pet 包根 LICENSE 原文）
- `source/resources/thirdparty/LICENSE-jyn-MIT.txt`（stushansusu MIT 原文 + 转载的 jyn/foxtail fan-art 非商业说明）
- THIRD_PARTY_NOTICES.md / SKINS.md 由主控在集成阶段统一改写；资源 agent 先把上面的许可证文件放到位。

## 5. 真机验证要点
- 隔离数据目录 `_verify\dataB`（从 V11.8/V11.9 dataA 复制，不动正式 `%LOCALAPPDATA%\StudyMoonV9`）。
- 分层窗口：WS_EX_LAYERED 生效、GWL_EXSTYLE 含 0x80000、无 Region；边缘抗锯齿截图对比；透明像素点击穿透（HTTRANSPARENT）、不透明像素可点；鼠标穿透模式仍有效。
- 帧动画：foxtail 皮肤下 idle/walk 与 Eat 状态截到不同帧（连续两帧不同）。
- 所有皮肤可切换并落库。