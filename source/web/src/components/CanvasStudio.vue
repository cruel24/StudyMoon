<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="modal" class="cs-overlay" :class="{ mini: mini }" @pointerdown.self="onMaskDown"
      @dragenter.prevent.stop="onPhotoDragEnter" @dragover.prevent.stop="onPhotoDragOver" @dragleave.prevent.stop="onPhotoDragLeave" @drop.prevent.stop="onPhotoDrop">
        <div class="cs-shell" :class="{ mini }" :style="shellStyle" data-testid="canvas-shell" :inert="saving">
          <!-- ===== 顶栏 ===== -->
          <header class="cs-top" :class="{ 'cs-mini-drag': mini }" @pointerdown="onTopPointerDown" @dblclick="onTopDblClick">
            <div class="cs-title-area">
              <span class="cs-logo" :class="{ anno: mode === 'annotation' }"><PenTool :size="15" /></span>
              <span v-if="mini" class="cs-mini-title" :title="title">{{ title || '画板小窗' }}</span>
              <input v-else v-model="title" class="cs-title-input" maxlength="40" spellcheck="false" aria-label="画板标题" @input="dirty = true" />
              <span v-if="!mini" class="cs-badge" :class="{ anno: mode === 'annotation' }">{{ mode === 'annotation' ? '题目批注' : (page && page.infinite ? '无限画布' : '手写画板') }}</span>
              <span v-if="dirty" class="cs-dirty">未保存</span>
              <span v-if="mini" class="cs-mini-tag">小窗 · 可拖动</span>
            </div>
            <div class="cs-top-actions">
              <button class="cs-icon-btn cs-mini-keep" title="撤销 (Ctrl+Z)" :disabled="hIndex <= 0" @click="undo"><Undo2 :size="16" /></button>
              <button class="cs-icon-btn cs-mini-keep" title="重做 (Ctrl+Shift+Z)" :disabled="hIndex >= history.length - 1" @click="redo"><Redo2 :size="16" /></button>
              <span class="cs-sep cs-wide-only"></span>
              <label class="cs-toggle cs-wide-only" title="将当前页切换为无限画布 / 固定纸张">
                <input type="checkbox" :checked="page && page.infinite" @change="toggleInfinite" />
                <span class="tog-track"><i></i></span>
                <span>无限画布</span>
              </label>
              <select class="cs-select cs-wide-only" :value="page && page.bgType" title="纸张样式" @change="setPaperType($event.target.value)">
                <option v-for="p in PAPER_TYPES" :key="p.id" :value="p.id">{{ p.name }}纸</option>
              </select>
              <button class="cs-btn cs-mini-keep" data-testid="canvas-photo" title="插入可移动的照片，也可以拖入或粘贴图片" @click="insertPhoto()"><ImagePlus :size="15" /><span v-if="!mini">插图</span></button>
              <button class="cs-btn active cs-mini-keep" data-testid="canvas-ask" title="附上当前页或套索选区，向所选 AI 提问" @click="askBoard">AI<span v-if="!mini">{{ selected.size ? '问选区' : '解题' }}</span></button>
              <button class="cs-btn cs-wide-only" title="选择图片作为当前页底图" @click="setBackground">底图</button>
              <button v-if="page && page.bg" class="cs-icon-btn danger cs-wide-only" title="移除当前页底图" @click="clearBackground"><ImageOff :size="15" /></button>
              <button class="cs-btn cs-wide-only" :class="{ active: showLayers }" title="笔迹图层管理" @click="toggleLayers"><Layers :size="14" />图层</button>
              <button class="cs-btn cs-wide-only" :class="{ active: !!hwPanel }" title="M3 手写识别：识别套索选中的笔迹；未选择时识别当前页全部可见笔迹" @click="recognizeHandwriting"><ScanText :size="14" />识别手写</button>
              <div class="cs-export-wrap cs-wide-only">
                <button class="cs-btn" @click="exportOpen = !exportOpen"><Download :size="14" />导出<ChevronDown :size="12" /></button>
                <div v-if="exportOpen" class="cs-export-menu card">
                  <button @click="exportPng"><ImagePlus :size="15" /><span><b>导出 PNG</b><small>当前页高清图片</small></span></button>
                  <button @click="exportPdf"><FileDown :size="15" /><span><b>导出 PDF</b><small>全部 {{ pages.length }} 页 · A4 自适应</small></span></button>
                </div>
              </div>
              <span class="cs-sep cs-wide-only"></span>
              <button class="cs-btn cs-mini-keep cs-mini-expand-btn" data-testid="canvas-mini-toggle" :title="mini ? '放大回全屏画板' : '切换到画板小窗：浮在其他界面之上，随时手写演算'" @click="toggleMini">
                <Maximize2 v-if="mini" :size="14" /><Minimize2 v-else :size="14" /><span>{{ mini ? '放大' : '小窗' }}</span>
              </button>
              <button class="cs-btn cs-cancel cs-wide-only" @click="cancel">取消</button>
              <button class="cs-btn cs-save cs-mini-keep" data-testid="canvas-save" :title="mini ? '保存并关闭画板小窗 (Ctrl+S)' : '保存并返回 (Ctrl+S)'" @click="save"><Check :size="15" /><span>{{ mini ? '保存' : '完成保存' }}</span></button>
            </div>
          </header>

          <!-- ===== 主体 ===== -->
          <div class="cs-body">
            <aside class="cs-rail">
              <div class="tool-indicator" :style="{ transform: `translateY(${toolIndex * 46}px)` }"></div>
              <button v-for="(t, ti) in TOOLS" :key="t.id" class="tool-btn" :class="{ active: tool === t.id }" :title="t.name + ' (' + (ti + 1) + ') · ' + t.tip" @click="setTool(t.id)">
                <component :is="t.icon" :size="18" /><span>{{ t.name }}</span>
              </button>
            </aside>

            <div ref="workspaceRef" class="cs-workspace">
              <canvas ref="cv" class="cs-canvas" :style="{ cursor }" @pointerdown="onPointerDown" @pointermove="onPointerMove" @pointerup="onPointerUp" @pointercancel="onPointerCancel" @pointerenter="onPointerEnter" @pointerleave="onPointerLeave" @wheel.prevent="onWheel" @contextmenu.prevent.stop="onCanvasContextMenu"></canvas>
              <div v-if="cursorRing" class="cs-cursor-ring" :class="cursorRing.kind" :style="{ left: cursorRing.left + 'px', top: cursorRing.top + 'px', width: cursorRing.size + 'px', height: cursorRing.size + 'px' }"></div>

              <!-- 工具选项条 -->
              <div class="cs-options card-glass" @pointerdown.stop @pointerenter="clearHover">
                <template v-if="['pen', 'pencil', 'highlighter', 'shape', 'text'].includes(tool)">
                  <template v-if="tool === 'shape'">
                    <div class="opt-shapes">
                      <button v-for="s in SHAPES" :key="s.id" class="shape-btn" :class="{ on: shapeType === s.id }" :title="s.name" @click="shapeType = s.id"><component :is="s.icon" :size="14" /></button>
                    </div>
                    <span class="opt-sep"></span>
                  </template>
                  <div class="opt-slider">
                    <span class="opt-label">{{ tool === 'text' ? '字号' : '粗细' }}</span>
                    <input v-model.number="currentWidth" type="range" :min="widthRange.min" :max="widthRange.max" step="1" />
                    <span class="opt-val">{{ currentWidth }}</span>
                  </div>
                  <span class="opt-sep"></span>
                  <div class="opt-colors">
                    <button v-for="c in palette" :key="c" class="swatch" :class="{ on: color.toLowerCase() === c.toLowerCase() }" :style="{ background: c }" :title="c" @click="color = c"></button>
                    <label class="swatch custom" title="取色器 · 自定义颜色"><input type="color" :value="color" @input="color = $event.target.value" /><Pipette :size="12" /></label>
                  </div>
                  <template v-if="tool === 'pen' || tool === 'pencil'">
                    <span class="opt-sep"></span>
                    <span class="opt-label">稳定</span>
                    <div class="opt-seg" data-testid="canvas-stabilizer" title="慢速书写时轻度平滑手抖；快速划线保持完全跟手">
                      <button data-testid="stab-off" :class="{ on: stabilizer === 'off' }" @click="stabilizer = 'off'">关</button>
                      <button data-testid="stab-standard" :class="{ on: stabilizer === 'standard' }" @click="stabilizer = 'standard'">标准</button>
                      <button data-testid="stab-strong" :class="{ on: stabilizer === 'strong' }" @click="stabilizer = 'strong'">强</button>
                    </div>
                  </template>
                </template>
                <template v-else-if="tool === 'eraser'">
                  <div class="opt-seg" data-testid="canvas-eraser-mode"><button data-testid="eraser-partial" :class="{ on: eraserMode === 'partial' }" @click="eraserMode = 'partial'">局部擦除</button><button data-testid="eraser-whole" :class="{ on: eraserMode === 'whole' }" @click="eraserMode = 'whole'">整笔擦除</button></div>
                  <span class="opt-sep"></span>
                  <div class="opt-slider"><span class="opt-label">范围</span><input v-model.number="eraserSize" type="range" min="10" max="70" step="1" /><span class="opt-val">{{ eraserSize }}</span></div>
                  <span class="opt-note">{{ eraserMode === 'whole' ? '碰到整条笔迹直接擦除' : '默认推荐：从划过处切开笔迹，保留两端' }} · 仅作用于当前图层</span>
                </template>
                <template v-else-if="tool === 'lasso'">
                  <span class="opt-note strong">套索选择</span>
                  <span class="opt-note">圈住笔迹选中 · 拖动移动 · 拖角点缩放 · Delete 删除{{ selected.size ? ' · 已选 ' + selected.size + ' 个对象' : '' }}</span>
                  <button class="cs-btn mini primary" @click="recognizeHandwriting"><ScanText :size="12" />{{ selected.size ? '识别所选' : '识别全部手写' }}</button>
                  <template v-if="selectedPhotos.length">
                    <button class="cs-btn mini" title="把选中的参考图移到最上层，方便压在原题上比对" @click="moveSelectedPhotos('front')">照片置顶</button>
                    <button class="cs-btn mini" title="把选中的参考图移到最下层" @click="moveSelectedPhotos('back')">置底</button>
                  </template>
                  <button v-if="selected.size" class="cs-btn mini" @click="deleteSelected"><Trash2 :size="12" />删除所选</button>
                </template>
                <template v-else-if="tool === 'laser'">
                  <div class="opt-colors">
                    <button v-for="c in LASER_COLORS" :key="c" class="swatch" :class="{ on: color.toLowerCase() === c.toLowerCase() }" :style="{ background: c }" @click="color = c"></button>
                  </div>
                  <span class="opt-note">临时激光标记，约 1 秒后自动淡出，不会写入笔迹</span>
                </template>
                <template v-else-if="tool === 'hand'">
                  <span class="opt-note strong">拖动画布</span>
                  <span class="opt-note">空格 / 中键临时拖动 · 右键打开菜单 · 滚轮缩放 · 0 或 F 适应窗口 · 触屏双指缩放平移</span>
                </template>
              </div>

              <!-- M3 手写识别面板 -->
              <div v-if="hwPanel && !showLayers" class="cs-hw card-glass" @pointerdown.stop>
                <div class="ch-head"><span><ScanText :size="14" /> M3 手写识别</span><button class="ch-close" title="关闭识别面板" @click="hwPanel = null"><X :size="14" /></button></div>
                <div v-if="hwPanel.loading" class="ch-loading"><span class="spinner"></span>正在识别手写笔迹…</div>
                <template v-else>
                  <div class="ch-meta">
                    <span class="ch-tag">{{ hwPanel.result.categoryLabel || '未确定' }}</span>
                    <span class="ch-conf" :class="confTone(hwPanel.result.confidence)">{{ Math.round((hwPanel.result.confidence || 0) * 100) }}%</span>
                    <span class="ch-eng">{{ hwPanel.result.engineLabel || hwPanel.result.engine || '未识别' }}</span>
                  </div>
                  <div v-if="hwPanel.error" class="ch-err">{{ hwPanel.error }}</div>
                  <template v-else>
                    <div v-if="!hwPanel.edited && !(hwPanel.result.latexCandidates || []).length" class="ch-empty">{{ hwPanel.result.info || '未识别到文字' }}</div>
                    <template v-else>
                      <div class="ch-label">识别文字 <small>可点下方单字修改</small><span v-if="hwPanel.dirty" class="ch-dirty">已修改</span></div>
                      <textarea v-model="hwPanel.edited" class="ch-text" rows="3" spellcheck="false" placeholder="未识别到文字" @input="hwPanel.dirty = hwPanel.edited !== hwPanel.result.text; hwPanel.charIndex = -1"></textarea>
                      <div v-if="hwPanel.edited && containsMathSyntax(hwPanel.edited)" class="ch-preview"><span>公式 / 上下标预览</span><MathText :text="hwPanel.edited" /></div>
                      <div class="ch-label">单字修改 <small>点击字符定位，再输入替换字符</small></div>
                      <div class="ch-chars">
                        <button v-for="(ch, i) in charList" :key="i" class="ch-char" :class="{ on: hwPanel.charIndex === i }" title="点击修改该字符" @click="pickChar(i)">{{ ch === ' ' ? '␣' : ch }}</button>
                      </div>
                      <div v-if="hwPanel.charIndex >= 0" class="ch-char-edit">
                        <span>第 {{ hwPanel.charIndex + 1 }} 字改为</span>
                        <input v-model="hwPanel.charNew" maxlength="1" class="ch-input" spellcheck="false" @keydown.enter="imeEnter($event, applyCharEdit)" @keydown.stop />
                        <button class="cs-btn mini primary" @click="applyCharEdit">替换</button>
                      </div>
                      <div v-if="(hwPanel.result.latexCandidates || []).length" class="ch-latex">
                        <div class="ch-label">LaTeX 候选 <small>来自 M2 / 外部公式引擎</small></div>
                        <button v-for="(c, i) in hwPanel.result.latexCandidates.slice(0, 4)" :key="i" class="ch-latex-item" :class="{ on: hwPanel.latexPick === i }" @click="pickLatex(i)">
                          <span class="ch-latex-preview"><MathText :text="c.latex || ''" :break-lines="false" /></span><code>{{ c.latex }}</code><small>{{ Math.round((c.score || 0) * 100) }}% · {{ c.kind || 'formula' }}{{ c.needsConfirm ? ' · 待确认' : '' }}{{ c.source === 'external' ? ' · 外部' : '' }}</small>
                        </button>
                      </div>
                      <div class="ch-note">{{ hwPanel.result.info }}<template v-if="hwPanel.result.strokeCount"> · {{ hwPanel.result.strokeCount }} 笔 / {{ hwPanel.result.pointCount }} 点{{ hwPanel.result.pressureAvailable ? ' · 含压感' : '' }}</template></div>
                      <div class="ch-actions">
                        <button class="cs-btn mini primary" @click="insertHandwritingText(false)"><Type :size="12" />插入文本</button>
                        <button v-if="(hwPanel.result.latexCandidates || []).length" class="cs-btn mini" @click="insertHandwritingText(true)"><Type :size="12" />插入 LaTeX</button>
                      </div>
                      <div class="ch-actions">
                        <button class="cs-btn mini" title="识别正确，用于 M6/M3 校准" @click="recordHandwritingFeedback(true)">准确</button>
                        <button class="cs-btn mini" title="把当前修改记录为个人易混淆字符（累计 2 次自动应用）" @click="recordHandwritingFeedback(false)">有误 / 记录纠正</button>
                      </div>
                    </template>
                  </template>
                  <div v-if="hwPanel.feedbackMsg" class="ch-feedback">{{ hwPanel.feedbackMsg }}</div>
                </template>
              </div>

              <!-- 文本输入浮层 -->
              <textarea v-if="textEdit" ref="textInputRef" v-model="textEdit.value" class="cs-text-input" :style="textInputStyle" placeholder="输入文字…" spellcheck="false" @pointerdown.stop @keydown.esc.stop.prevent="cancelText" @keydown.ctrl.enter.stop.prevent="commitText" @keydown.meta.enter.stop.prevent="commitText" @blur="commitText"></textarea>

              <!-- 图层面板 -->
              <Transition name="slide-right">
                <div v-if="showLayers && page" class="cs-layers card-glass" @pointerdown.stop>
                  <div class="cl-head"><span><Layers :size="14" /> 图层管理</span><button class="cl-close" @click="showLayers = false"><X :size="14" /></button></div>
                  <div class="cl-list">
                    <div v-for="l in layersTopFirst" :key="l.id" class="cl-item" :class="{ active: l.id === page.activeId, hidden: l.visible === false }" @click="setActiveLayer(l.id)">
                      <button class="cl-ico" :title="l.visible === false ? '显示图层' : '隐藏图层'" @click.stop="toggleLayerVisibleById(l.id)"><Eye v-if="l.visible !== false" :size="14" /><EyeOff v-else :size="14" /></button>
                      <div class="cl-main"><span class="cl-name" title="双击重命名" @dblclick.stop="renameLayerById(l.id)">{{ l.name }}</span><small>{{ l.count }} 个对象{{ l.locked ? ' · 已锁定' : '' }}</small></div>
                      <button class="cl-ico" :title="l.locked ? '解锁图层' : '锁定图层（禁止编辑）'" @click.stop="toggleLayerLockById(l.id)"><Lock v-if="l.locked" :size="13" /><Unlock v-else :size="13" /></button>
                      <button class="cl-ico" title="上移一层" :disabled="l.idx === page.layers.length - 1" @click.stop="moveLayerById(l.id, 1)"><ChevronUp :size="13" /></button>
                      <button class="cl-ico" title="下移一层" :disabled="l.idx === 0" @click.stop="moveLayerById(l.id, -1)"><ChevronDown :size="13" /></button>
                      <button class="cl-ico danger" title="删除图层及其笔迹" :disabled="page.layers.length <= 1" @click.stop="deleteLayerById(l.id)"><Trash2 :size="13" /></button>
                    </div>
                  </div>
                  <div class="cl-foot"><button class="cs-btn mini" @click="addLayer"><Plus :size="12" />新建图层</button><span class="cl-tip">新笔迹写入选中的图层；隐藏图层不参与预览与导出</span></div>
                </div>
              </Transition>

              <!-- 提示 -->
              <div v-if="mode === 'annotation' && page && page.bgMode === 'top' && !page.items.length" class="cs-hint card-glass"><Lightbulb :size="13" /> 原题已锁定为顶部底图，可在下方手写，也可把参考图/草稿图直接拖入画板；写到边缘时滚轮缩小或按住空格拖动画布。</div>
              <div v-else-if="tool === 'lasso' && !selected.size && !textEdit" class="cs-hint bottom card-glass"><Info :size="13" /> 用套索圈住笔迹即可选中；选中后拖动移动、拖四角缩放、按 Delete 删除。</div>
              <div v-if="panning || spaceDown" class="cs-pan-badge">拖动画布中 · 滚轮缩放</div>

              <!-- 缩放控件 -->
              <div class="cs-zoom card-glass" @pointerdown.stop @pointerenter="clearHover">
                <button title="缩小" @click="zoomBy(-0.12)"><ZoomOut :size="14" /></button>
                <button class="zoom-pct" title="点击适应窗口" @click="fitView()">{{ Math.round(view.scale * 100) }}%</button>
                <button title="放大" @click="zoomBy(0.12)"><ZoomIn :size="14" /></button>
                <span class="zsep"></span>
                <button title="适应窗口 (F)" @click="fitView()"><Maximize2 :size="14" /></button>
                <template v-if="mode === 'annotation' && page && page.bgMode === 'top'">
                  <span class="zsep"></span>
                  <button class="zoom-txt" data-testid="anno-focus-bg" title="放大查看顶部原题" @click="focusAnnotation('bg')">看原题</button>
                  <button class="zoom-txt" data-testid="anno-focus-write" title="定位到下方书写区" @click="focusAnnotation('write')">回书写</button>
                </template>
              </div>

              <!-- 画板小窗快捷工具条 -->
              <div v-if="mini" class="cs-minibar card-glass" data-testid="canvas-minibar" @pointerdown.stop>
                <button v-for="t in miniTools" :key="t.id" class="cs-mini-tool" :class="{ on: tool === t.id }" :title="t.name + ' · ' + t.tip" :data-testid="'canvas-mini-tool-' + t.id" @click="setTool(t.id)">
                  <component :is="t.icon" :size="15" />
                </button>
                <span class="cs-mini-sep"></span>
                <button v-for="c in miniColors" :key="c" class="cs-mini-color" :class="{ on: color.toLowerCase() === c.toLowerCase() }" :style="{ background: c }" :title="'颜色 ' + c" @click="color = c"></button>
                <label class="cs-mini-color custom" title="自定义颜色"><input type="color" :value="color" @input="color = $event.target.value" /></label>
                <span class="cs-mini-sep"></span>
                <button class="cs-mini-tool" title="适应窗口 (F)" @click="fitView()"><Maximize2 :size="14" /></button>
              </div>

              <div v-if="exporting" class="cs-exporting"><span class="spinner"></span>正在导出…</div>
            </div>
          </div>

          <!-- ===== 底部页面条 ===== -->
          <footer class="cs-bottom">
            <div class="cs-pages">
              <button class="page-add" title="新建页面" @click="addPage"><Plus :size="16" /><span>新页</span></button>
              <div class="pages-strip">
                <div v-for="(p, i) in pages" :key="p.id" class="page-thumb" :class="{ active: i === pageIndex }" :title="'第 ' + (i + 1) + ' 页'" @click="switchPage(i)">
                  <div class="pt-box"><CanvasPreview :page="p" /></div>
                  <span class="pt-num">{{ i + 1 }}</span>
                </div>
              </div>
              <div class="page-ops">
                <button title="复制当前页" @click="duplicatePage"><Copy :size="14" /></button>
                <button title="删除当前页" :disabled="pages.length <= 1" @click="deletePage"><Trash2 :size="14" /></button>
                <span class="page-count">{{ pageIndex + 1 }} / {{ pages.length }} 页</span>
              </div>
            </div>
            <div class="cs-tip">{{ toolTip }}</div>
          </footer>
          <div v-if="photoDragOver" class="cs-drop-mask" data-testid="canvas-drop-mask">
            <div class="cs-drop-card">
              <span class="cs-drop-ico"><ImagePlus :size="26" /></span>
              <b>松开鼠标，把图片放进{{ mode === 'annotation' ? '这张批注页' : '画板' }}</b>
              <small>支持一次拖入多张 PNG / JPG / WebP / BMP / GIF；落点处会成为图片中心，可继续拖动、缩放或圈选移动。</small>
            </div>
          </div>
          <span v-if="mini" class="cs-mini-resize" data-testid="canvas-mini-resize" title="拖动调整小窗大小" @pointerdown.stop.prevent="startMiniResize"></span>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, reactive, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  PenLine, Pencil, Highlighter, Eraser, Lasso, Shapes, Type, Zap, Hand, Undo2, Redo2, X, Check, Plus, Copy, Trash2,
  ZoomIn, ZoomOut, Maximize2, Layers, Eye, EyeOff, Lock, Unlock, ChevronUp, ChevronDown, ImagePlus, ImageOff,
  Download, FileDown, PenTool, Info, MoveUpRight, Circle, Square, Minus, Pipette, ChevronRight, Lightbulb, ScanText, Minimize2
} from 'lucide-vue-next'
import { state, closeCanvas, toast, confirmDialog, promptDialog } from '../store.js'
import { imeEnter } from '../lib/ime.js'
import { openContextMenu } from '../lib/contextMenu.js'
import CanvasPreview from './CanvasPreview.vue'
import MathText from './MathText.vue'
import { containsMathSyntax } from '../lib/mathtext.js'
import {
  PAPER_TYPES, INK_COLORS, HIGHLIGHT_COLORS, makePage, newPageId, newItemId, ensureLayers, layerOf, orderedItems,
  drawPaper, drawItem, drawItems, drawSelectionBox, boundsOfItems, boundsOfItem, hitItem, polygonSelect,
  translateItem, scaleItem, eraseItems, pageBounds, photoPaths, shapeIsVisible, pageToPng, loadImage, bgTopRect
} from '../lib/canvasEngine.js'
import { assetUrl, call, isHost } from '../lib/bridge.js'
import { jpegPagesToPdfBase64, normalizePngBase64 } from '../lib/pdf.js'

