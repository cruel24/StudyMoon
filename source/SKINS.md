# StudyMoon V12.1.0 · 鲸鱼娘桌宠皮肤与动作素材说明（SKINS.md）

本文件说明 StudyMoon V12.1.0 桌宠（whale 形态）的 13 套皮肤、帧序列动作素材、来源核对、许可与署名。
V11.9.0 中由 StudyMoon 自行调色的 `sakura/mint/amber` 三套衍生图已在 V11.10.0 **删除**，改为下列真实第三方素材（V11.11.0 / V12.0.0 / V12.1.0 均未更换素材，清单与许可沿用 V11.10.0 契约）。

## 一、皮肤清单（`PetWhaleRenderer.SkinIds` 顺序 = SkinCode 0..12）

| # | 皮肤 id | 中文名 | 类型 | 素材来源 | 资源 |
|---|---|---|---|---|---|
| 0 | `original` | 原版蓝鲸 | 三视图（正/侧/背） | `1190fasheqi/dafeiyu-pet`（MIT）原画，沿用 V11.9 | `skins/original/{front,side,back}.png` |
| 1 | `deepsea` | 深海蓝 | 单图 | `Gjs9178U/dsh-pet-indesktop`（BSD-3-Clause） | `skins/deepsea/front.png` |
| 2 | `sakura` | 樱花粉 | 单图 | 同上 | `skins/sakura/front.png` |
| 3 | `mint` | 薄荷绿 | 单图 | 同上 | `skins/mint/front.png` |
| 4 | `twilight` | 暮光紫 | 单图 | 同上 | `skins/twilight/front.png` |
| 5 | `caramel` | 焦糖金 | 单图 | 同上 | `skins/caramel/front.png` |
| 6 | `silver` | 雪白银 | 单图 | 同上 | `skins/silver/front.png` |
| 7 | `ink` | 墨黑 | 单图 | 同上 | `skins/ink/front.png` |
| 8 | `ember` | 余烬红 | 单图 | 同上 | `skins/ember/front.png` |
| 9 | `jyn-anyejinjin` | 女仆·暗夜鎏金 | 帧动画（单图封面+10 轨图集） | `zhu1090093659/dsh-pet`（Apache-2.0；jyn 由 stushansusu 以 MIT 贡献） | `skins/jyn-anyejinjin/front.png`、`frames/jyn/anyejinjin-*.png` |
| 10 | `jyn-lanhainishang` | 女仆·蓝海霓裳 | 帧动画（同上） | 同上 | `skins/jyn-lanhainishang/front.png`、`frames/jyn/lanhainishang-*.png` |
| 11 | `jyn-bingjing` | 女仆·冰晶公主 | 帧动画（同上） | 同上 | `skins/jyn-bingjing/front.png`、`frames/jyn/bingjing-gongzhu-*.png` |
| 12 | `foxtail` | 狗尾巴草·帧动画 | 帧动画（13 轨） | 同上（`jyn-foxtail`，stushansusu MIT） | `skins/foxtail/front.png`、`frames/foxtail/*.png` |

- 旧存档 `skin=amber` 在宿主 `PetPreferences.NormalizeSkin` 与前端 `normalizePet` 中自动迁移为 `caramel`；未知 id 回退 `original`。
- 单图 / 帧动画皮肤没有 side/back 素材，渲染器回退使用 front（单图可在左右朝向时水平镜像）。
- 前端缩略图：`source/web/src/assets/skin-<id>-front.png` 共 13 张，高 340px RGBA。

## 二、命中测试：先前的「上游没有多套皮肤」仅针对主仓库

- `1190fasheqi/dafeiyu-pet` 主仓库确实只有一套鲸鱼娘三视图（正面/侧面/背面与 `_187/_238/_306` 尺寸变体），
  V11.9.0 的核对结论对该仓库成立。
- 用户追问指出的同生态项目确实存在多套真实皮肤，V11.10.0 已逐一下载核验并移植：
  1. **`Gjs9178U/dsh-pet-indesktop`**（源码 zip 来自 `codeload.github.com/Gjs9178U/dsh-pet-indesktop` main，package v0.5.0，BSD-3-Clause）：
     `assets/skins/{deepsea,sakura,mint,twilight,caramel,silver,ink,ember}.png` 8 张 420×409 RGBA **已经是透明底**（不是白底，无需抠图），
     八张由同一幅「捧杯闭眼笑」Q 版插画按色相/饱和/明度改色而来，`deepsea` 为原色；画面带「好棒…」气泡、爱心与画师 `OleapCrow` 签名，
     本项目**完整保留未裁剪/未去水印**，仅改名映射为皮肤 id，并按 BSD-3-Clause 保留版权声明与 artwork note。
  2. **`zhu1090093659/dsh-pet`**（npm `@linxin666/dsh-pet@0.4.33` 与 GitHub main 全仓，Apache-2.0）：
     - `assets/jyn/`：女仆鲸鱼娘（作者 11726 / stushansusu，MIT 贡献），23 条 frames2d 轨道与三皮肤专属轨道；
     - `assets/jyn-foxtail/`：鲸鱼娘·狗尾巴草（stushansusu，MIT），**13 条 3.00s 轨道**（25 帧 × 120ms：idle / tease / eat / heart / face / work /
       work-success / work-fail / sleep / sleeping / snack / sneeze / yawn）。任务描述里提到的 13 轨实际属于 `jyn-foxtail`，`jyn` 本体是
       idle/shy/work/sleep + 三皮肤动作轨；两者均已纳入。
     - 需要说明：`@linxin666/dsh-pet` 的 npm tarball 只带 `whale/whale-refined` 等旧素材，README 明确 `jyn`/`jyn-foxtail` 等只在仓库内；
       因此 V11.10.0 另外从 GitHub codeload main 全仓（313 MB）提取帧序列。
     - 许可与 fan-art 说明：包代码与仓库为 Apache-2.0；jyn/foxtail 帧素材由 stushansusu 以 MIT 贡献，但角色为 DeepSeek 鲸鱼娘的
       非官方同人二创，**仅限个人非商业使用**，不得冒充官方或出售。StudyMoon 为本地个人学习桌宠，随包附完整许可与说明；
       `LICENSE-jyn-MIT.txt` 保存 MIT 原文 + 非商业说明，`LICENSE-dsh-pet-Apache-2.0.txt` 保存包根 LICENSE 原文。

