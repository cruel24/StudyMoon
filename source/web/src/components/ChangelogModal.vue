<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="state.announcement.open" class="wn-mask" data-testid="whats-new-modal" @click.self="closeAnnouncement">
        <div class="wn-panel" role="dialog" aria-modal="true" aria-label="StudyMoon V12.1.0 更新公告">
          <div class="wn-glow"></div>
          <header class="wn-head">
            <div class="wn-brand">
              <span class="wn-logo"><Sparkles :size="20" /></span>
              <div>
                <span class="wn-kicker">版本更新公告</span>
                <h2>StudyMoon V12.1.0 · 本地 PP-OCRv6 全入口主引擎</h2>
                <p>截图、Alt+Q 摘录、拍照文档、PDF 单页与资料库扫描 PDF 现在统一先跑本地 PP-OCRv6（medium → small → v4 回退）：结果非空且乱码率正常即直接采用，只有 v6 失败/空/乱码率过高时才回退 Windows OCR 多版本；外部 OCR 降为对照/兜底，默认不再抢占主结果，识别设置与三档模式说明同步更新。</p>
              </div>
            </div>
            <button class="wn-close" title="关闭" @click="closeAnnouncement"><X :size="17" /></button>
          </header>

          <div class="wn-body">
            <div class="wn-grid">
              <div v-for="f in FEATURES" :key="f.title" class="wn-card">
                <span class="wn-ico" :class="f.tone"><component :is="f.icon" :size="18" /></span>
                <div class="wn-card-main">
                  <b>{{ f.title }}</b>
                  <small>{{ f.desc }}</small>
                  <div class="wn-tags"><span v-for="t in f.tags" :key="t">{{ t }}</span></div>
                </div>
              </div>
            </div>
            <div class="wn-tip">
              <Info :size="14" />
              <span>「设置 → 桌宠 / 悬浮球」就是新的桌宠工作室；皮肤包仅支持本地 .zip 导入，无在线商店、不上传；余额与今日花费按接口回报估算，仅供参考，请以服务商账单为准。</span>
            </div>
          </div>

          <footer class="wn-foot">
            <button class="wn-btn" @click="goPetSettings"><PawPrint :size="14" />打开桌宠工作室</button>
            <button class="wn-btn primary" data-testid="whats-new-close" @click="closeAnnouncement"><Check :size="15" />知道了，开始使用</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { Sparkles, X, Info, Check, PawPrint, Images, Timer, SlidersHorizontal } from 'lucide-vue-next'
import { state, closeAnnouncement } from '../store.js'

const FEATURES = [
  {icon: Sparkles, tone:'blue', title:'全入口 PP-OCRv6 主引擎', desc:'截图 / Alt+Q 摘录 / 拍照文档 / PDF 单页 / 资料库扫描 PDF 均先跑本地 PP-OCRv6 medium（失败按 small → v4 兼容回退）；结果非空且乱码率正常（≤0.30）即直接采用，不再重复跑 Windows OCR 多版本。', tags:['全入口统一','medium 高精度','单遍直用']},
  {icon: SlidersHorizontal, tone:'mint', title:'外部 OCR 降为对照/兜底', desc:'外部 OCR 默认不再优先：仅在本地 PP-OCRv6 失败/空/乱码，或手动点击「外部增强重识别」/显式开启「外部 OCR 对照」时调用；外部结果仍保留为可切换对照候选，不覆盖主结果。', tags:['不再抢占主结果','保留对照','默认按需']},
  {icon: Images, tone:'pink', title:'三档模式与设置同步', desc:'轻量 / 均衡 / 高精度三档均以本地 PP-OCRv6 为主引擎；识别设置中心、模型内核 M1 状态、保存提示与公告文案统一为「本地 PP-OCRv6 为主，Windows OCR 兜底，外部 OCR 对照/兜底」。', tags:['三档统一','文案同步','设置提示']},
  {icon: Timer, tone:'blue', title:'V12.0.0 能力继续保留', desc:'扫描 PDF 批量 PP-OCRv6 + DeepSeek 文本纠错/LaTeX、大文件导入提速、渐进渲染、解题模式原题照片默认收起、13 套皮肤与分层窗口等能力全部保留。', tags:['导入提速','原图收起','既有能力']}
]

async function goPetSettings() {
  await closeAnnouncement()
  state.settingsTab = 'pet'
  state.modals.settings = true
}
</script>