const modal = computed(() => state.modals.canvas)
const LASER_COLORS = ['#ff879d', '#ffd18b', '#66d9b7', '#b4a1ff', '#8fcaff']
const TOOLS = [
  { id: 'pen', name: '钢笔', icon: PenLine, tip: '平滑笔迹、可调粗细' },
  { id: 'pencil', name: '铅笔', icon: Pencil, tip: '轻微纹理效果' },
  { id: 'highlighter', name: '荧光笔', icon: Highlighter, tip: '半透明标注' },
  { id: 'eraser', name: '橡皮', icon: Eraser, tip: '整笔擦除 / 局部擦除' },
  { id: 'lasso', name: '套索', icon: Lasso, tip: '选中、移动、缩放笔迹' },
  { id: 'shape', name: '几何', icon: Shapes, tip: '直线、箭头、圆形、矩形' },
  { id: 'text', name: '文本', icon: Type, tip: '在任意位置输入文字' },
  { id: 'laser', name: '激光', icon: Zap, tip: '临时标记并自动消失' },
  { id: 'hand', name: '抓手', icon: Hand, tip: '拖动画布（或按住空格）' }
]
const SHAPES = [
  { id: 'line', name: '直线', icon: Minus },
  { id: 'arrow', name: '箭头', icon: MoveUpRight },
  { id: 'rect', name: '矩形', icon: Square },
  { id: 'ellipse', name: '圆形', icon: Circle }
]
const TOOL_TIPS = {
  pen: '钢笔：压感笔迹 + 书写稳定，快速划线跟手；空格拖动画布，滚轮缩放',
  pencil: '铅笔：带轻微纸面纹理的笔迹，适合草稿与批注',
  highlighter: '荧光笔：半透明叠加，不遮挡下方公式与文字',
  eraser: '橡皮：默认局部擦除，可切成整笔擦除；悬停显示实际范围，仅作用于当前图层',
  lasso: '套索：圈选后可拖动移动、拖四角缩放；Delete 删除所选',
  shape: '几何工具：拖拽绘制直线、箭头、矩形、圆形',
  text: '文本：在画布任意位置点击后输入，Ctrl+Enter 确认，Esc 取消',
  laser: '激光笔：仅作临时指示，约 1 秒后自动淡出，不写入笔迹',
  hand: '抓手：拖动画布查看不同区域；双指缩放平移，0 或 F 适应窗口'
}

const mounted = ref(false)
const cv = ref(null)
const workspaceRef = ref(null)
const textInputRef = ref(null)
const pages = ref([])
const pageIndex = ref(0)
const title = ref('手写画板')
const mode = ref('handwriting')
const dirty = ref(false)
const saving = ref(false)
const showLayers = ref(false)
const exportOpen = ref(false)
const exporting = ref(false)
const tool = ref('pen')
const shapeType = ref('line')
const color = ref('#e9e6ff')
const penWidth = ref(5)
const pencilWidth = ref(4)
const hlWidth = ref(18)
const shapeWidth = ref(4)
const textSize = ref(30)
const eraserMode = ref('partial')
const stabilizer = ref('standard')
const eraserSize = ref(26)
const hover = reactive({ x: 0, y: 0, visible: false })
const view = reactive({ scale: 1, tx: 0, ty: 0 })
const selected = ref(new Set())
const draft = ref(null)
const lasers = ref([])
const textEdit = ref(null)
const panning = ref(false)
const spaceDown = ref(false)
const history = ref([])
const hIndex = ref(0)
const hwPanel = ref(null)
// V10.9-M 画板小窗：可拖动/缩放，浮在主界面之上继续操作其它功能
const MINI_BOX_KEY = 'studymoon_v10_mini_board'
const mini = ref(false)
const miniBox = reactive({ x: 0, y: 0, w: 480, h: 400 })
const miniDragging = ref(false)
const miniDrag = { mode: 'move', sx: 0, sy: 0, ox: 0, oy: 0, ow: 0, oh: 0 }
const photoDragOver = ref(false)
const photoDragDepth = { n: 0 }
let photoBusy = false
const shellStyle = computed(() => mini.value ? {
  position: 'fixed', left: miniBox.x + 'px', top: miniBox.y + 'px', width: miniBox.w + 'px', height: miniBox.h + 'px', maxWidth: 'none'
} : {})
const miniTools = computed(() => ['pen', 'pencil', 'highlighter', 'eraser', 'lasso', 'shape', 'hand'].map(id => TOOLS.find(t => t.id === id)).filter(Boolean))
const miniColors = computed(() => ['#e9e6ff', '#b4a1ff', '#66d9b7', '#ffd18b', '#ff879d', '#8fcaff'])

const page = computed(() => pages.value[pageIndex.value] || null)
const toolIndex = computed(() => Math.max(0, TOOLS.findIndex(t => t.id === tool.value)))
const toolTip = computed(() => TOOL_TIPS[tool.value] || '')
const palette = computed(() => tool.value === 'highlighter' ? HIGHLIGHT_COLORS : INK_COLORS)
const activeLayer = computed(() => {
  const pg = page.value; if (!pg) return null
  return pg.layers.find(l => l.id === pg.activeId) || pg.layers[pg.layers.length - 1]
})
const layersTopFirst = computed(() => {
  const pg = page.value; if (!pg) return []
  const baseId = pg.layers[0].id
  return pg.layers.map((l, idx) => ({ ...l, idx, count: (pg.items || []).filter(it => (it.layerId || baseId) === l.id).length })).slice().reverse()
})

const widthRange = computed(() => {
  switch (tool.value) {
    case 'highlighter': return { min: 8, max: 44 }
    case 'text': return { min: 16, max: 64 }
    case 'shape': return { min: 1, max: 20 }
    case 'pencil': return { min: 1, max: 16 }
    default: return { min: 1, max: 24 }
  }
})
const currentWidth = computed({
  get() {
    switch (tool.value) {
      case 'pen': return penWidth.value
      case 'pencil': return pencilWidth.value
      case 'highlighter': return hlWidth.value
      case 'shape': return shapeWidth.value
      case 'text': return textSize.value
      default: return eraserSize.value
    }
  },
  set(v) {
    const n = Number(v) || 1
    switch (tool.value) {
      case 'pen': penWidth.value = n; break
      case 'pencil': pencilWidth.value = n; break
      case 'highlighter': hlWidth.value = n; break
      case 'shape': shapeWidth.value = n; break
      case 'text': textSize.value = n; break
      default: eraserSize.value = n
    }
  }
})
const selBounds = computed(() => {
  const pg = page.value; if (!pg || !selected.value.size) return null
  return boundsOfItems((pg.items || []).filter(it => selected.value.has(it.id)))
})
const selectedPhotos = computed(() => {
  const pg = page.value; if (!pg || !selected.value.size) return []
  return (pg.items || []).filter(it => it.type === 'photo' && selected.value.has(it.id))
})
const charList = computed(() => Array.from(String((hwPanel.value && hwPanel.value.edited) || '')))
const cursor = computed(() => {
  if (panning.value) return 'grabbing'
  if (spaceDown.value || tool.value === 'hand') return 'grab'
  if (tool.value === 'text') return 'text'
  if (tool.value === 'lasso') return 'default'
  if (tool.value === 'eraser') return 'cell'
  return 'crosshair'
})
const cursorRing = computed(() => {
  if (!modal.value || !hover.visible || panning.value || spaceDown.value || textEdit.value) return null
  if (tool.value === 'eraser') {
    const d = Math.max(10, eraserSize.value)
    return { kind: eraserMode.value === 'whole' ? 'eraser whole' : 'eraser', size: d, left: hover.x - d / 2, top: hover.y - d / 2 }
  }
  if (tool.value === 'pen' || tool.value === 'pencil' || tool.value === 'highlighter') {
    const d = Math.max(9, currentWidth.value * view.scale)
    return { kind: tool.value, size: d, left: hover.x - d / 2, top: hover.y - d / 2 }
  }
  return null
})
const textInputStyle = computed(() => {
  const te = textEdit.value; if (!te) return {}
  return { left: te.sx + 'px', top: (te.sy - 4) + 'px', color: te.color, fontSize: Math.max(13, te.size * view.scale) + 'px' }
})

// ---------- 基础工具 ----------
let raf = 0
let dpr = 1
let act = null
let hlPrev = '#e9e6ff'
const touchPts = new Map()
let pinch = null
let hlAuto = false
let initSeq = 0
const bgCache = new Map()
const photos = new Map()
function clamp(v, a, b) { return Math.max(a, Math.min(b, v)) }
function deep(o) { return JSON.parse(JSON.stringify(o)) }
function requestRender() { if (!raf && mounted.value) raf = requestAnimationFrame(render) }

function bgImageOf(pg) {
  if (!pg || !pg.bg) return null
  const rec = bgCache.get(pg.bg)
  if (rec && rec.img) return rec.img
  if (!rec) ensureBg(pg)
  return null
}
async function ensureBg(pg) {
  if (!pg || !pg.bg) return null
  const rel = pg.bg
  const rec = bgCache.get(rel)
  if (rec && rec.img) return rec.img
  if (rec && rec.loading) return null
  bgCache.set(rel, { loading: true, img: null })
  try {
    const img = await loadImage(assetUrl(rel))
    bgCache.set(rel, { loading: false, img })
    requestRender()
    return img
  } catch (e) {
    bgCache.set(rel, { loading: false, img: null, error: true })
    return null
  }
}

function resizeCanvas() {
  const c = cv.value, w = workspaceRef.value
  if (!c || !w) return
  const cw = Math.max(1, w.clientWidth), ch = Math.max(1, w.clientHeight)
  dpr = Math.min(window.devicePixelRatio || 1, 2)
  const tw = Math.round(cw * dpr), th = Math.round(ch * dpr)
  if (c.width !== tw || c.height !== th) { c.width = tw; c.height = th }
  requestRender()
}

function fitView() {
  const c = cv.value, pg = page.value
  if (!c || !pg) return
  const cw = c.clientWidth, ch = c.clientHeight
  if (!cw || !ch) return
  const b = pageBounds(pg)
  const s = clamp(Math.min((cw - 32) / b.w, (ch - 105) / b.h), 0.01, 2)
  view.scale = s
  view.tx = (cw - b.w * s) / 2 - b.x * s
  view.ty = (ch - b.h * s) / 2 - b.y * s + 6
  requestRender()
}

function focusAnnotation(kind) {
  const pg = page.value, c = cv.value
  if (!pg || !c || pg.bgMode !== 'top') return
  const r = bgTopRect(pg, bgImageOf(pg) || { naturalWidth: pg.w, naturalHeight: pg.h })
  let b
  if (kind === 'bg') b = { x: Math.max(0, r.x - 14), y: Math.max(0, r.y - 14), w: r.w + 28, h: r.h + 28 }
  else {
    const top = Math.max(0, Math.min(pg.h - 40, r.y + r.h + 1))
    b = { x: 0, y: top, w: pg.w, h: Math.max(40, pg.h - top) }
  }
  const cw = c.clientWidth, ch = c.clientHeight
  const s = clamp(Math.min((cw - 36) / b.w, (ch - 118) / b.h), 0.05, 3)
  view.scale = s
  view.tx = (cw - b.w * s) / 2 - b.x * s
  view.ty = (ch - b.h * s) / 2 - b.y * s + 4
  requestRender()
}