## 三、帧序列图集规格（V11.11.0 起沿用，V12.0.0 未变）

| 目录 | 轨道 | 图集 | 规格 | 帧时长 |
|---|---|---|---|---|
| `source/resources/frames/foxtail/` | idle,tease,eat,heart,face,work,work-success,work-fail,sleep,sleeping,snack,sneeze,yawn（13） | 每轨 1 张 PNG，5 列×5 行，25 帧 | 1200×1150，每格 240×230，RGBA | 120 ms |
| `source/resources/frames/jyn/` | anyejinjin-idle/angry/rest；lanhainishang-idle/lift-skirt；bingjing-gongzhu-idle/rest/staff/tsundere/angry（10） | 每轨 1 张 PNG，5 列×5 行，25 帧 | 900×1200，每格 180×240，RGBA | 约 127 ms |

- 转换脚本：`V11.10.0/_research/build_skins.py`、`build_jyn_atlases.py`、`check_skins.py`（仅开发期使用，不分发）。
- 采样：foxtail 保留原 25 帧；jyn 轨从 64–74 帧中等间隔抽 25 帧（含首尾）。
- 宿主内嵌名：`skin_<id>_<front|side|back>.png`、`fox_<track 横杠换下划线>.png`、`jyn_<track 横杠换下划线>.png`。
- `foxtail` 状态→轨道：Idle/未映射→idle；Eat→eat；Happy/Remind→heart；Talk→tease；Work/Think/Organize/Focus→work；
  Celebrate→work_success；Sleep→sleeping；Dizzy→sneeze；Drag/Fling→idle。循环轨 idle/work/sleeping/eat，其余播完停末帧。
- 3 套 jyn 皮肤：默认 id 轨循环；Sleep/躺平→rest（有）；生气→angry（有）；点击动作按概率：
  暗夜鎏金 30% angry；蓝海霓裳 30% lift-skirt；冰晶公主 staff/angry/tsundere 各 1/3。图集缺失回退 front 静态立绘。
- 关闭「动画」偏好（`pref.Animations=false`）时帧序列冻结在第 0 帧（等价 prefers-reduced-motion）。
- 行为数值（沿用 V11.11.0，V12.0.0 未改）：状态机 `eat` 时长 3000ms（V11.10.0 为 2300ms）；五种零食（fish/cake/lollipop/dango/diamond）四维增量互不相同；库存 treats 消耗不为负，空存档迁移初始库存 = 3。

## 四、许可与致谢

| 项目 | 作者 | 许可 | 文件 |
|---|---|---|---|
| `1190fasheqi/dafeiyu-pet` | 1190fasheqi | MIT | `resources/whale/LICENSE-dafeiyu-pet.txt` |
| `Gjs9178U/dsh-pet-indesktop` | Gjs9178U；插画署名 OleapCrow | BSD-3-Clause（含 artwork note） | `resources/thirdparty/LICENSE-dsh-pet-indesktop-BSD-3-Clause.txt` |
| `@linxin666/dsh-pet`（`zhu1090093659/dsh-pet`） | linxin666 / zhu1090093659 | Apache-2.0 | `resources/thirdparty/LICENSE-dsh-pet-Apache-2.0.txt` |
| `jyn` / `jyn-foxtail` 帧素材 | stushansusu（11726） | MIT + 同人非商业说明 | `resources/thirdparty/LICENSE-jyn-MIT.txt` |

## 五、验证

- 素材自检报告：`V11.10.0/_research/assets_report.md`（逐文件尺寸/模式/字节/来源 URL，历史归档）。
- 真机与 harness 结果见 `VERIFY_V1210.md`（皮肤/帧素材未改动，V12.1.0 未复测桌宠用例；V12.0.0 记录见 `VERIFY_V1200.md`，V11.11.0 基线见 `VERIFY_V1111.md`，V11.10.0 历史记录见 `VERIFY_V11100.md`）。