<style scoped>
.wn-mask { position: fixed; inset: 0; z-index: 520; display: flex; align-items: center; justify-content: center; padding: 22px; background: rgba(6, 8, 16, .68); backdrop-filter: blur(8px); }
.wn-panel { position: relative; width: min(840px, 100%); max-height: calc(100vh - 44px); display: flex; flex-direction: column; overflow: hidden; border-radius: 22px; background: linear-gradient(160deg, #181c2d, #111422 58%, #14192b); border: 1px solid rgba(180, 161, 255, .28); box-shadow: 0 28px 80px rgba(0, 0, 0, .55); color: #eceaf8; }
.wn-glow { position: absolute; width: 360px; height: 360px; right: -110px; top: -150px; border-radius: 50%; background: radial-gradient(circle, rgba(180, 161, 255, .28), transparent 68%); pointer-events: none; }
.wn-head { position: relative; display: flex; align-items: flex-start; justify-content: space-between; gap: 14px; padding: 20px 22px 14px; border-bottom: 1px solid rgba(255, 255, 255, .07); }
.wn-brand { display: flex; align-items: flex-start; gap: 12px; min-width: 0; }
.wn-logo { width: 42px; height: 42px; border-radius: 13px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: linear-gradient(135deg, #b4a1ff, #6fb8ff); color: #12131f; box-shadow: 0 8px 22px rgba(146, 124, 255, .3); }
.wn-kicker { display: inline-block; font-size: 10px; font-weight: 800; letter-spacing: .12em; color: #b4a1ff; margin-bottom: 3px; }
.wn-head h2 { margin: 0 0 4px; font-size: 21px; font-weight: 800; letter-spacing: -.01em; }
.wn-head p { margin: 0; font-size: 12px; line-height: 1.6; color: #a9adc7; }
.wn-close { width: 30px; height: 30px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; color: #a9adc7; flex-shrink: 0; transition: all .15s; }
.wn-close:hover { background: rgba(255, 255, 255, .08); color: #fff; }
.wn-body { position: relative; padding: 16px 20px 6px; overflow-y: auto; }
.wn-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.wn-card { display: flex; align-items: flex-start; gap: 10px; padding: 12px 12px 11px; border-radius: 14px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .07); }
.wn-ico { width: 34px; height: 34px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: rgba(180, 161, 255, .16); color: #c5b4ff; }
.wn-ico.blue { background: rgba(111, 184, 255, .15); color: #8fcaff; }
.wn-ico.mint { background: rgba(99, 215, 168, .14); color: #74e6cb; }
.wn-ico.amber { background: rgba(245, 183, 101, .15); color: #ffd18b; }
.wn-ico.pink { background: rgba(245, 138, 168, .15); color: #ffadbb; }
.wn-card-main { min-width: 0; }
.wn-card-main b { display: block; font-size: 13px; font-weight: 750; color: #f4f2ff; margin-bottom: 4px; }
.wn-card-main small { display: block; font-size: 11px; line-height: 1.62; color: #a2a6c0; }
.wn-tags { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 7px; }
.wn-tags span { font-size: 9.5px; padding: 2px 6px; border-radius: 5px; background: rgba(180, 161, 255, .1); border: 1px solid rgba(180, 161, 255, .16); color: #c9bfec; }
.wn-tip { display: flex; align-items: flex-start; gap: 8px; margin-top: 12px; padding: 9px 11px; border-radius: 11px; background: rgba(180, 161, 255, .06); border: 1px solid rgba(180, 161, 255, .14); font-size: 10.5px; line-height: 1.6; color: #a9adc7; }
.wn-tip :deep(svg) { flex-shrink: 0; margin-top: 2px; color: #b4a1ff; }
.wn-foot { position: relative; display: flex; align-items: center; justify-content: flex-end; gap: 8px; padding: 13px 20px 16px; flex-wrap: wrap; }
.wn-btn { display: inline-flex; align-items: center; gap: 6px; height: 36px; padding: 0 14px; border-radius: 10px; background: rgba(255, 255, 255, .06); border: 1px solid rgba(255, 255, 255, .1); color: #dcd9ef; font-size: 12.5px; font-weight: 600; transition: all .15s; }
.wn-btn:hover { background: rgba(255, 255, 255, .11); color: #fff; }
.wn-btn.primary { background: linear-gradient(135deg, #b4a1ff, #8b7bff); border-color: transparent; color: #14141f; font-weight: 800; padding: 0 18px; box-shadow: 0 8px 22px rgba(146, 124, 255, .3); }
.wn-btn.primary:hover { filter: brightness(1.07); color: #14141f; }
@media (max-width: 720px) { .wn-grid { grid-template-columns: 1fr; } .wn-mask { padding: 10px; } .wn-head { padding: 16px 16px 12px; } .wn-body { padding: 12px 14px 4px; } .wn-foot { padding: 12px 14px 14px; } }
</style>