function zoomBy(delta) {
  const c = cv.value; if (!c) return
  const cx = c.clientWidth / 2, cy = c.clientHeight / 2
  const old = view.scale
  const [minS, maxS] = zoomRange()
  const ns = clamp(old + delta, minS, maxS)
  if (ns === old) return
  view.tx = cx - (cx - view.tx) * (ns / old)
  view.ty = cy - (cy - view.ty) * (ns / old)
  view.scale = ns
  requestRender()
}
function zoomRange() { return page.value && page.value.infinite ? [Math.min(0.05, view.scale), 12] : [Math.min(0.15, view.scale), 5] }
function onWheel(e) {
  if (!page.value) return
  const c = cv.value; const r = c.getBoundingClientRect()
  const sx = e.clientX - r.left, sy = e.clientY - r.top
  const old = view.scale
  const factor = Math.exp(-e.deltaY * 0.0012)
  const [minS, maxS] = zoomRange()
  const ns = clamp(old * factor, minS, maxS)
  if (ns === old) return
  view.tx = sx - (sx - view.tx) * (ns / old)
  view.ty = sy - (sy - view.ty) * (ns / old)
  view.scale = ns
  requestRender()
}

// ---------- 历史记录 ----------
function snapshot() { return JSON.stringify({ pages: pages.value, pageIndex: pageIndex.value }) }
function pushHistory() {
  const s = snapshot()
  const h = history.value.slice(0, hIndex.value + 1)
  if (h.length && h[h.length - 1] === s) return
  h.push(s)
  if (h.length > 40) h.shift()
  history.value = h
  hIndex.value = h.length - 1
  dirty.value = true
}
// 撤销/重做恢复快照后，把快照里有、但渲染缓存中尚未加载的参考图补载，避免显示「图片未加载」占位
function ensurePhotosFor(pgs) {
  const rels = new Set()
  for (const pg of pgs || []) for (const it of pg.items || []) if (it.type === 'photo' && it.rel) rels.add(it.rel)
  for (const rel of rels) {
    if (!photos.has(rel)) {
      loadImage(assetUrl(rel)).then(img => { photos.set(rel, img); requestRender() }).catch(() => {})
    }
  }
}
function applySnap(s) {
  const o = JSON.parse(s)
  o.pages.forEach(pg => ensureLayers(pg))
  pages.value = o.pages
  pageIndex.value = Math.min(o.pageIndex, o.pages.length - 1)
  ensurePhotosFor(o.pages)
  selected.value = new Set()
  draft.value = null
  act = null
  dirty.value = true
  nextTick(() => { requestRender() })
}
function undo() {
  if (hIndex.value <= 0) return
  if (textEdit.value) commitText()
  hIndex.value -= 1
  applySnap(history.value[hIndex.value])
}
function redo() {
  if (hIndex.value >= history.value.length - 1) return
  if (textEdit.value) commitText()
  hIndex.value += 1
  applySnap(history.value[hIndex.value])
}

// ---------- 渲染 ----------
function drawInfinitePattern(ctx, x0, y0, x1, y1, type) {
  ctx.save()
  if (type === 'blank' || view.scale < 0.08) { ctx.restore(); return }
  if (type === 'dots') {
    ctx.fillStyle = 'rgba(197,180,255,.16)'
    const step = 28
    for (let gx = Math.floor(x0 / step) * step; gx < x1; gx += step) for (let gy = Math.floor(y0 / step) * step; gy < y1; gy += step) {
      ctx.beginPath(); ctx.arc(gx, gy, 1.15, 0, Math.PI * 2); ctx.fill()
    }
  } else if (type === 'grid') {
    ctx.strokeStyle = 'rgba(180,170,255,.075)'; ctx.lineWidth = 1; ctx.beginPath()
    const step = 32
    for (let gx = Math.floor(x0 / step) * step; gx < x1; gx += step) { ctx.moveTo(gx, y0); ctx.lineTo(gx, y1) }
    for (let gy = Math.floor(y0 / step) * step; gy < y1; gy += step) { ctx.moveTo(x0, gy); ctx.lineTo(x1, gy) }
    ctx.stroke()
  } else {
    ctx.strokeStyle = 'rgba(180,170,255,.1)'; ctx.lineWidth = 1; ctx.beginPath()
    const step = 44
    for (let gy = Math.floor(y0 / step) * step; gy < y1; gy += step) { ctx.moveTo(x0, gy); ctx.lineTo(x1, gy) }
    ctx.stroke()
  }
  ctx.restore()
}

function render() {
  raf = 0
  const c = cv.value; if (!c) return
  const cw = c.clientWidth, ch = c.clientHeight
  if (!cw || !ch) return
  const ctx = c.getContext('2d')
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
  ctx.clearRect(0, 0, cw, ch)
  const g = ctx.createLinearGradient(0, 0, cw, ch)
  g.addColorStop(0, '#0b0e19'); g.addColorStop(0.55, '#0e1120'); g.addColorStop(1, '#121427')
  ctx.fillStyle = g; ctx.fillRect(0, 0, cw, ch)
  // 工作区微弱星点
  ctx.save(); ctx.fillStyle = 'rgba(180,161,255,.14)'
  for (let i = 0; i < 26; i++) {
    const px = (i * 197.3) % cw, py = (i * 131.7 + i * i * 11) % ch
    ctx.fillRect(px, py, 1.5, 1.5)
  }
  ctx.restore()

  const pg = page.value
  if (!pg) return
  const bgImg = bgImageOf(pg)
  if (bgImg && (!bgImg.complete || !bgImg.naturalWidth)) ensureBg(pg)
  ctx.save()
  ctx.translate(view.tx, view.ty)
  ctx.scale(view.scale, view.scale)
  if (pg.infinite) {
    const x0 = (-view.tx) / view.scale - 80, y0 = (-view.ty) / view.scale - 80
    const x1 = (cw - view.tx) / view.scale + 80, y1 = (ch - view.ty) / view.scale + 80
    ctx.fillStyle = '#121827'; ctx.fillRect(x0, y0, x1 - x0, y1 - y0)
    drawInfinitePattern(ctx, x0, y0, x1, y1, pg.bgType || 'dots')
    // V11.0：无限画布也按世界坐标绘制底图，底图随笔迹一起缩放/平移，不再固定在屏幕/页面顶端
    if (bgImg && bgImg.complete && bgImg.naturalWidth) {
      const w = pg.w || 1200, h = pg.h || 720
      let ix = 0, iy = 0, iw = w, ih = h
      if (pg.bgMode === 'top') {
        const r = bgTopRect(pg, bgImg)
        ix = r.x; iy = r.y; iw = r.w; ih = r.h
      } else {
        const s = Math.min(w / bgImg.naturalWidth, h / bgImg.naturalHeight)
        iw = bgImg.naturalWidth * s; ih = bgImg.naturalHeight * s
        ix = (w - iw) / 2; iy = (h - ih) / 2
      }
      ctx.save()
      ctx.shadowColor = 'rgba(0,0,0,.45)'; ctx.shadowBlur = 26 / view.scale; ctx.shadowOffsetY = 8 / view.scale
      ctx.fillStyle = '#ffffff'; ctx.fillRect(ix, iy, iw, ih)
      ctx.restore()
      ctx.drawImage(bgImg, ix, iy, iw, ih)
      ctx.save()
      ctx.strokeStyle = 'rgba(180,170,255,.35)'; ctx.lineWidth = 1.5 / view.scale
      ctx.strokeRect(ix, iy, iw, ih)
      ctx.restore()
    }
    drawItems(ctx, orderedItems(pg), { photos })
    if (draft.value) drawItem(ctx, draft.value)
  } else {
    ctx.save()
    ctx.shadowColor = 'rgba(0,0,0,.55)'; ctx.shadowBlur = 38 / view.scale; ctx.shadowOffsetY = 14 / view.scale
    ctx.fillStyle = '#121827'; ctx.fillRect(0, 0, pg.w, pg.h)
    ctx.restore()
    ctx.save()
    ctx.beginPath(); ctx.rect(0, 0, pg.w, pg.h); ctx.clip()
    drawPaper(ctx, pg, { bgImage: bgImg })
    drawItems(ctx, orderedItems(pg), { photos })
    if (draft.value) drawItem(ctx, draft.value)
    ctx.restore()
  }
  // 选区
  if (selected.value.size && tool.value === 'lasso') {
    const b = selBounds.value
    if (b) drawSelectionBox(ctx, b, view.scale)
  }
  // 套索轨迹
  if (act && act.type === 'lasso' && act.poly && act.poly.length > 1) {
    ctx.save()
    ctx.strokeStyle = '#b4a1ff'; ctx.fillStyle = 'rgba(180,161,255,.09)'
    ctx.lineWidth = 1.5 / view.scale; ctx.setLineDash([6 / view.scale, 4 / view.scale])
    ctx.beginPath(); ctx.moveTo(act.poly[0][0], act.poly[0][1])
    for (let i = 1; i < act.poly.length; i++) ctx.lineTo(act.poly[i][0], act.poly[i][1])
    ctx.closePath(); ctx.fill(); ctx.stroke(); ctx.restore()
  }
  ctx.restore()

  // 激光笔（屏幕坐标绘制 + 自动衰减）
  const now = performance.now()
  if (lasers.value.length) {
    const alive = []
    for (const l of lasers.value) {
      const age = now - l.born
      if (age > 900) continue
      alive.push(l)
      const a = 1 - age / 900
      const sx = view.tx + l.x * view.scale, sy = view.ty + l.y * view.scale
      ctx.save()
      ctx.globalAlpha = a * 0.9; ctx.fillStyle = l.color; ctx.shadowColor = l.color; ctx.shadowBlur = 16
      ctx.beginPath(); ctx.arc(sx, sy, Math.max(3, 7 * view.scale), 0, Math.PI * 2); ctx.fill()
      ctx.restore()
    }
    lasers.value = alive
    if (alive.length) requestRender()
  }
}

// ---------- 坐标 / 选区辅助 ----------
function evPos(e) {
  const c = cv.value; const r = c.getBoundingClientRect()
  const sx = e.clientX - r.left, sy = e.clientY - r.top
  return { sx, sy, x: (sx - view.tx) / view.scale, y: (sy - view.ty) / view.scale }
}
function setSelected(ids) { selected.value = new Set(ids || []); requestRender() }
function editableLayerItems(pg) {
  const list = orderedItems(pg).filter(it => { const l = layerOf(pg, it); return l.visible !== false && !l.locked })
  return list
}
function hitHandle(b, x, y) {
  const pad = 6 / view.scale
  const corners = { tl: [b.x - pad, b.y - pad], tr: [b.x + b.w + pad, b.y - pad], bl: [b.x - pad, b.y + b.h + pad], br: [b.x + b.w + pad, b.y + b.h + pad] }
  const tol = 12 / view.scale
  for (const k of ['tl', 'tr', 'bl', 'br']) if (Math.hypot(x - corners[k][0], y - corners[k][1]) <= tol) return k
  return null
}

// ---------- 指针交互 ----------
function penPressure(e, fallbackType) {
  const pt = (e && e.pointerType) || fallbackType || ''
  if (pt !== 'pen') return 0
  const raw = e && e.pressure != null ? Number(e.pressure) : 0.5
  return Number(Math.max(0.05, Math.min(1, raw || 0.5)).toFixed(3))
}
function pointStamp() { return Math.round(performance.now()) }
function updateHover(e) {
  const c = cv.value; if (!c) return
  const r = c.getBoundingClientRect()
  const sx = e.clientX - r.left, sy = e.clientY - r.top
  hover.x = sx; hover.y = sy
  hover.visible = sx >= 0 && sy >= 0 && sx <= r.width && sy <= r.height
}
function clearHover() { hover.visible = false }
function onPointerEnter(e) { updateHover(e) }
function onPointerLeave() { if (!act) clearHover() }

function cancelActiveForGesture() {
  const a = act
  if (!a) return
  if (a.type === 'move' || a.type === 'scale') {
    const pg = page.value
    if (pg && a.orig && a.indices) a.orig.forEach((o, k) => { pg.items[a.indices[k]] = deep(o) })
  } else if (a.type === 'erase' && a.changed) {
    pushHistory()
  } else if (a.type === 'pan') {
    panning.value = false
  }
  act = null; draft.value = null
  requestRender()
}
function startPinch() {
  const pts = Array.from(touchPts.values()).slice(0, 2)
  const c = cv.value; if (!c || pts.length < 2) return
  const r = c.getBoundingClientRect()
  const d0 = Math.max(1, Math.hypot(pts[1].x - pts[0].x, pts[1].y - pts[0].y))
  const mx0 = (pts[0].x + pts[1].x) / 2 - r.left
  const my0 = (pts[0].y + pts[1].y) / 2 - r.top
  pinch = { d0, mx0, my0, tx: view.tx, ty: view.ty, scale: view.scale }
  act = { type: 'pinch', pointerId: null, pointerType: 'touch' }
}
function updatePinch() {
  if (!pinch) return
  const pts = Array.from(touchPts.values()).slice(0, 2)
  const c = cv.value; if (!c || pts.length < 2) return
  const r = c.getBoundingClientRect()
  const d = Math.hypot(pts[1].x - pts[0].x, pts[1].y - pts[0].y)
  const mx = (pts[0].x + pts[1].x) / 2 - r.left
  const my = (pts[0].y + pts[1].y) / 2 - r.top
  const ns = clamp(pinch.scale * (d / pinch.d0), ...zoomRange())
  view.tx = mx - (pinch.mx0 - pinch.tx) * (ns / pinch.scale)
  view.ty = my - (pinch.my0 - pinch.ty) * (ns / pinch.scale)
  view.scale = ns
  requestRender()
}
// 速度自适应稳定：慢速时抑制手抖，快速移动时完全跟随指针避免拖尾感
function smoothPoint(a, rawX, rawY) {
  const mode = stabilizer.value
  const prev = a.smooth || [rawX, rawY]
  const dx = rawX - prev[0], dy = rawY - prev[1]
  const d = Math.hypot(dx, dy)
  let nx = rawX, ny = rawY
  if (mode !== 'off' && d * view.scale < 8) {
    const gain = mode === 'strong' ? 0.42 : 0.68
    nx = prev[0] + dx * gain
    ny = prev[1] + dy * gain
  }
  a.smooth = [nx, ny]
  return [nx, ny]
}
function addDrawSample(a, e, fallbackType) {
  const pos = evPos(e)
  const pts = a.item.points
  const last = pts[pts.length - 1]
  if (!last) { pts.push([pos.x, pos.y, pointStamp(), penPressure(e, fallbackType)]); return true }
  if (Math.hypot(pos.x - last[0], pos.y - last[1]) * view.scale < 0.62) return false
  const [x, y] = smoothPoint(a, pos.x, pos.y)
  if (Math.hypot(x - last[0], y - last[1]) * view.scale < 0.45) return false
  if (pts.length >= 6000) return false
  pts.push([x, y, pointStamp(), penPressure(e, fallbackType)])
  return true
}

function onPointerDown(e) {
  const pg = page.value; if (!pg) return
  updateHover(e)
  if (exportOpen.value) exportOpen.value = false
  if (textEdit.value) { commitText(); return }
  const c = cv.value
  // 触控笔书写时忽略手指/手掌触摸（防误触）；双指触摸进入缩放/平移手势
  if (e.pointerType === 'touch' && act && act.pointerType === 'pen') return
  if (e.pointerType === 'touch') {
    touchPts.set(e.pointerId, { x: e.clientX, y: e.clientY })
    if (touchPts.size >= 2) {
      e.preventDefault()
      if (!pinch) { cancelActiveForGesture(); startPinch() }
      try { c.setPointerCapture(e.pointerId) } catch (_) {}
      return
    }
  }
  if (e.button === 1 || spaceDown.value || tool.value === 'hand') {
    e.preventDefault()
    act = { type: 'pan', sx: e.clientX, sy: e.clientY, tx: view.tx, ty: view.ty, pointerId: e.pointerId, pointerType: e.pointerType }
    panning.value = true
    try { c.setPointerCapture(e.pointerId) } catch (_) {}
    requestRender(); return
  }
  if (e.button !== 0) return
  try { c.setPointerCapture(e.pointerId) } catch (_) {}
  const pos = evPos(e)
  const t = tool.value
  if (!pg.infinite && ['pen','pencil','highlighter','shape','text'].includes(t) && (pos.x < 0 || pos.y < 0 || pos.x > pg.w || pos.y > pg.h)) {
    toast('已超出纸张，开启「无限画布」即可在这里书写', 'info')
    return
  }

  if (t === 'pen' || t === 'pencil' || t === 'highlighter') {
    const layer = activeLayer.value
    if (!layer || layer.locked || layer.visible === false) { toast('当前图层已隐藏或锁定，请在「图层」面板切换或解锁', 'info'); return }
    const w = t === 'pen' ? penWidth.value : t === 'pencil' ? pencilWidth.value : hlWidth.value
    const item = { id: newItemId(), type: 'stroke', tool: t, color: color.value, width: w, points: [[pos.x, pos.y, pointStamp(), penPressure(e)]], layerId: layer.id }
    if (t === 'highlighter') { item.opacity = 0.3; item.pressure = 'ignore' }
    if (t === 'pencil') item.opacity = 0.85
    act = { type: 'draw', item, pointerId: e.pointerId, pointerType: e.pointerType, smooth: [pos.x, pos.y] }
    draft.value = item
    requestRender(); return
  }
  if (t === 'eraser') {
    const layer = activeLayer.value
    if (!layer || layer.locked || layer.visible === false) { toast('当前图层已隐藏或锁定，无法擦除', 'info'); return }
    act = { type: 'erase', changed: false, last: [pos.x, pos.y], pointerId: e.pointerId, pointerType: e.pointerType }
    eraseAt(pos.x, pos.y)
    requestRender(); return
  }
  if (t === 'shape') {
    const layer = activeLayer.value
    if (!layer || layer.locked || layer.visible === false) { toast('当前图层已隐藏或锁定，请在「图层」面板切换或解锁', 'info'); return }
    const item = makeShape(shapeType.value, pos.x, pos.y, layer.id)
    act = { type: 'shape', item, start: pos, pointerId: e.pointerId, pointerType: e.pointerType }
    draft.value = item
    requestRender(); return
  }
  if (t === 'text') {
    const layer = activeLayer.value
    if (!layer || layer.locked || layer.visible === false) { toast('当前图层已隐藏或锁定，无法输入文字', 'info'); return }
    act = null
    startText(pos, e)
    return
  }
  if (t === 'laser') {
    act = { type: 'laser', pointerId: e.pointerId, pointerType: e.pointerType }
    addLaser(pos.x, pos.y)
    return
  }
  if (t === 'lasso') {
    const b = selBounds.value
    if (b && selected.value.size) {
      const handle = hitHandle(b, pos.x, pos.y)
      if (handle) { startScale(handle, pos, b); if (act) { act.pointerId = e.pointerId; act.pointerType = e.pointerType } return }
      const pad = 8 / view.scale
      if (pos.x >= b.x - pad && pos.x <= b.x + b.w + pad && pos.y >= b.y - pad && pos.y <= b.y + b.h + pad) {
        startMove(pos); if (act) { act.pointerId = e.pointerId; act.pointerType = e.pointerType } return
      }
    }
    act = { type: 'lasso', poly: [[pos.x, pos.y]], pointerId: e.pointerId, pointerType: e.pointerType }
    if (selected.value.size) setSelected([])
    requestRender()
  }
}

function onPointerMove(e) {
  updateHover(e)
  if (e.pointerType === 'touch') {
    const tp = touchPts.get(e.pointerId)
    if (tp) { tp.x = e.clientX; tp.y = e.clientY }
    if (pinch) { if (touchPts.size >= 2) updatePinch(); return }
  }
  if (!act) return
  if (act.pointerId != null && e.pointerId != null && e.pointerId !== act.pointerId) return
  if (act.type === 'pinch') return
  if (act.type === 'pan') {
    view.tx = act.tx + (e.clientX - act.sx); view.ty = act.ty + (e.clientY - act.sy)
    requestRender(); return
  }
  if (act.type === 'draw') {
    const coalesced = typeof e.getCoalescedEvents === 'function' ? e.getCoalescedEvents() : null
    const list = coalesced && coalesced.length ? coalesced : [e]
    let changed = false
    for (const ev of list) { if (addDrawSample(act, ev, e.pointerType)) changed = true }
    if (changed) requestRender()
    return
  }
  if (act.type === 'erase') {
    const coalesced = typeof e.getCoalescedEvents === 'function' ? e.getCoalescedEvents() : null
    const list = coalesced && coalesced.length ? coalesced : [e]
    let moved = false
    for (const ev of list) {
      const pos = evPos(ev)
      const [lx, ly] = act.last
      const dist = Math.hypot(pos.x - lx, pos.y - ly)
      if (dist <= 0.001) continue
      const stepW = Math.max(1.5, eraserSize.value * 0.22 / view.scale)
      const steps = Math.max(1, Math.ceil(dist / stepW))
      for (let i = 1; i <= steps; i++) eraseAt(lx + (pos.x - lx) * i / steps, ly + (pos.y - ly) * i / steps)
      act.last = [pos.x, pos.y]; moved = true
    }
    if (moved) requestRender()
    return
  }
  const pos = evPos(e)
  if (act.type === 'shape') {
    updateShape(act.item, act.start, pos)
    requestRender(); return
  }
  if (act.type === 'lasso') {
    const pts = act.poly; const last = pts[pts.length - 1]
    if (Math.hypot(pos.x - last[0], pos.y - last[1]) * view.scale < 1.6) return
    pts.push([pos.x, pos.y])
    requestRender(); return
  }
  if (act.type === 'move') {
    const pg = page.value; if (!pg) return
    const dx = pos.x - act.startX, dy = pos.y - act.startY
    if (!act.moved && Math.hypot(dx, dy) * view.scale < 1) return
    act.moved = true
    act.orig.forEach((o, k) => {
      const clone = deep(o); translateItem(clone, dx, dy)
      pg.items[act.indices[k]] = clone
    })
    requestRender(); return
  }
  if (act.type === 'scale') {
    const pg = page.value; if (!pg) return
    let sx = (pos.x - act.ax) / (act.hx - act.ax)
    let sy = (pos.y - act.ay) / (act.hy - act.ay)
    if (!isFinite(sx)) sx = 1
    if (!isFinite(sy)) sy = 1
    if (act.orig.some(it => it.type === 'photo') || e.shiftKey) {
      const dx = act.hx - act.ax, dy = act.hy - act.ay
      sx = sy = Math.max(0.07, (sx * dx * dx + sy * dy * dy) / Math.max(0.01, dx * dx + dy * dy))
    }
    const minS = 0.07
    if (Math.abs(sx) < minS) sx = (sx < 0 ? -1 : 1) * minS
    if (Math.abs(sy) < minS) sy = (sy < 0 ? -1 : 1) * minS
    act.moved = true
    act.orig.forEach((o, k) => {
      const clone = deep(o); scaleItem(clone, act.ax, act.ay, sx, sy)
      pg.items[act.indices[k]] = clone
    })
    requestRender(); return
  }
  if (act.type === 'laser') { addLaser(pos.x, pos.y) }
}

function onPointerUp(e) {
  if (e.pointerType === 'touch') {
    touchPts.delete(e.pointerId)
    if (pinch) {
      if (touchPts.size < 2) { pinch = null; act = null; panning.value = false; requestRender(); return }
      startPinch(); return
    }
  }
  if (!act) return
  const a = act
  if (a.pointerId != null && e.pointerId != null && e.pointerId !== a.pointerId) return
  act = null
  try { if (cv.value && a.pointerId != null) cv.value.releasePointerCapture(a.pointerId) } catch (_) {}
  if (a.type === 'pan') { panning.value = false; requestRender(); return }
  const pg = page.value
  if (a.type === 'draw') {
    draft.value = null
    if (pg && a.item.points && a.item.points.length >= 1) {
      const pts = a.item.points
      const last = pts[pts.length - 1]
      const endPos = evPos(e)
      if (last && pts.length < 6000 && Math.hypot(endPos.x - last[0], endPos.y - last[1]) * view.scale > 0.9) {
        pts.push([endPos.x, endPos.y, pointStamp(), last.length > 3 ? last[3] : 0])
      }
      pg.items.push(a.item)
      pushHistory()
    }
    requestRender(); return
  }
  if (a.type === 'shape') {
    draft.value = null
    const it = a.item
    updateShape(it, a.start, evPos(e))
    if (pg && shapeIsVisible(it, view.scale)) { pg.items.push(it); pushHistory() }
    requestRender(); return
  }
  if (a.type === 'erase') {
    if (a.changed) pushHistory()
    requestRender(); return
  }
  if (a.type === 'move' || a.type === 'scale') {
    if (a.moved) pushHistory()
    requestRender(); return
  }
  if (a.type === 'lasso') { finishLasso(a); return }
}

function onPointerCancel(e) {
  if (e.pointerType === 'touch') {
    touchPts.delete(e.pointerId)
    if (pinch) {
      if (touchPts.size < 2) { pinch = null; act = null; panning.value = false; requestRender(); return }
      startPinch(); return
    }
  }
  if (!act) return
  const a = act
  if (a.pointerId != null && e.pointerId != null && e.pointerId !== a.pointerId) return
  try { if (cv.value && a.pointerId != null) cv.value.releasePointerCapture(a.pointerId) } catch (_) {}
  cancelActiveForGesture()
}

function finishLasso(a) {
  const pg = page.value; if (!pg) return
  const poly = a.poly || []
  let area = 0
  for (let i = 0; i < poly.length; i++) { const p = poly[i], q = poly[(i + 1) % poly.length]; area += p[0] * q[1] - q[0] * p[1] }
  const items = editableLayerItems(pg)
  if (poly.length < 3 || Math.abs(area / 2) * view.scale * view.scale < 36) {
    // 近似单击：选中点击处最上层的对象
    const x = poly[0] ? poly[0][0] : 0, y = poly[0] ? poly[0][1] : 0
    const top = items.slice().reverse().find(it => hitItem(it, x, y, 7 / view.scale))
    setSelected(top ? [top.id] : [])
    return
  }
  const ids = polygonSelect(items, poly)
  setSelected(ids)
  if (!ids.length) toast('套索内没有可编辑的笔迹（锁定或隐藏的图层不参与选择）', 'info')
}

function makeShape(type, x, y, layerId) {
  const base = { id: newItemId(), color: color.value, width: shapeWidth.value, layerId }
  if (type === 'rect') return { ...base, type: 'rect', x, y, w: 0, h: 0 }
  if (type === 'ellipse') return { ...base, type: 'ellipse', cx: x, cy: y, rx: 0, ry: 0 }
  return { ...base, type: 'line', x1: x, y1: y, x2: x, y2: y, arrow: type === 'arrow' }
}
function updateShape(it, start, cur) {
  if (it.type === 'line') { it.x2 = cur.x; it.y2 = cur.y; return }
  if (it.type === 'rect') { it.x = Math.min(start.x, cur.x); it.y = Math.min(start.y, cur.y); it.w = Math.abs(cur.x - start.x); it.h = Math.abs(cur.y - start.y); return }
  if (it.type === 'ellipse') { it.cx = (start.x + cur.x) / 2; it.cy = (start.y + cur.y) / 2; it.rx = Math.abs(cur.x - start.x) / 2; it.ry = Math.abs(cur.y - start.y) / 2 }
}

function eraseAt(x, y) {
  const pg = page.value; if (!pg || !act) return
  const layer = activeLayer.value; if (!layer) return
  const baseId = pg.layers[0].id
  const isTarget = it => (it.layerId || baseId) === layer.id
  const others = pg.items.filter(it => !isTarget(it))
  const target = pg.items.filter(isTarget)
  let next
  if (eraserMode.value === 'whole') {
    const tol = Math.max(4, eraserSize.value * 0.5) / view.scale
    next = target.filter(it => it.type === 'photo' || !hitItem(it, x, y, tol))
  } else {
    const radius = Math.max(3, eraserSize.value * 0.5) / view.scale
    next = eraseItems(target, x, y, radius, true)
  }
  if (next.length !== target.length || next.some((it, i) => it !== target[i])) {
    const nextIds = new Set(next.map(it => it.id))
    // 局部擦除产生的碎片保持原图层的 layerId；整体替换当前图层内容
    pg.items = [...others, ...next]
    if (selected.value.size) {
      const remain = [...selected.value].filter(id => nextIds.has(id) || others.some(o => o.id === id))
      selected.value = new Set(remain)
    }
    act.changed = true
  }
}

function startMove(pos) {
  const pg = page.value; if (!pg) return
  const ids = selected.value
  const indices = [], orig = []
  pg.items.forEach((it, i) => { if (ids.has(it.id)) { indices.push(i); orig.push(deep(it)) } })
  if (!indices.length) return
  act = { type: 'move', indices, orig, startX: pos.x, startY: pos.y, moved: false }
  requestRender()
}
function startScale(handle, pos, b) {
  const pg = page.value; if (!pg) return
  const ids = selected.value
  const indices = [], orig = []
  pg.items.forEach((it, i) => { if (ids.has(it.id)) { indices.push(i); orig.push(deep(it)) } })
  if (!indices.length) return
  const ax = handle.includes('l') ? b.x + b.w : b.x
  const ay = handle.includes('t') ? b.y + b.h : b.y
  const hx = pos.x, hy = pos.y
  act = { type: 'scale', handle, indices, orig, ax, ay, hx, hy, moved: false }
  requestRender()
}

function addLaser(x, y) {
  lasers.value.push({ x, y, color: color.value, born: performance.now() })
  if (lasers.value.length > 80) lasers.value.splice(0, lasers.value.length - 80)
  requestRender()
}

// ---------- 文本 ----------
function startText(pos, e) {
  const c = cv.value, r = c.getBoundingClientRect()
  textEdit.value = { x: pos.x, y: pos.y, sx: e.clientX - r.left, sy: e.clientY - r.top, value: '', color: color.value, size: textSize.value }
  nextTick(() => { if (textInputRef.value) textInputRef.value.focus() })
}
function commitText() {
  const te = textEdit.value; if (!te) return
  textEdit.value = null
  const val = String(te.value || '').replace(/\s+$/, '')
  if (!val.trim()) { requestRender(); return }
  const pg = page.value; if (!pg) return
  const layer = activeLayer.value
  if (!layer || layer.locked || layer.visible === false) { toast('当前图层已隐藏或锁定，无法写入文字', 'info'); return }
  pg.items.push({ id: newItemId(), type: 'text', x: te.x, y: te.y + te.size * 0.9, text: val, color: te.color, size: te.size, layerId: layer.id })
  pushHistory(); requestRender()
}
function cancelText() { textEdit.value = null; requestRender() }

// ---------- V11.1.0 右键菜单 ----------
function resetZoom() {
  const c = cv.value; if (!c) return
  const cx = c.clientWidth / 2, cy = c.clientHeight / 2
  const old = view.scale, ns = 1
  if (!old) return
  view.tx = cx - (cx - view.tx) * (ns / old)
  view.ty = cy - (cy - view.ty) * (ns / old)
  view.scale = ns
  requestRender()
}
function onCanvasContextMenu(e) {
  if (textEdit.value) commitText()
  const pg = page.value
  const items = [
    { group: '绘图工具' },
    ...TOOLS.map(t => ({
      label: t.name, desc: t.tip, icon: t.icon, checked: tool.value === t.id,
      action: () => setTool(t.id)
    })),
    { sep: true },
    { group: '编辑与视图' },
    { label: '撤销', desc: '回到上一步', icon: Undo2, shortcut: 'Ctrl+Z', disabled: hIndex.value <= 0, action: () => undo() },
    { label: '重做', desc: '恢复刚撤销的操作', icon: Redo2, shortcut: 'Ctrl+Shift+Z', disabled: hIndex.value >= history.value.length - 1, action: () => redo() },
    { label: '适应窗口', desc: '让当前页完整显示在画布中', icon: Maximize2, shortcut: '0 / F', action: () => fitView() },
    { label: '放大 10%', icon: ZoomIn, action: () => zoomBy(0.1) },
    { label: '缩小 10%', icon: ZoomOut, action: () => zoomBy(-0.1) },
    { label: '重置为 100%', desc: '还原 1:1 显示比例', icon: Info, action: () => resetZoom() },
    { label: '全选当前页笔迹', desc: '切换到套索工具并选中可编辑笔迹', icon: Lasso, action: () => { setTool('lasso'); selectAllLasso() } }
  ]
  if (selected.value.size) items.push({ label: '删除所选对象', desc: '删除当前套索选中的 ' + selected.value.size + ' 个对象', icon: Trash2, danger: true, shortcut: 'Delete', action: () => deleteSelected() })
  items.push(
    { sep: true },
    { group: '页面与导出' },
    { label: '新建一页', desc: '在当前页后插入空白页', icon: Plus, action: () => addPage() },
    { label: '复制当前页', desc: '连同笔迹与图层一起复制', icon: Copy, action: () => duplicatePage() },
    { label: showLayers.value ? '关闭图层面板' : '打开图层面板', desc: '管理笔迹图层、显示与锁定', icon: Layers, checked: !!showLayers.value, action: () => toggleLayers() },
    { label: '识别手写', desc: (selected.value.size ? '识别套索选中的 ' : '识别当前页全部 ') + '笔迹', icon: ScanText, action: () => recognizeHandwriting() },
    { label: '导出 PNG', desc: '当前页高清图片', icon: ImagePlus, disabled: exporting.value, action: () => exportPng() },
    { label: '导出 PDF', desc: '全部 ' + pages.value.length + ' 页 · A4 自适应', icon: FileDown, disabled: exporting.value, action: () => exportPdf() },
    { label: mini.value ? '放大回全屏画板' : '切换到画板小窗', desc: mini.value ? '退出小窗并回到全屏' : '浮在其他界面上，随时手写演算', icon: mini.value ? Maximize2 : Minimize2, action: () => toggleMini() }
  )
  items.push(
    { sep: true },
    { group: '完成' },
    { label: '保存并关闭', desc: '保存当前画板内容', icon: Check, shortcut: 'Ctrl+S', action: () => save() },
    { label: '取消并关闭', desc: dirty.value ? '有未保存修改，关闭前会确认' : '放弃本次修改并关闭', icon: X, danger: true, action: () => cancel() }
  )
  openContextMenu(e, {
    title: '画板 · ' + (title.value || '手写画板'),
    subtitle: '缩放 ' + Math.round((view.scale || 1) * 100) + '% · 第 ' + (pageIndex.value + 1) + '/' + pages.value.length + ' 页' + (pg && pg.infinite ? ' · 无限画布' : ''),
    icon: PenTool, tone: 'violet', width: 316, items
  })
}

// ---------- 工具 / 颜色 ----------
function setTool(t) {
  if (textEdit.value) commitText()
  if (t !== 'lasso') setSelected([])
  draft.value = null
  if (t === 'highlighter' && tool.value !== 'highlighter') {
    if (!HIGHLIGHT_COLORS.includes(color.value.toLowerCase())) { hlPrev = color.value; color.value = HIGHLIGHT_COLORS[0]; hlAuto = true } else hlAuto = false
  } else if (t !== 'highlighter' && tool.value === 'highlighter' && hlAuto) {
    color.value = hlPrev; hlAuto = false
  }
  tool.value = t
  requestRender()
}
function selectAllLasso() {
  const pg = page.value; if (!pg) return
  if (tool.value !== 'lasso') return
  setSelected(editableLayerItems(pg).map(it => it.id))
}
function deleteSelected() {
  const pg = page.value; if (!pg || !selected.value.size) return
  const ids = selected.value
  pg.items = pg.items.filter(it => !ids.has(it.id))
  selected.value = new Set()
  pushHistory(); requestRender()
}
function moveSelectedPhotos(dir) {
  const pg = page.value; if (!pg) return
  const ids = new Set(selectedPhotos.value.map(it => it.id)); if (!ids.size) return
  const keep = [], move = []
  for (const it of pg.items || []) (ids.has(it.id) ? move : keep).push(it)
  pg.items = dir === 'front' ? keep.concat(move) : move.concat(keep)
  pushHistory(); requestRender()
  toast(dir === 'front' ? '已把选中的照片移到同一图层最上层' : '已把选中的照片移到同一图层最下层', 'success')
}

// ---------- 图层 ----------
function layerById(id) { const pg = page.value; return pg ? pg.layers.find(l => l.id === id) : null }
function setActiveLayer(id) { const pg = page.value; if (!pg) return; pg.activeId = id; requestRender() }
function addLayer() {
  const pg = page.value; if (!pg) return
  const id = 'L' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5)
  const name = '图层 ' + (pg.layers.length + 1)
  pg.layers.push({ id, name, visible: true, locked: false })
  pg.activeId = id
  pushHistory(); requestRender()
  toast('已新建「' + name + '」并设为当前图层', 'success')
}
function toggleLayerVisibleById(id) {
  const l = layerById(id); if (!l) return
  l.visible = l.visible === false ? true : false
  selected.value = new Set()
  pushHistory(); requestRender()
}
function toggleLayerLockById(id) {
  const l = layerById(id); if (!l) return
  l.locked = !l.locked
  setSelected([])
  pushHistory(); requestRender()
}
async function renameLayerById(id) {
  const l = layerById(id); if (!l) return
  const n = await promptDialog({ title: '重命名图层', message: '输入新的图层名称（最多 24 个字）', value: l.name, placeholder: '图层名称', maxlength: 24, confirmText: '保存' })
  if (n) { l.name = n.slice(0, 24); pushHistory(); requestRender() }
}
function moveLayerById(id, dir) {
  const pg = page.value; if (!pg) return
  const i = pg.layers.findIndex(l => l.id === id); const j = i + dir
  if (i < 0 || j < 0 || j >= pg.layers.length) return
  const arr = pg.layers.slice(); const tmp = arr[i]; arr[i] = arr[j]; arr[j] = tmp
  pg.layers = arr
  pushHistory(); requestRender()
}
async function deleteLayerById(id) {
  const pg = page.value; if (!pg) return
  if (pg.layers.length <= 1) { toast('至少保留一个图层', 'info'); return }
  const l = layerById(id); if (!l) return
  const count = pg.items.filter(it => (it.layerId || pg.layers[0].id) === id).length
  if (count) {
    const ok = await confirmDialog({ title: '删除图层', message: `删除图层「${l.name}」将同时移除其中 ${count} 个对象，确定吗？`, detail: '关闭画板前仍可通过「撤销」恢复这一步操作。', danger: true, confirmText: '删除图层' })
    if (!ok) return
  }
  pg.items = pg.items.filter(it => (it.layerId || pg.layers[0].id) !== id)
  pg.layers = pg.layers.filter(x => x.id !== id)
  if (pg.activeId === id) pg.activeId = pg.layers[pg.layers.length - 1].id
  selected.value = new Set()
  pushHistory(); requestRender()
}

// ---------- 页面 ----------
function switchPage(i) {
  if (i === pageIndex.value || i < 0 || i >= pages.value.length) return
  if (textEdit.value) commitText()
  pageIndex.value = i
  selected.value = new Set(); draft.value = null; act = null
  exportOpen.value = false; hwPanel.value = null
  nextTick(() => { fitView(); requestRender() })
}
function addPage() {
  if (textEdit.value) commitText()
  const cur = page.value
  const pg = makePage({ w: cur ? cur.w : 1200, h: cur ? cur.h : 720, bgType: cur ? cur.bgType : 'dots', infinite: cur ? !!cur.infinite : false })
  if (mode.value === 'annotation' && cur && cur.bg && cur.bgMode === 'top') {
    pg.bg = cur.bg; pg.bgMode = 'top'
    for (const k of ['imgH', 'imgW', 'imgX', 'imgY']) if (cur[k] != null) pg[k] = cur[k]
  }
  const ls = ensureLayers(pg)
  pg.activeId = ls[ls.length - 1].id
  pages.value.splice(pageIndex.value + 1, 0, pg)
  pageIndex.value += 1
  selected.value = new Set(); draft.value = null; act = null
  pushHistory()
  nextTick(() => { fitView(); requestRender() })
}
function duplicatePage() {
  const pg = page.value; if (!pg) return
  const copy = deep(pg)
  copy.id = newPageId()
  const map = {}
  copy.layers.forEach((l, i) => {
    const nid = 'L' + Date.now().toString(36) + i + Math.random().toString(36).slice(2, 5)
    map[l.id] = nid; l.id = nid
  })
  copy.items.forEach(it => { it.id = newItemId(); it.layerId = map[it.layerId] || copy.layers[0].id })
  copy.activeId = map[pg.activeId] || copy.layers[copy.layers.length - 1].id
  pages.value.splice(pageIndex.value + 1, 0, copy)
  pageIndex.value += 1
  selected.value = new Set(); draft.value = null
  pushHistory()
  nextTick(() => { fitView(); requestRender() })
  toast('已复制当前页', 'success')
}
async function deletePage() {
  const pg = page.value; if (!pg) return
  if (pages.value.length <= 1) { toast('至少保留一页画板', 'info'); return }
  if ((pg.items || []).length) {
    const ok = await confirmDialog({ title: '删除画板页面', message: `删除第 ${pageIndex.value + 1} 页（含 ${pg.items.length} 个对象）？`, detail: '关闭画板前仍可通过「撤销」恢复这一步操作。', danger: true, confirmText: '删除页面' })
    if (!ok) return
  }
  pages.value.splice(pageIndex.value, 1)
  if (pageIndex.value >= pages.value.length) pageIndex.value = pages.value.length - 1
  selected.value = new Set(); draft.value = null; act = null
  pushHistory()
  nextTick(() => { fitView(); requestRender() })
}
function setPaperType(t) {
  const pg = page.value; if (!pg) return
  if (textEdit.value) commitText()
  pg.bgType = t
  pushHistory(); requestRender()
}
function toggleInfinite() {
  const pg = page.value; if (!pg) return
  if (textEdit.value) commitText()
  pg.infinite = !pg.infinite
  pushHistory()
  nextTick(() => { fitView(); requestRender() })
  toast(pg.infinite ? '已切换为无限画布：按住空格拖动平移、滚轮缩放；底图与笔迹会一起移动缩放' : '已切换为固定纸张：笔迹限制在当前页面内', 'info')
}

// 只持久化宿主管理的相对路径，避免快照和撤销历史重复复制原图。
const PHOTO_MIME_RE = /^image\/(png|jpe?g|webp|bmp|gif)$/i
const PHOTO_EXT_RE = /\.(png|jpe?g|webp|bmp|gif)$/i
function isPhotoFile(file) {
  if (!file) return false
  return PHOTO_MIME_RE.test(file.type || '') || (!file.type && PHOTO_EXT_RE.test(file.name || ''))
}
function hasFileDrag(e) {
  const dt = e && e.dataTransfer
  if (!dt) return false
  const types = Array.from(dt.types || [])
  if (types.includes('Files')) return true
  if (dt.items && Array.from(dt.items).some(it => it && it.kind === 'file')) return true
  return false
}
function filesFromTransfer(dt) {
  if (!dt) return []
  const direct = Array.from(dt.files || [])
  if (direct.length) return direct
  return Array.from(dt.items || []).filter(it => it && it.kind === 'file').map(it => { try { return it.getAsFile() } catch (e) { return null } }).filter(Boolean)
}
function fileToDataUrl(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(reader.result)
    reader.onerror = () => reject(new Error('无法读取图片'))
    reader.readAsDataURL(file)
  })
}
function ensurePhotoLayer(pg) {
  const cur = activeLayer.value
  if (cur && !cur.locked && cur.visible !== false) return cur
  let layer = pg.layers.find(l => l.visible !== false && !l.locked)
  if (!layer) {
    const id = 'L' + Date.now().toString(36) + Math.random().toString(36).slice(2, 5)
    layer = { id, name: '图片参考', visible: true, locked: false }
    pg.layers.push(layer)
  }
  pg.activeId = layer.id
  return layer
}
function dropPoint(e) {
  const c = cv.value; if (!c) return null
  const r = c.getBoundingClientRect()
  if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) return null
  return evPos(e)
}
function placePhoto(pg, layer, rel, img, pos, ordinal = 0, total = 1) {
  const c = cv.value
  const cw = c ? c.clientWidth : 900, ch = c ? c.clientHeight : 600
  const scale = Math.max(0.03, Math.min(1,
    pg.w * 0.8 / img.naturalWidth, pg.h * 0.74 / img.naturalHeight,
    cw * 0.64 / Math.max(view.scale, 0.01) / img.naturalWidth,
    ch * 0.54 / Math.max(view.scale, 0.01) / img.naturalHeight))
  const w = img.naturalWidth * scale, h = img.naturalHeight * scale
  const off = total > 1 ? (ordinal - (total - 1) / 2) * 30 : 0
  const cx = (pos?.x ?? (cw / 2 - view.tx) / view.scale) + off
  const cy = (pos?.y ?? (ch / 2 - view.ty) / view.scale) + off
  let x = cx - w / 2, y = cy - h / 2
  if (!pg.infinite) { x = clamp(x, 0, Math.max(0, pg.w - w)); y = clamp(y, 0, Math.max(0, pg.h - h)) }
  const id = newItemId()
  if (!Array.isArray(pg.items)) pg.items = []
  pg.items.push({ type: 'photo', id, rel, x, y, w, h, layerId: layer.id })
  return id
}
function finishPhotoInsert(ids, extra = '') {
  if (!ids.length) return
  setTool('lasso'); setSelected(ids); pushHistory()
  const hint = ids.length > 1
    ? `已放入 ${ids.length} 张图片并全部选中，可整组拖动或缩放。`
    : '图片已放入：拖动调整位置，拖角等比缩放；按 P 开始书写，Delete 删除所选'
  toast(hint + extra, 'success')
}

async function insertPhotos(files, pos = null) {
  const pg = page.value
  if (!pg || saving.value || !modal.value) return
  if (photoBusy) { toast('正在插入图片，请稍候', 'info'); return }
  const list = Array.from(files || [])
  const accepted = [], rejected = []
  for (const f of list) {
    if (!isPhotoFile(f)) rejected.push(f?.name || '文件')
    else if (f.size > 24 * 1024 * 1024) rejected.push((f.name || '图片') + '（超过 24MB）')
    else accepted.push(f)
  }
  if (!accepted.length) { toast('请拖入 24 MB 以内的 PNG、JPG、WebP、BMP 或 GIF 图片', 'error'); return }
  const seq = initSeq
  photoBusy = true
  const inserted = []
  let failMsg = ''
  try {
    for (let i = 0; i < accepted.length; i++) {
      try {
        const dataUrl = await fileToDataUrl(accepted[i])
        const result = await call('saveDataUrl', { dataUrl })
        if (result?.error) throw new Error(result.error)
        if (!result?.rel) throw new Error('图片未能保存到本机')
        const img = await loadImage(assetUrl(result.rel))
        if (!modal.value || page.value !== pg || seq !== initSeq) return
        const layer = ensurePhotoLayer(pg)
        const id = placePhoto(pg, layer, result.rel, img, pos, i, accepted.length)
        photos.set(result.rel, img)
        inserted.push(id)
      } catch (e) {
        if (!failMsg) failMsg = (accepted[i]?.name || '图片') + '：' + (e.message || '插入失败')
      }
    }
  } finally { photoBusy = false }
  if (inserted.length) {
    const notes = []
    if (rejected.length) notes.push(`另有 ${rejected.length} 个文件不是支持的图片或超过 24MB`)
    finishPhotoInsert(inserted, notes.length ? '（' + notes.join('；') + '）' : '')
  }
  if (failMsg) toast('部分图片插入失败：' + failMsg, 'error')
  else if (!inserted.length && rejected.length) toast('未插入图片：请使用 24 MB 以内的 PNG、JPG、WebP、BMP 或 GIF', 'error')
}

async function insertPhoto(file = null, pos = null) {
  const pg = page.value
  if (!pg || saving.value || !modal.value || photoBusy) return
  if (file) { await insertPhotos([file], pos); return }
  try {
    const result = await call('pickImage', {}, 120000)
    if (result?.error) throw new Error(result.error)
    if (result?.canceled) return
    if (!result?.rel) throw new Error('图片未能保存到本机')
    const img = await loadImage(assetUrl(result.rel))
    if (!modal.value || saving.value || page.value !== pg) return
    const layer = ensurePhotoLayer(pg)
    const id = placePhoto(pg, layer, result.rel, img, pos, 0, 1)
    photos.set(result.rel, img)
    finishPhotoInsert([id])
  } catch (e) { toast('插图失败：' + e.message, 'error') }
}

function onPhotoDragEnter(e) {
  if (!hasFileDrag(e)) return
  photoDragDepth.n++
  photoDragOver.value = true
}
function onPhotoDragOver(e) {
  if (!hasFileDrag(e)) return
  try { e.dataTransfer.dropEffect = 'copy' } catch (err) {}
  photoDragOver.value = true
}
function onPhotoDragLeave(e) {
  if (!photoDragOver.value) return
  if (!e || !e.relatedTarget) { onPhotoDragEnd(); return }
  photoDragDepth.n = Math.max(0, photoDragDepth.n - 1)
  if (!photoDragDepth.n) photoDragOver.value = false
}
function onPhotoDragEnd() {
  photoDragDepth.n = 0
  photoDragOver.value = false
}
function onPhotoDrop(e) {
  const pos = dropPoint(e)
  const files = filesFromTransfer(e.dataTransfer)
  onPhotoDragEnd()
  if (!files.length) { toast('没有检测到图片文件，请从文件夹拖入 PNG / JPG / WebP 等图片', 'info'); return }
  insertPhotos(files, pos)
}
function onPhotoPaste(e) {
  if (!modal.value || saving.value || state.dialog?.open) return
  if (e.target.closest?.('input,textarea,[contenteditable="true"]')) return
  const files = filesFromTransfer(e.clipboardData).filter(f => isPhotoFile(f) || (f.type || '').startsWith('image/'))
  if (!files.length) return
  e.preventDefault(); e.stopPropagation()
  insertPhotos(files)
}

// 导出时不能直接将跨域虚拟主机图片绘制到需要读取像素的 canvas 上。
async function exportImage(rel) {
  if (!rel) return null
  if (!isHost || /^data:image\//i.test(rel)) return loadImage(assetUrl(rel))
  const r = await call('readAssetBase64', { rel })
  if (r?.dataUrl) return loadImage(r.dataUrl)
  throw new Error(r?.error || '图片无法读取，请检查原图')
}
async function boardPng(pg, width, crop) {
  const assets = new Map()
  for (const rel of photoPaths(pg)) assets.set(rel, await exportImage(rel))
  return pageToPng(pg, await exportImage(pg.bg), width, assets, crop)
}
async function askBoard() {
  const pg = page.value
  if (!pg || exporting.value) return
  if (textEdit.value) commitText()
  exporting.value = true
  try {
    const b = selBounds.value
    const crop = b ? { x: b.x - 12, y: b.y - 12, w: b.w + 24, h: b.h + 24 } : null
    const image = pg.bg || orderedItems(pg).length ? await boardPng(deep(pg), 1600, crop) : ''
    if (!modal.value || page.value !== pg) return
    window.dispatchEvent(new CustomEvent('studymoon-ask', { detail: {
      // 文字模型在没有现成题干时由 QuickAsk 自动执行 OCR。
      text: '',
      image, source: b ? '画板选区' : '画板'
    } }))
  } catch (e) { toast('画板取图失败：' + e.message, 'error') }
  finally { exporting.value = false }
}

// ---------- 底图 ----------
async function setBackground() {
  const pg = page.value; if (!pg) return
  let res
  try { res = await call('pickImage', {}) } catch (e) { toast('选择图片失败', 'error'); return }
  if (!res || res.canceled || !res.rel) return
  if (!await ensureBg({ bg: res.rel })) { toast('底图加载失败，保留原图', 'error'); return }
  if (page.value !== pg || !modal.value) return
  pg.bg = res.rel; pg.bgMode = 'fit'; delete pg.imgH; delete pg.imgW; delete pg.imgX; delete pg.imgY
  pushHistory(); requestRender()
  toast('已设为当前页底图', 'success')
}
function clearBackground() {
  const pg = page.value; if (!pg || !pg.bg) return
  pg.bg = null; delete pg.bgMode; delete pg.imgH; delete pg.imgW; delete pg.imgX; delete pg.imgY
  pushHistory(); requestRender()
}

// ---------- 导出 ----------
function pngToJpeg(dataUrl) {
  return new Promise((resolve, reject) => {
    const img = new Image()
    img.onload = () => {
      const c = document.createElement('canvas'); c.width = img.width; c.height = img.height
      const ctx = c.getContext('2d'); ctx.fillStyle = '#121827'; ctx.fillRect(0, 0, c.width, c.height); ctx.drawImage(img, 0, 0)
      // 直接转成 JPEG 字节，dataURL 字符串用完即弃，避免多页导出时所有页面的 base64 字符串同时驻留
      const durl = c.toDataURL('image/jpeg', 0.92)
      const bin = atob(durl.slice(durl.indexOf(',') + 1))
      const bytes = new Uint8Array(bin.length)
      for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i)
      resolve({ bytes, width: c.width, height: c.height })
    }
    img.onerror = () => reject(new Error('页面渲染失败'))
    img.src = dataUrl
  })
}
async function exportPng() {
  exportOpen.value = false
  if (exporting.value) return
  const pg = page.value; if (!pg) return
  exporting.value = true
  try {
    const dataUrl = await boardPng(deep(pg), 2000)
    const res = await call('saveBase64', { defaultName: (title.value || '画板') + '.png', dataBase64: normalizePngBase64(dataUrl), mime: 'image/png' }, 60000)
    if (res && res.ok) toast('已导出 PNG：' + (res.path || ''), 'success')
    else if (!res || !res.canceled) toast('导出失败：' + ((res && res.error) || '未知错误'), 'error')
  } catch (e) { toast('导出 PNG 失败：' + (e.message || e), 'error') }
  finally { exporting.value = false }
}
async function exportPdf() {
  exportOpen.value = false
  if (exporting.value) return
  exporting.value = true
  try {
    const imgs = []
    for (const pg of deep(pages.value)) {
      const durl = await boardPng(pg, 1600)
      imgs.push(await pngToJpeg(durl))
    }
    const base64 = jpegPagesToPdfBase64(imgs)
    const res = await call('saveBase64', { defaultName: (title.value || '画板') + '.pdf', dataBase64: base64, mime: 'application/pdf' }, 60000)
    if (res && res.ok) toast('已导出 PDF（' + imgs.length + ' 页）：' + (res.path || ''), 'success')
    else if (!res || !res.canceled) toast('导出失败：' + ((res && res.error) || '未知错误'), 'error')
  } catch (e) { toast('导出 PDF 失败：' + (e.message || e), 'error') }
  finally { exporting.value = false }
}

// ---------- M3 手写识别 ----------
function toggleLayers() {
  showLayers.value = !showLayers.value
  if (showLayers.value) hwPanel.value = null
}
function hwStrokeSelection(pg) {
  const selectedOnly = selected.value.size > 0
  const visibleIds = new Set((pg.layers || []).filter(l => l.visible !== false).map(l => l.id))
  const baseId = pg.layers && pg.layers[0] ? pg.layers[0].id : ''
  const strokes = (pg.items || []).filter(it => {
    if (it.type !== 'stroke' || !it.points || !it.points.length) return false
    if (!visibleIds.has(it.layerId || baseId)) return false
    return selectedOnly ? selected.value.has(it.id) : true
  })
  return { strokes, selectedOnly }
}
function renderStrokeCrop(strokes) {
  const b = boundsOfItems(strokes); if (!b || !isFinite(b.x) || !isFinite(b.y)) return null
  const pad = Math.max(20, Math.min(64, Math.max(b.w, b.h) * 0.08))
  const worldW = Math.max(1, b.w + pad * 2), worldH = Math.max(1, b.h + pad * 2)
  const scale = Math.min(3, 1200 / worldW, 1600 / worldH)
  const cw = Math.max(48, Math.ceil(worldW * scale)), ch = Math.max(48, Math.ceil(worldH * scale))
  const c = document.createElement('canvas'); c.width = cw; c.height = ch
  const ctx = c.getContext('2d')
  ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, cw, ch)
  ctx.scale(scale, scale); ctx.translate(pad - b.x, pad - b.y)
  ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.strokeStyle = '#111111'; ctx.fillStyle = '#111111'
  for (const s of strokes) {
    const pts = s.points || []; if (!pts.length) continue
    ctx.lineWidth = Math.max(2.4, Math.min(14, (s.width || 4) * 1.2))
    if (pts.length === 1) { ctx.beginPath(); ctx.arc(pts[0][0], pts[0][1], Math.max(1.3, ctx.lineWidth * 0.45), 0, Math.PI * 2); ctx.fill(); continue }
    ctx.beginPath(); ctx.moveTo(pts[0][0], pts[0][1])
    for (let i = 1; i < pts.length; i++) {
      const p = pts[i - 1], q = pts[i]
      const mx = (p[0] + q[0]) / 2, my = (p[1] + q[1]) / 2
      if (i === 1) ctx.lineTo(mx, my); else ctx.quadraticCurveTo(p[0], p[1], mx, my)
    }
    const last = pts[pts.length - 1]; ctx.lineTo(last[0], last[1]); ctx.stroke()
  }
  return { dataUrl: c.toDataURL('image/png'), bounds: { x: Math.round(b.x - pad), y: Math.round(b.y - pad), w: Math.round(worldW), h: Math.round(worldH) } }
}
let hwReqSeq = 0
function confTone(v) { const n = Number(v) || 0; return n >= 0.9 ? 'ok' : (n >= 0.75 ? 'mid' : 'low') }
async function recognizeHandwriting() {
  const pg = page.value; if (!pg) return
  if (textEdit.value) commitText()
  const sel = hwStrokeSelection(pg)
  if (!sel.strokes.length) {
    toast(sel.selectedOnly ? '所选对象中没有手写笔迹；请用套索圈选钢笔/铅笔/荧光笔笔迹，或取消选择后识别整页' : '当前页没有可见的手写笔迹，请先书写后再识别', 'info')
    return
  }
  const crop = renderStrokeCrop(sel.strokes)
  const payloadStrokes = sel.strokes.map(s => ({
    id: s.id, width: s.width, color: s.color,
    points: (s.points || []).map(p => [p[0], p[1], p[2] || 0, p[3] || 0])
  }))
  showLayers.value = false
  const reqId = ++hwReqSeq
  const panel = { reqId, loading: true, result: {}, edited: '', error: '', dirty: false, charIndex: -1, charNew: '', latexPick: -1, feedbackMsg: '', bounds: crop ? crop.bounds : null, selectedOnly: sel.selectedOnly }
  hwPanel.value = panel
  try {
    const res = await call('handwritingRecognize', { imageBase64: crop ? crop.dataUrl : '', strokes: payloadStrokes, bounds: crop ? crop.bounds : null, selectedOnly: sel.selectedOnly }, 30000)
    if (!hwPanel.value || hwPanel.value.reqId !== reqId) return
    if (!res || res.ok === false) {
      hwPanel.value.loading = false; hwPanel.value.result = res || {}; hwPanel.value.error = (res && res.error) || '手写识别失败'
      return
    }
    hwPanel.value.loading = false; hwPanel.value.result = res; hwPanel.value.edited = res.text || ''
  } catch (e) {
    if (!hwPanel.value || hwPanel.value.reqId !== reqId) return
    hwPanel.value.loading = false; hwPanel.value.error = '手写识别失败：' + (e.message || e)
  }
}
function pickChar(i) {
  const p = hwPanel.value; if (!p) return
  p.charIndex = p.charIndex === i ? -1 : i; p.charNew = ''; p.feedbackMsg = ''
}
function applyCharEdit() {
  const p = hwPanel.value; if (!p || p.charIndex < 0) return
  const chs = Array.from(String(p.charNew || ''))
  if (!chs.length) { toast('请输入用于替换的字符', 'info'); return }
  const arr = Array.from(String(p.edited || ''))
  if (p.charIndex >= arr.length) { p.charIndex = -1; return }
  arr[p.charIndex] = chs[0]
  p.edited = arr.join(''); p.dirty = p.edited !== (p.result.text || ''); p.charIndex = -1; p.charNew = ''; p.feedbackMsg = ''
}
function pickLatex(i) {
  const p = hwPanel.value; if (!p) return
  const c = (p.result.latexCandidates || [])[i]; if (!c) return
  p.latexPick = i; p.edited = c.latex || ''; p.dirty = p.edited !== (p.result.text || '')
  p.charIndex = -1; p.feedbackMsg = ''
}
function insertHandwritingText(useLatex) {
  const p = hwPanel.value, pg = page.value; if (!p || !pg) return
  let val = ''
  if (useLatex) {
    const cs = p.result.latexCandidates || []
    const c = cs[p.latexPick] || cs[0]
    val = String((c && c.latex) || p.result.latex || '').trim()
  } else val = String(p.edited || '').trim()
  if (!val) { toast(useLatex ? '没有可插入的 LaTeX 候选' : '请先填写或修改识别文字', 'info'); return }
  let layer = activeLayer.value
  if (!layer || layer.locked || layer.visible === false) {
    layer = (pg.layers || []).find(l => l.visible !== false && !l.locked)
    if (!layer) { toast('当前没有可写入的可见未锁定图层，请先在「图层」面板解锁', 'info'); return }
    pg.activeId = layer.id
  }
  const b = p.bounds || { x: 40, y: 40, w: 0, h: 0 }
  const x = clamp(b.x + 4, 8, Math.max(8, (pg.w || 1200) - 140))
  const y = clamp(b.y + b.h + 28, 28, Math.max(28, (pg.h || 720) - 24))
  pg.items.push({ id: newItemId(), type: 'text', x, y, text: val, color: '#e9e6ff', size: useLatex ? 22 : 24, layerId: layer.id })
  pushHistory(); requestRender()
  toast(useLatex ? '已插入 LaTeX 文本块，原始手写笔迹已保留' : '已插入识别文本块，原始手写笔迹已保留', 'success')
}
async function recordHandwritingFeedback(accurate) {
  const p = hwPanel.value; if (!p || !p.result || p.loading) return
  const reqId = p.reqId
  const original = String(p.result.preCalibrationText != null ? p.result.preCalibrationText : (p.result.rawText != null ? p.result.rawText : (p.result.text || '')))
  const corrected = String(p.edited || '').trim()
  if (!accurate && !corrected) { toast('请先修改识别文字，再记录纠正', 'info'); return }
  try {
    const res = await call('handwritingFeedback', {
      original,
      corrected: accurate ? original : corrected,
      category: p.result.category || '',
      confidence: p.result.confidence || 0,
      accepted: !!accurate
    }, 15000)
    if (!hwPanel.value || hwPanel.value.reqId !== reqId) return
    hwPanel.value.feedbackMsg = res && res.ok ? (res.info || (accurate ? '已记录：本次识别准确' : '已记录纠正')) : ((res && res.error) || '反馈记录失败')
  } catch (e) { if (hwPanel.value && hwPanel.value.reqId === reqId) hwPanel.value.feedbackMsg = '反馈记录失败：' + (e.message || e) }
}

// ---------- 画板小窗 ----------
function miniViewport() { return { w: window.innerWidth, h: window.innerHeight } }
function clampMiniBox() {
  const vp = miniViewport()
  miniBox.w = Math.max(320, Math.min(Math.max(320, vp.w - 12), miniBox.w || 480))
  miniBox.h = Math.max(240, Math.min(Math.max(240, vp.h - 12), miniBox.h || 400))
  miniBox.x = Math.max(6, Math.min(miniBox.x, Math.max(6, vp.w - miniBox.w - 6)))
  miniBox.y = Math.max(6, Math.min(miniBox.y, Math.max(6, vp.h - miniBox.h - 6)))
}
function loadMiniBox() {
  const vp = miniViewport()
  let saved = null
  try { saved = JSON.parse(localStorage.getItem(MINI_BOX_KEY) || 'null') } catch (e) {}
  if (saved && [saved.w, saved.h, saved.x, saved.y].every(Number.isFinite)) {
    Object.assign(miniBox, { w: saved.w, h: saved.h, x: saved.x, y: saved.y })
  } else {
    miniBox.w = Math.min(500, Math.max(340, vp.w - 40))
    miniBox.h = Math.min(420, Math.max(280, vp.h - 120))
    miniBox.x = Math.max(10, vp.w - miniBox.w - 34)
    miniBox.y = Math.max(52, vp.h - miniBox.h - 76)
  }
  clampMiniBox()
}
function saveMiniBox() { try { localStorage.setItem(MINI_BOX_KEY, JSON.stringify(miniBox)) } catch (e) {} }
function onMiniWindowResize() { if (mini.value) { clampMiniBox(); resizeCanvas(); requestRender() } }
function toggleMini() { if (mini.value) exitMini(); else enterMini() }
function enterMini() {
  if (textEdit.value) commitText()
  showLayers.value = false; exportOpen.value = false; hwPanel.value = null
  loadMiniBox()
  mini.value = true
  nextTick(() => { resizeCanvas(); fitView(); requestRender() })
}
function exitMini() {
  if (!mini.value) return
  mini.value = false
  saveMiniBox()
  nextTick(() => { resizeCanvas(); fitView(); requestRender() })
}
function onTopPointerDown(e) {
  if (!mini.value) return
  if (e.button !== undefined && e.button !== 0) return
  if (e.target && e.target.closest && e.target.closest('button, input, select, textarea, label, a, .cs-export-menu')) return
  e.preventDefault()
  miniDragging.value = true
  miniDrag.mode = 'move'; miniDrag.sx = e.clientX; miniDrag.sy = e.clientY; miniDrag.ox = miniBox.x; miniDrag.oy = miniBox.y
  window.addEventListener('pointermove', onMiniDragMove)
  window.addEventListener('pointerup', onMiniDragEnd)
}
function onTopDblClick(e) {
  if (!mini.value) return
  if (e.target && e.target.closest && e.target.closest('button, input, select, textarea, label')) return
  exitMini()
}
function startMiniResize(e) {
  if (!mini.value) return
  miniDragging.value = true
  miniDrag.mode = 'resize'; miniDrag.sx = e.clientX; miniDrag.sy = e.clientY; miniDrag.ow = miniBox.w; miniDrag.oh = miniBox.h
  window.addEventListener('pointermove', onMiniDragMove)
  window.addEventListener('pointerup', onMiniDragEnd)
}
function onMiniDragMove(e) {
  if (!miniDragging.value || !mini.value) return
  if (miniDrag.mode === 'resize') {
    miniBox.w = miniDrag.ow + (e.clientX - miniDrag.sx)
    miniBox.h = miniDrag.oh + (e.clientY - miniDrag.sy)
  } else {
    miniBox.x = miniDrag.ox + (e.clientX - miniDrag.sx)
    miniBox.y = miniDrag.oy + (e.clientY - miniDrag.sy)
  }
  clampMiniBox()
}
function onMiniDragEnd() {
  if (!miniDragging.value) return
  miniDragging.value = false
  saveMiniBox()
  window.removeEventListener('pointermove', onMiniDragMove)
  window.removeEventListener('pointerup', onMiniDragEnd)
}

// ---------- 保存 / 取消 ----------
async function save() {
  if (saving.value || act) return
  if (textEdit.value) commitText()
  const m = modal.value; if (!m) return
  const out = deep(pages.value)
  saving.value = true
  try {
    if (!m.onSave) throw new Error('没有保存位置，可先导出画板')
    const result = await m.onSave(out, title.value.trim() || m.title)
    if (result === false || result === null || modal.value !== m) return
    dirty.value = false
    closeCanvas()
  } catch (e) { toast('保存失败，请重试：' + e.message, 'error') }
  finally { saving.value = false }
}
async function cancel() {
  if (saving.value) return
  if (dirty.value) {
    const ok = await confirmDialog({ title: '放弃未保存的修改？', message: '画板有尚未保存的修改，关闭后这些修改将丢失。', confirmText: '放弃并关闭', cancelText: '继续编辑', danger: true })
    if (!ok) return
  }
  closeCanvas()
}
function onMaskDown() { if (textEdit.value) commitText() }

// ---------- 键盘 ----------
function syncSpace() { spaceDown.value = false; panning.value = false }
function handleKeydown(e) {
  if (!modal.value || !mounted.value || saving.value || e.isComposing || e.defaultPrevented || e.target?.closest?.('.moon-ask')) return
  if (state.dialog && state.dialog.open) return
  const t = e.target
  if (mini.value && !t.closest?.('.cs-shell') && t !== document.body) return
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); save(); return }
  const typing = t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.tagName === 'SELECT' || t.isContentEditable)
  if (e.code === 'Space' && !typing) {
    e.preventDefault()
    if (!spaceDown.value) { spaceDown.value = true; requestRender() }
    return
  }
  if (typing) return
  if (e.key === 'Escape') {
    e.preventDefault()
    if (textEdit.value) { cancelText(); return }
    if (hwPanel.value) { hwPanel.value = null; return }
    if (selected.value.size) { setSelected([]); return }
    if (showLayers.value) { showLayers.value = false; return }
    if (exportOpen.value) { exportOpen.value = false; return }
    if (mini.value) { exitMini(); return }
    cancel(); return
  }
  const k = e.key.toLowerCase()
  if (e.ctrlKey || e.metaKey) {
    if (k === 'z') { e.preventDefault(); if (e.shiftKey) redo(); else undo(); return }
    if (k === 'y') { e.preventDefault(); redo(); return }
    if (k === 'a' && tool.value === 'lasso') { e.preventDefault(); selectAllLasso(); return }
    return
  }
  if (e.altKey) return
  if (e.key === 'Delete' || e.key === 'Backspace') {
    if (selected.value.size) { e.preventDefault(); deleteSelected() }
    return
  }
  if (e.key === '[') { currentWidth.value = Math.max(widthRange.value.min, currentWidth.value - 1); return }
  if (e.key === ']') { currentWidth.value = Math.min(widthRange.value.max, currentWidth.value + 1); return }
  if (k === '0' || k === 'f') { e.preventDefault(); fitView(); return }
  if (e.key === '+' || e.key === '=') { e.preventDefault(); zoomBy(0.12); return }
  if (e.key === '-' || e.key === '_') { e.preventDefault(); zoomBy(-0.12); return }
  const n = parseInt(e.key, 10)
  if (n >= 1 && n <= 9) { setTool(TOOLS[n - 1].id); return }
  if (k === 'p') setTool('pen')
  else if (k === 'e') setTool('eraser')
  else if (k === 'l') setTool('lasso')
  else if (k === 't') setTool('text')
  else if (k === 'r' || k === 's') setTool('shape')
  else if (k === 'g') setTool('hand')
}
function handleKeyup(e) {
  if (e.code === 'Space') { spaceDown.value = false; requestRender() }
}
function handleWindowBlur() {
  spaceDown.value = false; panning.value = false
  touchPts.clear(); pinch = null
  onPhotoDragEnd()
  if (act) cancelActiveForGesture()
  clearHover()
  if (textEdit.value) commitText()
}

// ---------- 初始化 ----------
async function init(m) {
  const seq = ++initSeq
  if (!m) return
  photos.clear()
  bgCache.clear()
  title.value = m.title || '手写画板'
  mode.value = m.mode || 'handwriting'
  mini.value = !!m.mini
  if (mini.value) loadMiniBox()
  tool.value = m.initialTool && TOOLS.some(t => t.id === m.initialTool) ? m.initialTool : 'pen'
  color.value = '#e9e6ff'; hlAuto = false; hlPrev = '#e9e6ff'
  penWidth.value = 5; pencilWidth.value = 4; hlWidth.value = 18; shapeWidth.value = 4; textSize.value = 30; eraserSize.value = 28
  shapeType.value = 'line'; eraserMode.value = 'partial'; stabilizer.value = 'standard'
  touchPts.clear(); pinch = null; hover.visible = false
  exportOpen.value = false; showLayers.value = false; exporting.value = false; hwPanel.value = null
  selected.value = new Set(); draft.value = null; lasers.value = []; textEdit.value = null; act = null; panning.value = false; spaceDown.value = false
  photoBusy = false; onPhotoDragEnd()
  view.scale = 1; view.tx = 0; view.ty = 0

  let pgs = deep(m.pages || [])
  if (!pgs.length) {
    if (m.background) {
      let img = null
      try { img = await loadImage(assetUrl(m.background)); bgCache.set(m.background, { loading: false, img }) } catch (e) { bgCache.set(m.background, { loading: false, img: null, error: true }) }
      if (seq !== initSeq || !state.modals.canvas) return
      const iw = img && img.naturalWidth ? img.naturalWidth : 900
      const ih = img && img.naturalHeight ? img.naturalHeight : 380
      const W = 900, maxImgH = 620
      let imgW = W, imgH = ih * W / iw
      if (imgH > maxImgH) { imgH = maxImgH; imgW = Math.max(320, imgH * iw / ih) }
      imgH = Math.round(imgH); imgW = Math.round(imgW)
      const imgX = Math.round((W - imgW) / 2)
      const extra = imgH <= 360 ? 360 : 420
      const pg = makePage({ w: W, h: imgH + extra, bg: m.background, bgType: 'dots' })
      pg.bgMode = 'top'; pg.imgH = imgH; pg.imgW = imgW; pg.imgX = imgX; pg.imgY = 0
      const ls = ensureLayers(pg); pg.activeId = ls[ls.length - 1].id
      pgs = [pg]
    } else {
      const pg = makePage({ w: 1200, h: 720, bgType: 'dots', infinite: m.mode === 'infinite' })
      const ls = ensureLayers(pg); pg.activeId = ls[ls.length - 1].id
      pgs = [pg]
    }
  }
  pgs.forEach(pg => {
    ensureLayers(pg)
    if (pg.infinite == null) pg.infinite = false
    if (!pg.activeId || !pg.layers.some(l => l.id === pg.activeId)) pg.activeId = pg.layers[pg.layers.length - 1].id
  })
  pages.value = pgs
  pageIndex.value = 0
  dirty.value = false
  history.value = [snapshot()]
  hIndex.value = 0
  await nextTick()
  if (seq !== initSeq || !modal.value) return
  if (workspaceRef.value && window.ResizeObserver) {
    ro?.disconnect()
    ro = new ResizeObserver(resizeCanvas)
    ro.observe(workspaceRef.value)
  }
  resizeCanvas()
  fitView()
  requestRender()
  pgs.forEach(pg => { if (pg.bg) ensureBg(pg) })
  const paths = new Set(pgs.flatMap(pg => (pg.items || []).filter(it => it.type === 'photo').map(it => it.rel)))
  for (const rel of paths) {
    try {
      const img = await loadImage(assetUrl(rel))
      if (seq !== initSeq) return
      photos.set(rel, img); requestRender()
    } catch (e) { if (seq === initSeq) toast('有一张画板图片未能加载，原引用已保留', 'error') }
  }
}

let ro = null
watch(modal, async (m) => {
  if (!mounted.value) return
  if (m) await init(m)
  else {
    initSeq++
    ro?.disconnect(); ro = null
    photos.clear(); bgCache.clear()
    if (raf) { cancelAnimationFrame(raf); raf = 0 }
    act = null; draft.value = null; textEdit.value = null; lasers.value = []; panning.value = false; spaceDown.value = false; hwPanel.value = null
    mini.value = false; onMiniDragEnd(); onPhotoDragEnd()
    touchPts.clear(); pinch = null; clearHover()
  }
}, { flush: 'post' })

onMounted(() => {
  mounted.value = true
  window.addEventListener('keydown', handleKeydown)
  window.addEventListener('keyup', handleKeyup)
  window.addEventListener('blur', handleWindowBlur)
  window.addEventListener('paste', onPhotoPaste, true)
  window.addEventListener('dragend', onPhotoDragEnd)
  window.addEventListener('resize', onMiniWindowResize)
  if (modal.value) init(modal.value)
})
onBeforeUnmount(() => {
  mounted.value = false
  initSeq++
  window.removeEventListener('keydown', handleKeydown)
  window.removeEventListener('keyup', handleKeyup)
  window.removeEventListener('blur', handleWindowBlur)
  window.removeEventListener('paste', onPhotoPaste, true)
  window.removeEventListener('dragend', onPhotoDragEnd)
  if (ro) { ro.disconnect(); ro = null }
  if (raf) { cancelAnimationFrame(raf); raf = 0 }
  onMiniDragEnd()
  window.removeEventListener('resize', onMiniWindowResize)
})
</script>

<style scoped>
.cs-overlay { position: fixed; inset: 0; z-index: 420; display: flex; align-items: center; justify-content: center; background: rgba(6, 8, 16, .78); backdrop-filter: blur(10px); padding: 14px; }
.cs-shell { position: relative; width: 100%; height: 100%; max-width: 1680px; display: flex; flex-direction: column; border-radius: 18px; overflow: hidden; background: var(--bg); border: 1px solid var(--line-strong); box-shadow: 0 30px 90px rgba(0, 0, 0, .6); }

/* top */
.cs-top { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 8px 12px; background: var(--side); border-bottom: 1px solid var(--line); flex-shrink: 0; flex-wrap: wrap; }
.cs-title-area { display: flex; align-items: center; gap: 8px; min-width: min(260px,100%); flex: 1; }
.cs-logo { width: 28px; height: 28px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.cs-logo.anno { background: var(--amber-soft); color: var(--amber); }
.cs-title-input { min-width: 80px; max-width: 230px; width: 100%; height: 30px; padding: 0 8px; border-radius: 8px; border: 1px solid transparent; background: transparent; font-size: 14px; font-weight: 750; color: var(--text); outline: none; }
.cs-title-input:hover { background: var(--field); }
.cs-title-input:focus { background: var(--field); border-color: var(--accent); }
.cs-badge { font-size: 10.5px; font-weight: 700; padding: 3px 8px; border-radius: 99px; background: var(--accent-soft); color: var(--accent); white-space: nowrap; flex-shrink: 0; }
.cs-badge.anno { background: var(--amber-soft); color: var(--amber); }
.cs-dirty { font-size: 10.5px; color: var(--amber); white-space: nowrap; flex-shrink: 0; }
.cs-top-actions { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; justify-content: flex-end; }
.cs-icon-btn { width: 30px; height: 30px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); flex-shrink: 0; transition: all var(--t-fast); }
.cs-icon-btn:hover:not(:disabled) { background: var(--field); color: var(--text); }
.cs-icon-btn:active:not(:disabled) { transform: scale(.94); }
.cs-icon-btn:disabled { opacity: .32; }
.cs-icon-btn.danger:hover { color: var(--danger); background: var(--pink-soft); }
.cs-sep { width: 1px; height: 18px; background: var(--line); margin: 0 3px; flex-shrink: 0; }
.cs-toggle { display: inline-flex; align-items: center; gap: 6px; font-size: 11.5px; color: var(--muted); cursor: pointer; padding: 4px 6px; border-radius: 7px; white-space: nowrap; user-select: none; }
.cs-toggle:hover { color: var(--text); }
.cs-toggle input { position: absolute; width: 1px; height: 1px; opacity: 0; clip-path: inset(50%); pointer-events: none; }
.cs-toggle input:focus-visible + .tog-track { outline: 2px solid var(--accent); outline-offset: 2px; }
.tog-track { width: 28px; height: 16px; border-radius: 99px; background: var(--field); border: 1px solid var(--line-strong); position: relative; transition: background var(--t-fast); flex-shrink: 0; }
.tog-track i { position: absolute; left: 2px; top: 2px; width: 10px; height: 10px; border-radius: 50%; background: var(--muted); transition: transform var(--t-fast); }
.cs-toggle input:checked + .tog-track { background: var(--accent); border-color: var(--accent); }
.cs-toggle input:checked + .tog-track i { transform: translateX(12px); background: var(--accent-ink); }
.cs-select { height: 30px; padding: 0 6px; border-radius: 8px; border: 1px solid var(--line); background: var(--field); font-size: 11.5px; color: var(--text-2); outline: none; cursor: pointer; flex-shrink: 0; }
.cs-select:hover { border-color: var(--line-strong); }
.cs-btn { display: inline-flex; align-items: center; gap: 4px; height: 30px; padding: 0 9px; border-radius: 8px; font-size: 11.5px; font-weight: 600; color: var(--muted); background: var(--field); border: 1px solid var(--line); transition: all var(--t-fast); white-space: nowrap; flex-shrink: 0; }
.cs-btn:hover { color: var(--text); border-color: var(--line-strong); }
.cs-btn:active { transform: scale(.96); }
.cs-btn.active { color: var(--accent); border-color: color-mix(in srgb, var(--accent) 45%, transparent); background: var(--accent-soft); }
.cs-btn.mini { height: 25px; padding: 0 8px; font-size: 11px; border-radius: 7px; }
.cs-btn.mini.primary { background: var(--accent); color: var(--accent-ink); border-color: transparent; font-weight: 650; }
.cs-btn.mini.primary:hover { filter: brightness(1.06); color: var(--accent-ink); }
.cs-btn.cs-cancel { background: transparent; }
.cs-btn.cs-save { background: linear-gradient(135deg, var(--accent), var(--mint)); color: var(--accent-ink); border-color: transparent; font-weight: 750; padding: 0 12px; }
.cs-btn.cs-save:hover { filter: brightness(1.06); color: var(--accent-ink); }

.cs-export-wrap { position: relative; }
.cs-export-menu { position: absolute; right: 0; top: 34px; z-index: 30; width: 218px; padding: 5px; border-radius: 12px; box-shadow: var(--shadow-lg); display: flex; flex-direction: column; gap: 2px; }
.cs-export-menu button { display: flex; align-items: center; gap: 9px; padding: 8px 9px; border-radius: 8px; text-align: left; color: var(--text-2); transition: all var(--t-fast); }
.cs-export-menu button:hover { background: var(--accent-soft); color: var(--text); }
.cs-export-menu button :deep(svg) { color: var(--accent); flex-shrink: 0; }
.cs-export-menu b { display: block; font-size: 12px; font-weight: 700; }
.cs-export-menu small { display: block; font-size: 10px; color: var(--faint); margin-top: 1px; }

/* body */
.cs-body { flex: 1; display: flex; min-height: 0; }
.cs-rail { width: 58px; flex-shrink: 0; background: var(--side); border-right: 1px solid var(--line); position: relative; padding: 8px 6px; display: flex; flex-direction: column; gap: 4px; overflow-y: auto; }
.tool-indicator { position: absolute; left: 6px; top: 8px; width: 46px; height: 42px; border-radius: 11px; background: linear-gradient(135deg, var(--accent-soft), color-mix(in srgb, var(--accent) 22%, transparent)); border: 1px solid color-mix(in srgb, var(--accent) 38%, transparent); transition: transform 180ms var(--ease); pointer-events: none; }
.tool-btn { position: relative; z-index: 1; width: 46px; height: 42px; flex-shrink: 0; border-radius: 11px; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px; color: var(--faint); transition: color var(--t-fast); }
.tool-btn span { font-size: 9px; line-height: 1; font-weight: 600; }
.tool-btn:hover { color: var(--text-2); }
.tool-btn.active { color: var(--accent); }
.tool-btn:active { transform: scale(.94); }

.cs-workspace { flex: 1; min-width: 0; position: relative; overflow: hidden; background: #0b0e19; }
.cs-cursor-ring { position: absolute; z-index: 14; border-radius: 50%; pointer-events: none; border: 1.5px solid rgba(244, 241, 255, .78); box-shadow: 0 0 0 1px rgba(10, 12, 22, .45), 0 0 8px rgba(180, 161, 255, .22); transform: translateZ(0); }
.cs-cursor-ring.eraser { border-color: rgba(255, 209, 139, .95); background: rgba(255, 209, 139, .08); box-shadow: 0 0 0 1px rgba(10, 12, 22, .4); }
.cs-cursor-ring.eraser.whole { border-style: dashed; }
.cs-cursor-ring.pen, .cs-cursor-ring.pencil { opacity: .72; }
.cs-cursor-ring.highlighter { border-color: rgba(255, 209, 139, .8); opacity: .78; }
.cs-canvas { position: absolute; inset: 0; width: 100%; height: 100%; display: block; touch-action: none; }
.cs-options { position: absolute; left: 14px; top: 12px; z-index: 12; display: flex; align-items: center; gap: 9px; padding: 6px 10px; border-radius: 12px; max-width: calc(100% - 28px); flex-wrap: wrap; border: 1px solid rgba(255, 255, 255, .1); background: rgba(22, 25, 37, .82); color: #e9e8f5; box-shadow: 0 8px 24px rgba(0, 0, 0, .35); }
.cs-options .opt-label { font-size: 10.5px; color: #9299b3; white-space: nowrap; }
.cs-options .opt-val { font-size: 10.5px; color: #e9e8f5; min-width: 22px; text-align: right; font-variant-numeric: tabular-nums; }
.cs-options .opt-sep { width: 1px; height: 18px; background: rgba(255, 255, 255, .12); }
.cs-options .opt-note { font-size: 10.5px; color: #9299b3; white-space: nowrap; }
.cs-options .opt-note.strong { color: #e9e8f5; font-weight: 700; }
.cs-options .opt-slider { display: flex; align-items: center; gap: 6px; }
.cs-options input[type="range"] { width: 86px; accent-color: var(--accent); height: 4px; cursor: pointer; }
.opt-shapes { display: flex; align-items: center; gap: 3px; }
.shape-btn { width: 26px; height: 26px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: #9299b3; transition: all var(--t-fast); }
.shape-btn:hover { color: #f1f2f8; background: rgba(255, 255, 255, .08); }
.shape-btn.on { color: var(--accent); background: rgba(180, 161, 255, .2); }
.opt-colors { display: flex; align-items: center; gap: 5px; }
.swatch { width: 19px; height: 19px; border-radius: 50%; border: 2px solid rgba(255, 255, 255, .16); flex-shrink: 0; transition: transform var(--t-fast); position: relative; }
.swatch:hover { transform: scale(1.14); }
.swatch.on { border-color: #fff; box-shadow: 0 0 0 2px rgba(180, 161, 255, .65); transform: scale(1.08); }
.swatch.custom { background: conic-gradient(#ff879d, #ffd18b, #66d9b7, #8fcaff, #b4a1ff, #ff879d); display: inline-flex; align-items: center; justify-content: center; color: #10121c; overflow: hidden; cursor: pointer; }
.swatch.custom input { position: absolute; inset: 0; opacity: 0; width: 100%; height: 100%; cursor: pointer; }
.opt-seg { display: inline-flex; padding: 2px; border-radius: 8px; background: rgba(255, 255, 255, .07); }
.opt-seg button { height: 24px; padding: 0 9px; border-radius: 6px; font-size: 11px; color: #9299b3; transition: all var(--t-fast); white-space: nowrap; }
.opt-seg button.on { background: var(--accent); color: #14141f; font-weight: 700; }

.cs-text-input { position: absolute; z-index: 20; min-width: 150px; max-width: 70%; min-height: 1.4em; padding: 2px 5px; border-radius: 6px; border: 1px dashed var(--accent); background: rgba(16, 18, 28, .72); outline: none; resize: both; overflow: hidden; font-family: "KaiTi", "STKaiti", "Segoe Print", "Microsoft YaHei UI", sans-serif; line-height: 1.2; white-space: pre; backdrop-filter: blur(3px); box-shadow: 0 6px 20px rgba(0, 0, 0, .35); }
.cs-text-input::placeholder { color: rgba(180, 161, 255, .55); }

.cs-hint { position: absolute; left: 50%; top: 64px; transform: translateX(-50%); z-index: 11; display: inline-flex; align-items: center; gap: 6px; padding: 7px 12px; border-radius: 99px; font-size: 11.5px; color: #d9d6ee; background: rgba(22, 25, 37, .86); border: 1px solid rgba(255, 255, 255, .1); max-width: calc(100% - 40px); text-align: center; pointer-events: none; }
.cs-hint :deep(svg) { color: var(--amber); flex-shrink: 0; }
.cs-hint.bottom { top: auto; bottom: 14px; }
.cs-pan-badge { position: absolute; left: 50%; bottom: 58px; transform: translateX(-50%); z-index: 11; padding: 4px 11px; border-radius: 99px; background: rgba(180, 161, 255, .2); color: #e6e0ff; font-size: 11px; border: 1px solid rgba(180, 161, 255, .35); pointer-events: none; backdrop-filter: blur(6px); }

.cs-zoom { position: absolute; right: 14px; bottom: 12px; z-index: 12; display: flex; align-items: center; gap: 1px; padding: 3px; border-radius: 11px; background: rgba(22, 25, 37, .84); border: 1px solid rgba(255, 255, 255, .1); color: #c9c6e2; box-shadow: 0 8px 22px rgba(0, 0, 0, .35); }
.cs-zoom button { height: 27px; min-width: 27px; padding: 0 5px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: #c9c6e2; font-size: 11px; transition: all var(--t-fast); }
.cs-zoom button:hover { background: rgba(255, 255, 255, .1); color: #fff; }
.zoom-pct { min-width: 46px !important; font-variant-numeric: tabular-nums; font-weight: 600; }
.zsep { width: 1px; height: 15px; background: rgba(255, 255, 255, .12); margin: 0 2px; }
.cs-exporting { position: absolute; inset: 0; z-index: 25; display: flex; align-items: center; justify-content: center; gap: 8px; background: rgba(8, 10, 20, .55); color: #f1f2f8; font-size: 13px; backdrop-filter: blur(2px); }

/* layers */
.cs-hw { position: absolute; right: 14px; top: 12px; z-index: 19; width: 328px; max-height: calc(100% - 24px); overflow-y: auto; display: flex; flex-direction: column; gap: 7px; padding: 10px 11px 11px; border-radius: 14px; background: rgba(22, 25, 37, .95); border: 1px solid rgba(255, 255, 255, .12); color: #e9e8f5; box-shadow: 0 16px 44px rgba(0, 0, 0, .5); }
.ch-head { display: flex; align-items: center; justify-content: space-between; padding-bottom: 7px; border-bottom: 1px solid rgba(255, 255, 255, .08); font-size: 12px; font-weight: 700; }
.ch-head span { display: inline-flex; align-items: center; gap: 6px; }
.ch-head :deep(svg) { color: var(--accent); }
.ch-close { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: #9299b3; }
.ch-close:hover { background: rgba(255, 255, 255, .08); color: #e9e8f5; }
.ch-loading { display: flex; align-items: center; gap: 8px; padding: 16px 4px; font-size: 12px; color: #b9b8d6; }
.ch-meta { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.ch-tag { padding: 2px 7px; border-radius: 6px; background: rgba(180, 161, 255, .16); color: #cdbfff; font-size: 10.5px; font-weight: 650; }
.ch-conf { padding: 2px 7px; border-radius: 6px; font-size: 10.5px; font-weight: 750; font-variant-numeric: tabular-nums; }
.ch-conf.ok { background: rgba(102, 217, 183, .16); color: #7fe3c8; }
.ch-conf.mid { background: rgba(255, 209, 139, .16); color: #ffd18b; }
.ch-conf.low { background: rgba(255, 135, 157, .16); color: #ff9bae; }
.ch-eng { margin-left: auto; font-size: 10px; color: #8c92ad; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 140px; }
.ch-err { padding: 8px 9px; border-radius: 8px; background: rgba(255, 92, 122, .12); border: 1px solid rgba(255, 92, 122, .28); color: #ff9bae; font-size: 11.5px; line-height: 1.5; }
.ch-empty { padding: 8px 2px; font-size: 11.5px; color: #a7a9c6; line-height: 1.55; }
.ch-label { display: flex; align-items: center; gap: 6px; font-size: 10.5px; font-weight: 650; color: #b9b8d6; }
.ch-label small { font-weight: 400; color: #7e839e; font-size: 9.5px; }
.ch-dirty { margin-left: auto; padding: 1px 6px; border-radius: 5px; background: rgba(255, 209, 139, .16); color: #ffd18b; font-size: 9.5px; font-weight: 600; }
.ch-text { width: 100%; box-sizing: border-box; resize: vertical; min-height: 58px; padding: 8px 9px; border-radius: 9px; border: 1px solid rgba(255, 255, 255, .12); background: rgba(10, 12, 22, .62); color: #f1f2f8; font-size: 13px; line-height: 1.5; outline: none; font-family: inherit; }
.ch-text:focus { border-color: var(--accent); }
.ch-preview { margin-top: 6px; padding: 7px 8px; border-radius: 8px; background: rgba(124, 140, 255, .10); border: 1px solid rgba(124, 140, 255, .22); color: #eceefb; font-size: 12.5px; line-height: 1.7; }
.ch-preview > span:first-child { display: block; margin-bottom: 3px; font-size: 10px; font-weight: 700; letter-spacing: .03em; color: #aeb7ff; }
.ch-chars { display: flex; flex-wrap: wrap; gap: 3px; max-height: 76px; overflow-y: auto; padding: 5px; border-radius: 9px; background: rgba(10, 12, 22, .45); border: 1px solid rgba(255, 255, 255, .07); }
.ch-char { min-width: 23px; height: 23px; padding: 0 4px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; background: rgba(255, 255, 255, .05); color: #dcdcf0; font-size: 12px; line-height: 1; }
.ch-char:hover { background: rgba(180, 161, 255, .18); }
.ch-char.on { background: var(--accent); color: var(--accent-ink); font-weight: 750; }
.ch-char-edit { display: flex; align-items: center; gap: 6px; font-size: 11px; color: #b9b8d6; }
.ch-input { width: 42px; height: 26px; padding: 0 6px; border-radius: 7px; border: 1px solid var(--accent); background: rgba(10, 12, 22, .7); color: #f1f2f8; font-size: 13px; text-align: center; outline: none; }
.ch-latex { display: flex; flex-direction: column; gap: 5px; }
.ch-latex-item { display: flex; flex-direction: column; gap: 2px; padding: 6px 8px; border-radius: 8px; text-align: left; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .08); color: #e9e8f5; transition: all var(--t-fast); }
.ch-latex-item:hover { border-color: rgba(180, 161, 255, .45); }
.ch-latex-item.on { border-color: var(--accent); background: rgba(180, 161, 255, .14); }
.ch-latex-item code { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 11px; color: #cdbfff; word-break: break-all; }
.ch-latex-item small { font-size: 9.5px; color: #8c92ad; }
.ch-note { font-size: 10px; color: #8c92ad; line-height: 1.5; }
.ch-actions { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.ch-feedback { padding: 6px 8px; border-radius: 8px; background: rgba(102, 217, 183, .1); border: 1px solid rgba(102, 217, 183, .25); color: #8de6cf; font-size: 10.5px; line-height: 1.45; }
.cs-layers { position: absolute; right: 14px; top: 12px; z-index: 18; width: 292px; max-height: calc(100% - 70px); display: flex; flex-direction: column; border-radius: 14px; background: rgba(22, 25, 37, .94); border: 1px solid rgba(255, 255, 255, .12); color: #e9e8f5; box-shadow: 0 16px 44px rgba(0, 0, 0, .5); overflow: hidden; }
.cl-head { display: flex; align-items: center; justify-content: space-between; padding: 10px 12px; border-bottom: 1px solid rgba(255, 255, 255, .08); font-size: 12px; font-weight: 700; }
.cl-head span { display: inline-flex; align-items: center; gap: 6px; }
.cl-head :deep(svg) { color: var(--accent); }
.cl-close { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: #9299b3; }
.cl-close:hover { background: rgba(255, 255, 255, .1); color: #fff; }
.cl-list { overflow-y: auto; padding: 6px; display: flex; flex-direction: column; gap: 3px; }
.cl-item { display: flex; align-items: center; gap: 2px; padding: 6px 5px; border-radius: 9px; cursor: pointer; border: 1px solid transparent; transition: all var(--t-fast); }
.cl-item:hover { background: rgba(255, 255, 255, .05); }
.cl-item.active { background: rgba(180, 161, 255, .16); border-color: rgba(180, 161, 255, .4); }
.cl-item.hidden .cl-main { opacity: .45; }
.cl-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 1px; padding: 0 3px; }
.cl-name { font-size: 12px; font-weight: 650; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.cl-main small { font-size: 9.5px; color: #9299b3; white-space: nowrap; }
.cl-ico { width: 24px; height: 24px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; color: #9299b3; flex-shrink: 0; transition: all var(--t-fast); }
.cl-ico:hover:not(:disabled) { background: rgba(255, 255, 255, .1); color: #fff; }
.cl-ico:disabled { opacity: .25; }
.cl-ico.danger:hover:not(:disabled) { background: rgba(255, 135, 157, .18); color: #ff879d; }
.cl-foot { padding: 9px 11px; border-top: 1px solid rgba(255, 255, 255, .08); display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.cl-foot .cs-btn { background: rgba(255, 255, 255, .07); border-color: rgba(255, 255, 255, .12); color: #e9e8f5; }
.cl-tip { font-size: 9.5px; color: #9299b3; line-height: 1.45; flex: 1; min-width: 90px; }

/* bottom */
.cs-bottom { flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 7px 12px; background: var(--side); border-top: 1px solid var(--line); }
.cs-pages { display: flex; align-items: center; gap: 8px; min-width: 0; flex: 1; }
.page-add { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 1px; width: 52px; height: 56px; border-radius: 10px; border: 1px dashed var(--line-strong); color: var(--muted); font-size: 9.5px; flex-shrink: 0; transition: all var(--t-fast); }
.page-add:hover { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); }
.pages-strip { display: flex; align-items: center; gap: 7px; overflow-x: auto; padding: 2px; min-width: 0; }
.page-thumb { position: relative; flex-shrink: 0; width: 84px; height: 52px; border-radius: 9px; border: 2px solid transparent; padding: 0; overflow: hidden; cursor: pointer; background: #121827; transition: all var(--t-fast); }
.page-thumb:hover { border-color: var(--line-strong); }
.page-thumb.active { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.pt-box { width: 100%; height: 100%; display: flex; align-items: center; justify-content: center; overflow: hidden; }
.pt-box :deep(.canvas-preview) { border: none; border-radius: 0; max-height: 48px; }
.pt-num { position: absolute; left: 4px; bottom: 3px; min-width: 15px; height: 15px; padding: 0 3px; border-radius: 5px; background: rgba(10, 12, 22, .78); color: #e9e8f5; font-size: 9.5px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; line-height: 1; }
.page-ops { display: flex; align-items: center; gap: 2px; flex-shrink: 0; }
.page-ops button { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); }
.page-ops button:hover:not(:disabled) { background: var(--field); color: var(--text); }
.page-ops button:disabled { opacity: .3; }
.page-count { font-size: 10.5px; color: var(--faint); margin-left: 5px; white-space: nowrap; font-variant-numeric: tabular-nums; }
.cs-tip { font-size: 10.5px; color: var(--faint); max-width: 46%; text-align: right; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

.slide-right-enter-active, .slide-right-leave-active { transition: opacity 180ms var(--ease), transform 180ms var(--ease); }
.slide-right-enter-from, .slide-right-leave-to { opacity: 0; transform: translateX(14px); }

@media (max-width: 1080px) {
  .cs-tip { display: none; }
  .cs-top-actions .cs-toggle span:last-child { display: none; }
}
@media (max-width: 760px) {
  .cs-overlay { padding: 0; }
  .cs-shell { border-radius: 0; }
  .cs-rail { width: 50px; padding: 6px 3px; }
  .tool-indicator { left: 3px; width: 44px; }
  .tool-btn { width: 44px; }
  .cs-options { left: 8px; top: 8px; gap: 6px; padding: 5px 7px; }
  .cs-options .opt-note { display: none; }
  .cs-layers { width: 260px; right: 8px; }
  .cs-hw { width: 280px; right: 8px; }
  .cs-title-input { max-width: 120px; }
  .cs-bottom { padding: 6px 8px; }
}
.ch-latex-preview { display: block; padding: 2px 4px 3px; border-radius: 5px; background: rgba(180, 161, 255, .10); color: #f0edff; font-size: 12px; line-height: 1.5; overflow-x: auto; }
.ch-latex-preview :deep(.mt-inline .katex) { font-size: 1.15em; }

/* ===== V10.9-M 画板小窗 ===== */
.cs-overlay.mini { background: transparent; backdrop-filter: none; padding: 0; align-items: flex-start; justify-content: flex-start; pointer-events: none; z-index: 440; }
.cs-overlay.mini .cs-shell { pointer-events: auto; max-width: none; border-radius: 16px; box-shadow: 0 24px 70px rgba(0, 0, 0, .55), 0 0 0 1px var(--line-strong), 0 0 0 4px color-mix(in srgb, var(--accent) 10%, transparent); }
.cs-shell.mini .cs-top { padding: 6px 8px; gap: 6px; flex-wrap: nowrap; cursor: grab; background: var(--side); user-select: none; }
.cs-shell.mini .cs-top:active { cursor: grabbing; }
.cs-shell.mini .cs-title-area { flex: 1; gap: 6px; overflow: hidden; min-width: 0; }
.cs-shell.mini .cs-logo { width: 25px; height: 25px; border-radius: 8px; }
.cs-mini-title { font-size: 12.5px; font-weight: 750; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 120px; }
.cs-mini-tag { font-size: 9.5px; color: var(--accent); background: var(--accent-soft); padding: 2px 6px; border-radius: 99px; white-space: nowrap; }
.cs-shell.mini .cs-wide-only { display: none !important; }
.cs-shell.mini .cs-top-actions { flex-wrap: nowrap; gap: 4px; }
.cs-shell.mini .cs-icon-btn { width: 28px; height: 28px; }
.cs-shell.mini .cs-btn { height: 28px; padding: 0 8px; font-size: 11px; border-radius: 8px; }
.cs-shell.mini .cs-body { min-height: 0; flex: 1; }
.cs-shell.mini .cs-workspace { border-radius: 0; }
.cs-shell.mini .cs-options, .cs-shell.mini .cs-rail, .cs-shell.mini .cs-bottom, .cs-shell.mini .cs-hint, .cs-shell.mini .cs-hw, .cs-shell.mini .cs-layers { display: none !important; }
.cs-shell.mini .cs-zoom { right: 8px; bottom: 8px; padding: 3px 4px; transform: scale(.9); transform-origin: right bottom; }
.cs-shell.mini .cs-cursor-ring { display: none; }
.cs-minibar { position: absolute; top: 8px; left: 50%; transform: translateX(-50%); display: flex; align-items: center; gap: 4px; padding: 4px 6px; border-radius: 12px; z-index: 8; max-width: calc(100% - 16px); overflow-x: auto; box-shadow: var(--shadow-sm); }
.cs-mini-tool { width: 27px; height: 27px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); flex-shrink: 0; transition: all 140ms; }
.cs-mini-tool:hover { color: var(--text); background: var(--accent-soft); }
.cs-mini-tool.on { color: var(--accent); background: var(--accent-soft); box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--accent) 28%, transparent); }
.cs-mini-sep { width: 1px; height: 17px; background: var(--line-strong); flex-shrink: 0; margin: 0 1px; }
.cs-mini-color { width: 15px; height: 15px; border-radius: 50%; flex-shrink: 0; border: 2px solid transparent; box-shadow: inset 0 0 0 1px rgba(0, 0, 0, .25); transition: transform 120ms; }
.cs-mini-color:hover { transform: scale(1.12); }
.cs-mini-color.on { border-color: var(--text); }
.cs-mini-color.custom { display: inline-flex; overflow: hidden; background: conic-gradient(#ff879d, #ffd18b, #66d9b7, #8fcaff, #b4a1ff, #ff879d); position: relative; }
.cs-mini-color.custom input { position: absolute; inset: 0; opacity: 0; width: 100%; height: 100%; cursor: pointer; }
.cs-mini-resize { position: absolute; right: 0; bottom: 0; width: 20px; height: 20px; cursor: nwse-resize; z-index: 10; opacity: .55; background: linear-gradient(135deg, transparent 46%, var(--accent) 46%, var(--accent) 54%, transparent 54%, transparent 66%, var(--accent) 66%, var(--accent) 74%, transparent 74%); border-bottom-right-radius: 16px; }
.cs-mini-resize:hover { opacity: 1; }

/* V11.4.1：批注画板拖入参考图提示与视图聚焦 */
.zoom-txt { padding: 0 7px !important; white-space: nowrap; font-size: 10.5px !important; }
.cs-drop-mask { position: absolute; inset: 0; z-index: 45; display: flex; align-items: center; justify-content: center; padding: 18px; background: rgba(10, 12, 24, .68); backdrop-filter: blur(5px); pointer-events: none; }
.cs-drop-card { max-width: 430px; display: flex; flex-direction: column; align-items: center; gap: 7px; padding: 20px 24px; border-radius: 18px; background: color-mix(in srgb, var(--card) 92%, var(--accent) 8%); border: 1.5px dashed color-mix(in srgb, var(--accent) 65%, var(--line-strong)); box-shadow: 0 18px 50px rgba(0, 0, 0, .45); text-align: center; }
.cs-drop-ico { width: 48px; height: 48px; border-radius: 15px; display: inline-flex; align-items: center; justify-content: center; color: var(--accent); background: var(--accent-soft); }
.cs-drop-card b { font-size: 14px; color: var(--text); }
.cs-drop-card small { font-size: 11.5px; line-height: 1.65; color: var(--muted); }
.cs-shell.mini .cs-drop-mask { padding: 10px; }
.cs-shell.mini .cs-drop-card { padding: 13px 14px; gap: 4px; border-radius: 14px; }
.cs-shell.mini .cs-drop-ico { width: 36px; height: 36px; border-radius: 11px; }
.cs-shell.mini .cs-drop-card b { font-size: 12px; }
.cs-shell.mini .cs-drop-card small { font-size: 10.5px; line-height: 1.5; }
.cs-shell.mini .zoom-txt { display: none; }
</style>
