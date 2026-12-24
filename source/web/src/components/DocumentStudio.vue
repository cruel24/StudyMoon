<template>
  <div class="doc-studio" data-testid="doc-studio">
    <!-- 没有选中资料：资料库首页 -->
    <div v-if="!doc" class="doc-empty-home">
      <div class="deh-orb"><FileText :size="30" /></div>
      <h2>资料库</h2>
      <p>拖入照片、截图、PDF 或 Word 文档，自动识别题目和公式。你可以对照原图练习，或带着题目向 AI 提问。</p>
      <div class="deh-actions">
        <button class="btn primary" @click="importDocsPick"><Upload :size="14" />导入照片 / PDF / Word</button>
      </div>
      <div v-if="state.documents.length" class="deh-docs">
        <button v-for="d in state.documents" :key="d.id" class="deh-doc-card" @click="openDocument(d.id)">
          <span class="deh-ico"><FileText :size="17" /></span>
          <span class="deh-info">
            <b>{{ d.title || d.filename }}</b>
            <small>{{ docExtLabel(d) }} · {{ d.stats?.questions || 0 }} 题 · {{ d.stats?.knowledge || 0 }} 知识点<span v-if="d.status === 'parsing'"> · 解析中…</span><span v-if="d.status === 'error'" class="err"> · 解析失败</span></small>
          </span>
          <ChevronRight :size="15" class="faint" />
        </button>
      </div>
      <div class="deh-tips">
        <span><Check :size="12" />照片支持 JPG、PNG、WebP 和 BMP，未识别出文字时也会保留原图</span>
        <span><Check :size="12" />PDF 保留原版式，扫描页自动 OCR（可暂停）</span>
        <span><Check :size="12" />Word 流式排版，旧版 .doc 自动检测本机 Word/WPS 转换</span>
        <span><Check :size="12" />只整理新增内容，手动改过的块 AI 不再改动</span>
      </div>
    </div>

    <template v-else>
      <!-- 顶部工具栏 -->
      <header class="ds-top">
        <button class="ds-back" title="返回笔记列表（资料保留在资料库）" @click="closeDocument"><ArrowLeft :size="15" /><span>返回</span></button>
        <div class="ds-title-wrap">
          <input class="ds-title" :value="doc.title" maxlength="80" placeholder="资料标题" @change="onTitleChange" @keydown.enter="imeBlur($event)" />
          <div class="ds-meta">
            <span class="ds-file-pill"><FileText :size="11" />{{ docExtLabel(doc) }}</span>
            <select class="ds-subject" :value="manualSubjectValue" @change="onSubjectChange" title="学科分类：默认按每道题自动识别；可固定为某个学科，或恢复自动识别">
              <option value="">自动识别（按题目）{{ doc.autoSubject ? ' · ' + doc.autoSubject : '' }}</option>
              <option v-for="s in docSubjectOptions" :key="s.name" :value="s.name">{{ s.name }}</option>
            </select>
            <span v-if="doc.stats?.ocrPages" class="ds-ocr-pill">OCR {{ doc.stats.ocrPages }} 页</span>
            <span v-if="doc.blocks?.length" class="ds-count-pill">{{ doc.stats?.questions || 0 }} 题 · {{ doc.stats?.knowledge || 0 }} 知识点</span>
            <span v-if="doc.stats?.parser" class="ds-ai-pill" :class="{ ai: doc.stats.parser === 'ai' }" :title="doc.stats.parser === 'ai' ? '本题目结构由外部模型识别生成' : '本题目结构由本地规则切分；外部模型不可用时自动使用'">{{ doc.stats.parser === 'ai' ? 'AI 智能切题' : '本地规则切题' }}</span>
          </div>
        </div>
        <div class="ds-modes">
          <button :class="{ active: mode === 'read' }" @click="mode = 'read'"><BookOpen :size="14" />阅读</button>
          <button :class="{ active: mode === 'practice' }" data-testid="doc-mode-practice" @click="enterPractice"><ListChecks :size="14" />刷题<span v-if="questionCount" class="mbadge">{{ doneCount }}/{{ questionCount }}</span></button>
          <button :class="{ active: mode === 'organize' }" data-testid="doc-mode-organize" @click="mode = 'organize'"><Layers :size="14" />整理<span v-if="allPreview.newCount" class="mbadge accent">{{ allPreview.newCount }}</span></button>
        </div>
        <div class="ds-top-actions">
          <label class="ds-ai-toggle" :class="{ disabled: !aiReady }" title="重新解析时使用外部模型做题目识别与切分；模型不可用时自动回退本地规则"><input v-model="useAiParse" type="checkbox" :disabled="!aiReady" /><span>AI 切题</span></label>
          <button class="btn sm" data-testid="doc-reclassify" title="重新分类：按最新规则重算题目/知识点、学科与章节，保留笔记与作答进度（手动编辑块不变）" :disabled="state.docTask.active || doc.status !== 'parsed'" @click="reclassify"><ListFilter :size="13" />重新分类</button>
          <button class="icon-btn" title="重新解析这份资料（会清空切题结果与整理关联，笔记本身保留）" @click="reparse"><RefreshCw :size="14" /></button>
          <button class="icon-btn danger" title="删除资料（已整理的笔记保留）" @click="removeDoc"><Trash2 :size="14" /></button>
        </div>
      </header>

      <!-- 解析中：进度界面（可暂停/停止） -->
      <div v-if="doc.status === 'parsing' || parsingThis" class="ds-parse-panel">
        <div class="dpp-card">
          <div class="dpp-orb"><LoaderCircle :size="26" class="spin" /></div>
          <h3>正在解析《{{ doc.title || doc.filename }}》</h3>
          <p class="dpp-detail">{{ parseDetail }}</p>
          <div class="dpp-bar"><i :style="{ width: parsePercent + '%' }"></i></div>
          <div class="dpp-row">
            <span>{{ parsePercent }}%</span>
            <span v-if="parsePhase === 'ocr'" class="dpp-tag">扫描页自动 OCR</span>
            <span v-else-if="parsePhase === 'read'" class="dpp-tag">读取原文件</span>
            <span v-else-if="parsePhase === 'ai'" class="dpp-tag ai">外部模型智能切题</span>
            <span v-else class="dpp-tag">解析与切分</span>
          </div>
          <div class="dpp-actions">
            <button class="btn sm" @click="toggleDocParsePause">
              <Play v-if="state.docParsePaused" :size="13" /><Pause v-else :size="13" />{{ state.docParsePaused ? '继续解析' : '暂停' }}
            </button>
            <button class="btn sm danger" @click="cancelDocParse"><Square :size="12" />停止解析</button>
          </div>
          <p class="dpp-tip">PDF 保留原版式；扫描页会自动转图片 OCR，首次识别不到文字时会自动增强重试一次。解析过程中可继续使用左侧其他功能。</p>
        </div>
      </div>

      <!-- 解析失败 -->
      <div v-else-if="doc.status === 'error'" class="ds-error-panel">
        <div class="dep-card">
          <AlertTriangle :size="28" />
          <h3>《{{ doc.title || doc.filename }}》还没有解析成功</h3>
          <p>{{ doc.parseError || '解析失败，请重试。' }}</p>
          <div class="dep-actions">
            <button class="btn primary" @click="parseDocumentById(doc.id)"><RefreshCw :size="14" />重新解析</button>
            <button class="btn danger" @click="removeDoc"><Trash2 :size="14" />删除资料</button>
          </div>
        </div>
      </div>

      <!-- 已解析：三栏工作区 -->
      <div v-else-if="doc.status === 'parsed'" class="ds-body">
        <!-- 左侧：题目/知识点大纲 -->
        <aside class="ds-outline">
          <div class="outline-head">
            <div class="ol-tabs">
              <button :class="{ active: filterType === 'all' }" @click="filterType = 'all'">全部 <i>{{ blocks.length }}</i></button>
              <button :class="{ active: filterType === 'question' }" @click="filterType = 'question'">题目 <i>{{ questionCount }}</i></button>
              <button :class="{ active: filterType === 'knowledge' }" @click="filterType = 'knowledge'">知识点 <i>{{ knowledgeCount }}</i></button>
            </div>
            <select class="ol-page-filter" :value="outlinePage" @change="outlinePage = Number($event.target.value) || 0">
              <option :value="0">全部页</option>
              <option v-for="p in pageNumbers" :key="p" :value="p">第 {{ p }} 页</option>
            </select>
          </div>
          <div class="outline-list" @scroll.passive="onOutlineScroll">
            <button v-for="b in visibleOutlineBlocks" :key="b.id" class="ol-item" :class="[b.type, { active: selectedId === b.id, organized: hasNote(b), manual: b.manualEdit }]"
                    @contextmenu.prevent.stop="onBlockMenu($event, b)" @click="selectOutlineBlock(b)">
              <span class="ol-badge" :class="b.type">{{ b.type === 'question' ? '题' : '知' }}</span>
              <span class="ol-main">
                <b class="ol-title">{{ b.title || (b.type === 'question' ? '第' + (b.num || '?') + '题' : '知识点') }}</b>
                <small>{{ isPdf ? 'P' + b.page + ' · ' : '' }}{{ b.type === 'question' ? (b.options?.length ? b.options.length + ' 个选项' : '主观/填空') : (b.text || '').slice(0, 22) }}</small>
                <span v-if="blockSubjectLabel(b) || blockChapterLabel(b)" class="ol-tags">
                  <em v-if="blockSubjectLabel(b)" class="tag-subj">{{ blockSubjectLabel(b) }}</em>
                  <em v-if="blockChapterLabel(b)" class="tag-chap">{{ blockChapterLabel(b) }}</em>
                </span>
              </span>
              <span class="ol-status">
                <span v-if="b.manualEdit" class="st-dot manual" title="手动改过，AI 不会再动"></span>
                <span v-if="hasNote(b)" class="st-dot done" title="已整理成笔记"></span>
                <span v-else-if="b.type === 'question' && progressOf(b)?.grade === 'wrong'" class="st-dot wrong" title="答错"></span>
                <span v-else-if="b.type === 'question' && progressOf(b)?.grade === 'correct'" class="st-dot right" title="答对"></span>
              </span>
            </button>
            <button v-if="outlineBlocks.length > visibleOutlineBlocks.length" class="ol-more" type="button" data-testid="doc-outline-more" @click="loadMoreOutline">已显示 {{ visibleOutlineBlocks.length }} / {{ outlineBlocks.length }} · 加载更多</button>
            <div v-if="!outlineBlocks.length" class="ol-empty">
              {{ filterType === 'knowledge' && !knowledgeCount ? '这份资料没有识别到独立知识点（可把某道题在编辑里改为知识点）' : '当前筛选下没有内容' }}
            </div>
          </div>
        </aside>

        <!-- 中间主区域 -->
        <section class="ds-center">
          <!-- 阅读模式 -->
          <div v-if="mode === 'read'" class="read-pane">
            <div class="read-toolbar">
              <template v-if="isPdf">
                <div class="pg-nav">
                  <button class="icon-btn" :disabled="readerPage <= 1" @click="goPage(readerPage - 1)"><ChevronLeft :size="15" /></button>
                  <input class="pg-input" type="number" :min="1" :max="pageCount" :value="readerPage" @change="goPage(Number($event.target.value))" />
                  <span class="pg-total">/ {{ pageCount }} 页</span>
                  <button class="icon-btn" :disabled="readerPage >= pageCount" @click="goPage(readerPage + 1)"><ChevronRight :size="15" /></button>
                </div>
                <div class="zoom-nav">
                  <button class="icon-btn" title="缩小" @click="setPdfZoom(pdfZoom - 0.15)"><ZoomOut :size="14" /></button>
                  <span>{{ Math.round(pdfZoom * 100) }}%</span>
                  <button class="icon-btn" title="放大" @click="setPdfZoom(pdfZoom + 0.15)"><ZoomIn :size="14" /></button>
                  <button class="icon-btn" title="适合宽度" @click="setPdfZoom(1.15)"><RotateCcw :size="13" /></button>
                </div>
              </template>
              <template v-else-if="doc.kind === 'image'">
                <span class="word-pill"><ImageIcon :size="13" />{{ currentPageMeta?.ocr ? '照片已识别' : '已保留原图' }}</span>
                <button class="btn sm" @click="askPhoto"><Sparkles :size="13" />看图提问</button>
              </template>
              <template v-else>
                <span class="word-pill"><FileText :size="13" />Word 流式排版 · 支持直接选中复制下方图文</span>
              </template>
              <span class="spacer"></span>
              <span v-if="isPdf && currentPageMeta?.ocr" class="page-tag ocr">本页已 OCR</span>
              <span v-if="isPdf && currentPageMeta?.scanned && !currentPageMeta?.ocr" class="page-tag warn">本页未识别到文字</span>
              <button class="btn sm" @click="pageTextOpen = !pageTextOpen"><FileText :size="12" />{{ pageTextOpen ? '收起文字' : '本页文字' }}</button>
            </div>

            <div class="read-scroll" ref="readScrollEl" @scroll.passive="onDocScroll('read', $event)" @contextmenu.prevent.stop="onReadMenu($event)">
              <!-- PDF 原版式 -->
              <template v-if="isPdf">
                <div class="pdf-stage">
                  <div class="pdf-canvas-wrap" :class="{ 'rendering': renderBusy }">
                    <canvas ref="canvasEl" class="pdf-canvas"></canvas>
                    <div v-if="highlightRect && highlightPage === readerPage" class="pdf-highlight" :style="highlightStyle"></div>
                    <div v-if="renderBusy" class="pdf-render-mask"><LoaderCircle :size="22" class="spin" /><span>渲染第 {{ readerPage }} 页…</span></div>
                  </div>
                  <div v-if="pdfError" class="pdf-error"><AlertTriangle :size="16" /><span>{{ pdfError }}</span><button class="btn sm" @click="renderCurrentPage">重试</button></div>
                  <div v-if="currentPageBlocks.length" class="page-block-chips">
                    <span>本页内容：</span>
                    <button v-for="b in currentPageBlocks" :key="b.id" class="pbc" :class="b.type" @click="jumpToBlock(b, b.type === 'question' ? 'practice' : 'read')">
                      {{ b.type === 'question' ? '做 ' : '看 ' }}{{ b.title || (b.type === 'question' ? '第' + b.num + '题' : '知识点') }}
                    </button>
                  </div>
                </div>
                <div v-if="pageTextOpen" class="page-text-panel">
                  <div class="ptp-head"><b>第 {{ readerPage }} 页文字（可复制）</b><button class="btn sm" @click="copyCurrentPageText"><Copy :size="12" />复制本页文字</button></div>
                  <pre v-if="pageText" class="ptp-text">{{ pageText }}</pre>
                  <div v-else class="ptp-empty">本页是图片/扫描页，暂未提取到文字。可点击右上角「重新解析」重试 OCR，或切到「整理」把本页内容块人工补全后整理。</div>
                </div>
              </template>
              <template v-else-if="doc.kind === 'image'">
                <div v-if="pageTextOpen" class="page-text-panel">
                  <div class="ptp-head"><b>照片识别结果</b><button class="btn sm" @click="copyCurrentPageText"><Copy :size="12" />复制</button></div>
                  <pre class="ptp-text">{{ pageText || '尚未识别到文字，可在刷题页手动编辑。' }}</pre>
                </div>
                <button v-if="currentPageMeta?.ocrRel" class="photo-reader" title="点击放大" @click="previewPhoto(currentPageMeta.ocrRel)">
                  <img :src="assetUrl(currentPageMeta.ocrRel)" alt="题目照片" />
                </button>
              </template>
              <!-- Word 流式排版 -->
              <template v-else>
                <div class="docx-stage">
                  <div class="docx-paper" v-html="doc.html || '<p class=\'docx-empty\'>Word 文档没有可显示的正文</p>'"></div>
                </div>
                <div v-if="pageTextOpen" class="page-text-panel">
                  <div class="ptp-head"><b>Word 纯文本（可复制）</b><button class="btn sm" @click="copyCurrentPageText"><Copy :size="12" />复制全文</button></div>
                  <pre class="ptp-text">{{ pageText }}</pre>
                </div>
              </template>
            </div>
          </div>

          <!-- 刷题模式 -->
          <div v-else-if="mode === 'practice'" ref="practicePaneEl" class="practice-pane">
            <template v-if="!questionCount">
              <div class="practice-empty">
                <Lightbulb :size="26" />
                <h3>这份资料识别为纯知识点</h3>
                <p>没有检测到“1. / 2. / 第1题”等题目结构。你可以直接在「整理」里把知识点生成笔记；如果其中某块其实是题目，点左侧内容 →「编辑」把类型改为「题目」即可刷题。</p>
                <div class="pe-actions">
                  <button class="btn" @click="mode = 'organize'"><Layers :size="14" />去整理知识点</button>
                  <button class="btn" @click="mode = 'read'"><BookOpen :size="14" />先去阅读</button>
                </div>
              </div>
            </template>
            <template v-else>
              <div class="practice-top">
                <div class="pt-nav">
                  <button class="btn sm" :disabled="practiceQIndex <= 0" @click="gotoQuestionByIndex(practiceQIndex - 1)"><ChevronLeft :size="13" />上一题</button>
                  <span class="pt-pos">第 <b>{{ practiceQIndex + 1 }}</b> / {{ questionBlocks.length }} 题</span>
                  <button class="btn sm" :disabled="practiceQIndex >= questionBlocks.length - 1" @click="gotoQuestionByIndex(practiceQIndex + 1)">下一题<ChevronRight :size="13" /></button>
                </div>
                <div class="pt-stats">
                  <span class="ok"><CheckCircle2 :size="12" />{{ practiceStats.correct }}</span>
                  <span class="bad"><XCircle :size="12" />{{ practiceStats.wrong }}</span>
                  <span class="todo">未做 {{ practiceStats.todo }}</span>
                </div>
                <div class="pt-tools">
                  <button class="btn sm" :class="{ active: answerSheetOpen }" data-testid="doc-answer-sheet-toggle" title="打开答题卡：查看每题作答状态，点击题号快速跳题（Esc 关闭）" @click="answerSheetOpen = !answerSheetOpen"><LayoutGrid :size="12" />答题卡<span class="pt-sheet-count">{{ doneCount }}/{{ questionCount }}</span></button>
                  <button class="btn sm" :class="{ active: scratchOpen }" data-testid="doc-practice-scratch" title="打开草稿纸，用画笔在本题打草稿 / 书写" @click="toggleScratch"><Pencil :size="12" />{{ scratchOpen ? '收起草稿' : '草稿画笔' }}</button>
                  <button class="btn sm" data-testid="doc-practice-organize-all" :disabled="state.docTask.active || !allPreview.newCount" title="只整理还没有笔记的新题，已手动改过的题受保护" @click="doOrganizeAllPractice"><Layers :size="12" />全部整理<span v-if="allPreview.newCount">（{{ allPreview.newCount }}）</span></button>
                </div>
              </div>

              <div v-if="practiceBlock" class="practice-scroll" @scroll.passive="onDocScroll('practice', $event)">
                <div class="q-card" @contextmenu.prevent.stop="onQuestionMenu($event, practiceBlock)">
                  <div class="q-head">
                    <span class="q-num">第 {{ practiceBlock.num || practiceQIndex + 1 }} 题</span>
                    <span v-if="isPdf" class="q-page" title="跳回原文档对应位置" @click="locateBlock(practiceBlock)">P{{ practiceBlock.page }} · 查看原文 <ArrowUpRight :size="12" /></span>
                    <span v-if="blockSubjectLabel(practiceBlock)" class="q-tag subj">{{ blockSubjectLabel(practiceBlock) }}</span>
                    <span v-if="blockChapterLabel(practiceBlock)" class="q-tag chap" :title="'章节 / 考点：' + blockChapterLabel(practiceBlock)">{{ blockChapterLabel(practiceBlock) }}</span>
                    <span v-if="practiceBlock.manualEdit" class="q-flag manual">已手动编辑</span>
                    <span v-if="progressOf(practiceBlock)" class="q-flag" :class="gradeClass(progressOf(practiceBlock).grade)">
                      {{ progressLabel(progressOf(practiceBlock).grade) }}
                    </span>
                    <span class="spacer"></span>
                    <button class="btn sm" @click="askBlock(practiceBlock)"><Sparkles :size="13" />问 AI</button>
                    <button class="icon-btn" title="编辑这道题（题干/选项/答案/类型）" @click="openEdit(practiceBlock)"><Edit3 :size="13" /></button>
                  </div>

                  <div class="q-stem"><MathText :text="practiceBlock.text || '（无题干文字）'" /></div>
                  <div v-if="practiceBlock.photoRel" class="q-image">
                    <img :src="assetUrl(practiceBlock.photoRel)" alt="插入的照片" style="cursor: zoom-in" @click="previewPhoto(practiceBlock.photoRel)" />
                  </div>
                  <!-- V11.3.5：OCR 自动裁出的原题装置图/干涉图，在刷题（解题）模式直接展示，点击可看大图 -->
                  <div v-if="figuresOf(practiceBlock).length" class="q-figures" data-testid="doc-practice-figures">
                    <figure v-for="(f, fi) in figuresOf(practiceBlock)" :key="fi" class="q-figure" :title="f.caption || '点击查看大图'" @click="previewFigure(f)">
                      <img :src="assetUrl(f.rel)" :alt="f.caption || ('第' + (practiceBlock.num || '') + '题图')" />
                      <figcaption><ImageIcon :size="11" />{{ f.caption || ('第' + (practiceBlock.num || '') + '题图') }}<span class="qf-zoom">点击放大</span></figcaption>
                    </figure>
                  </div>
                  <!-- V12.0.0：解题模式默认收起原题目照片（照片文档原图 / PDF 原题截图 / 题块截图），保留可点击展开与原图放大入口。 -->
                  <div v-if="practiceBlock.imageRel || (isPdf && practiceBlock.rect)" class="q-image-opt">
                    <button class="q-img-toggle" type="button" data-testid="doc-practice-image-toggle" :aria-expanded="practiceImageOpen" @click="togglePracticeImage">
                      <ImageIcon :size="12" />{{ practiceImageOpen ? (doc.kind === 'image' ? '收起原题照片' : '收起原题截图') : (doc.kind === 'image' ? '展开原题照片' : '展开原题截图') }}
                    </button>
                    <div v-if="practiceImageOpen" class="q-image">
                      <button v-if="previewError" class="btn sm" @click="loadPracticeImage(true)">从原文重新截取</button>
                      <img v-else-if="practiceBlock.imageRel" class="short-preview" :class="{ 'photo-origin': doc.kind === 'image' }" :src="assetUrl(practiceBlock.imageRel)" :alt="doc.kind === 'image' ? '原题照片' : '原题图'" title="点击放大原题截图" @click="previewPhoto(practiceBlock.imageRel, doc.kind === 'image' ? '原题照片' : '原题截图')" @error="previewError = true" />
                      <span v-else class="faint">正在从原文截取题图…</span>
                    </div>
                  </div>

                  <!-- 选择题选项 -->
                  <div v-if="practiceBlock.options && practiceBlock.options.length" class="q-options" :class="{ multi: isMultiAnswer(practiceBlock) }">
                    <button v-for="o in practiceBlock.options" :key="o.key" class="q-option"
                            :class="{ selected: isOptionSelected(o.key), correct: answerVisible && optionIsCorrect(o.key), wrong: answerVisible && isOptionSelected(o.key) && !optionIsCorrect(o.key) }"
                            @contextmenu.prevent.stop="onOptionMenu($event, practiceBlock, o)" @click="onOptionClick($event, o.key)">
                      <span class="qo-key">{{ o.key }}</span>
                      <span class="qo-text">
                        <img v-if="o.imgRel" class="qo-img" :src="assetUrl(o.imgRel)" :alt="'选项 ' + o.key" draggable="false" />
                        <MathText v-else :text="o.text" :break-lines="false" />
                      </span>
                    </button>
                    <div v-if="isMultiAnswer(practiceBlock)" class="qo-hint">多选题：可点选多个选项</div>
                  </div>
                  <!-- 非选择题作答 -->
                  <div v-else class="q-input-wrap">
                    <textarea v-model="practiceAnswer" class="q-input" rows="4" placeholder="在这里输入你的答案（填空/主观题可写关键步骤；点击提交后会对照参考答案）" spellcheck="false"></textarea>
                  </div>

                  <div class="q-actions">
                    <button class="btn primary" data-testid="doc-submit-answer" :disabled="submitting" @click="doSubmit"><Send :size="13" />{{ submitting ? '提交中…' : '提交答案' }}</button>
                    <button class="btn" @click="toggleReveal(practiceBlock)"><Eye v-if="!answerVisible" :size="13" /><EyeOff v-else :size="13" />{{ answerVisible ? '隐藏答案' : '显示参考答案' }}</button>
                    <button class="btn" @click="doAddMistake(practiceBlock)"><NotebookPen :size="13" />{{ hasMistake(practiceBlock) ? '已在错题本' : '收进错题本' }}</button>
                    <button class="btn" :disabled="state.docTask.active" data-testid="doc-practice-organize-one" title="整理当前这道题；已有笔记时原地重新整理并同步答案/解析到刷题页" @click="doOrganizeBlock(practiceBlock)"><Sparkles :size="13" />{{ hasNote(practiceBlock) ? '重新整理本题' : '整理本题' }}</button>
                    <button class="btn" @click="askAi(practiceBlock)"><Sparkles :size="13" />让 AI 详解</button>
                  </div>
                  <div class="q-keys" data-testid="doc-practice-keys" aria-label="刷题快捷键提示">
                    <span><kbd>{{ isChoiceBlock(practiceBlock) ? 'A–H / 1–8' : 'Ctrl+Enter' }}</kbd>{{ isChoiceBlock(practiceBlock) ? '选择选项' : '提交答案' }}</span>
                    <span><kbd>Enter</kbd>提交</span>
                    <span><kbd>←</kbd><kbd>→</kbd>切题</span>
                    <span><kbd>R</kbd>显示/隐藏答案</span>
                    <span v-if="isChoiceBlock(practiceBlock)"><kbd>Space</kbd>显隐答案</span>
                  </div>

                  <div v-if="progressOf(practiceBlock)" class="q-result" :class="gradeClass(progressOf(practiceBlock).grade)">
                    <div class="qr-line">
                      <b>{{ progressLabel(progressOf(practiceBlock).grade) }}</b>
                      <span v-if="progressOf(practiceBlock).myAnswer">我的作答：{{ progressOf(practiceBlock).myAnswer }}</span>
                    </div>
                    <div v-if="progressOf(practiceBlock).grade === 'reference'" class="qr-self">
                      <span>对照下方参考答案自评：</span>
                      <button class="btn sm" @click="doSelfAssess(practiceBlock, true)">我答对了</button>
                      <button class="btn sm danger" @click="doSelfAssess(practiceBlock, false)">答错了（收进错题）</button>
                    </div>
                    <div v-if="practiceQIndex < questionBlocks.length - 1" class="qr-next-row">
                      <button class="btn primary qr-next-btn" data-testid="doc-next-after-answer" @click="gotoQuestionByIndex(practiceQIndex + 1)">下一题<ChevronRight :size="16" /></button>
                      <span>{{ progressOf(practiceBlock).grade === 'reference' ? '可先对照参考答案自评，或继续下一题' : '本题已完成，继续下一题' }}</span>
                    </div>
                    <div v-else class="qr-next-row last"><span>已是最后一题</span></div>
                  </div>

                  <div v-if="answerVisible" class="q-answer-panel">
                    <div class="qap-row">
                      <span class="qap-label">参考答案</span>
                      <div class="qap-body"><MathText v-if="answerDisplayText(practiceBlock)" :text="answerDisplayText(practiceBlock)" /><em v-else>资料未附带参考答案，可点「整理本题」或「全部整理」由 AI 补充</em></div>
                    </div>
                    <div class="qap-row">
                      <span class="qap-label">解析</span>
                      <div class="qap-body"><MathText v-if="practiceBlock.analysis" :text="practiceBlock.analysis" /><em v-else>暂无解析，可点「整理本题」或「全部整理」生成详解</em></div>
                    </div>
                    <div v-if="hasNote(practiceBlock)" class="qap-note">
                      <span>已生成关联笔记：<b>{{ noteTitleOf(practiceBlock) }}</b></span>
                      <button class="btn sm" @click="openNoteOf(practiceBlock)"><ArrowUpRight :size="12" />打开笔记</button>
                    </div>
                  </div>
                </div>

                <!-- 吸附回原位的草稿纸：停在题目卡片下方随页面滚动 -->
                <div v-if="scratchOpen && practiceBlock && scratchDocked" ref="scratchPanelEl" class="scratch-panel docked" data-testid="doc-scratch-pad" @pointerdown.stop @contextmenu.prevent.stop="onScratchMenu">
                  <div class="sp-head">
                    <div class="sp-title sp-drag-handle" title="按住拖出成悬浮草稿板" @pointerdown="scratchDockDragStart">
                      <GripVertical :size="14" class="sp-grip" />
                      <Pencil :size="13" /><b>草稿纸</b>
                      <small>第 {{ practiceBlock.num || practiceQIndex + 1 }} 题 · 已吸附在题目下方 · 按住标题拖出可悬浮</small>
                    </div>
                    <div class="sp-tools">
                      <button class="sp-btn" :class="{ active: scratchTool === 'pen' }" @click="scratchTool = 'pen'"><Pencil :size="12" />画笔</button>
                      <button class="sp-btn" :class="{ active: scratchTool === 'eraser' }" @click="scratchTool = 'eraser'"><Eraser :size="12" />橡皮</button>
                      <button class="sp-btn" :class="{ active: scratchTool === 'hand' }" title="平移画布：选「移动」后拖动画布，或直接按住鼠标中键拖动" @click="scratchTool = 'hand'"><Hand :size="12" />移动</button>
                      <span class="sp-colors">
                        <button v-for="c in SCRATCH_COLORS" :key="c" class="sp-color" :class="{ active: scratchColor === c && scratchTool === 'pen' }" :style="{ background: c }" title="画笔颜色" @click="pickScratchColor(c)"></button>
                      </span>
                      <label class="sp-width" :class="{ current: scratchTool === 'pen' }" title="画笔粗细（仅影响画笔，不影响橡皮）">笔<input v-model.number="scratchPenWidth" data-testid="doc-scratch-pen-width" type="range" min="1" max="10" step="1" /><em>{{ scratchPenWidth }}</em></label>
                      <label class="sp-width" :class="{ current: scratchTool === 'eraser' }" title="橡皮大小（仅影响橡皮，不影响画笔）">橡皮<input v-model.number="scratchEraserWidth" data-testid="doc-scratch-eraser-width" type="range" min="8" max="64" step="2" /><em>{{ scratchEraserWidth }}</em></label>
                      <span class="sp-zoom" data-testid="doc-scratch-zoom">
                        <button class="sp-icon" title="缩小画布（Ctrl+滚轮）" data-testid="doc-scratch-zoom-out" @click="scratchSetZoom(scratchZoom - 0.1)"><ZoomOut :size="12" /></button>
                        <button class="sp-zoom-val" title="点击重置为 100% 并回到左上角" data-testid="doc-scratch-zoom-reset" @click="scratchResetView">{{ scratchZoomPercent }}%</button>
                        <button class="sp-icon" title="放大画布（Ctrl+滚轮）" data-testid="doc-scratch-zoom-in" @click="scratchSetZoom(scratchZoom + 0.1)"><ZoomIn :size="12" /></button>
                      </span>
                      <button class="sp-btn" :disabled="!scratchStrokes.length" @click="scratchUndo"><Undo2 :size="12" />撤销</button>
                      <button class="sp-btn danger" :disabled="!scratchStrokes.length" @click="scratchClear"><Trash2 :size="12" />清空</button>
                      <button class="icon-btn" title="收起草稿纸" @click="closeScratch"><X :size="14" /></button>
                    </div>
                  </div>
                  <canvas ref="scratchCanvasEl" class="sp-canvas" :class="{ panning: scratchTool === 'hand' || scratchPanning }" :style="scratchCanvasBgStyle"
                          @pointerdown.stop="scratchDown" @pointermove.stop="scratchMove" @pointerup.stop="scratchUp" @pointercancel.stop="scratchUp" @wheel="scratchWheel"></canvas>
                  <div class="sp-tip">按住拖动即可书写 / 打草稿；画笔与橡皮粗细独立调整；Ctrl+滚轮或工具栏可缩放，按住鼠标中键或选「移动」可平移画布。草稿会按题目自动保存在本机；按住顶部标题栏向外拖动，松手即自动变成悬浮草稿板。</div>
                </div>
              </div>

              <!-- 悬浮草稿纸：可拖动 / 可缩放 / 位置与开合全局记忆，笔迹按资料 + 题目保存在本机 -->
              <div v-if="scratchOpen && practiceBlock && !scratchDocked" ref="scratchPanelEl" class="scratch-panel" :class="{ dragging: scratchDragging, resizing: scratchResizing }"
                   data-testid="doc-scratch-pad" :style="scratchPanelStyle" @pointerdown.stop @contextmenu.prevent.stop="onScratchMenu">
                <div class="sp-head">
                  <div class="sp-title sp-drag-handle" title="按住拖动草稿板 · 拖到题目下方自动吸附 · 双击回到右下角默认位置" @pointerdown="scratchDragStart" @dblclick="resetScratchPos">
                    <GripVertical :size="14" class="sp-grip" />
                    <Pencil :size="13" /><b>草稿纸</b>
                    <small>第 {{ practiceBlock.num || practiceQIndex + 1 }} 题 · 拖动标题移动 · 拖到题目下方自动吸附 · 右下角可缩放</small>
                  </div>
                  <div class="sp-tools">
                    <button class="sp-btn" :class="{ active: scratchTool === 'pen' }" @click="scratchTool = 'pen'"><Pencil :size="12" />画笔</button>
                    <button class="sp-btn" :class="{ active: scratchTool === 'eraser' }" @click="scratchTool = 'eraser'"><Eraser :size="12" />橡皮</button>
                      <button class="sp-btn" :class="{ active: scratchTool === 'hand' }" title="平移画布：选「移动」后拖动画布，或直接按住鼠标中键拖动" @click="scratchTool = 'hand'"><Hand :size="12" />移动</button>
                    <span class="sp-colors">
                      <button v-for="c in SCRATCH_COLORS" :key="c" class="sp-color" :class="{ active: scratchColor === c && scratchTool === 'pen' }" :style="{ background: c }" title="画笔颜色" @click="pickScratchColor(c)"></button>
                    </span>
                    <label class="sp-width" :class="{ current: scratchTool === 'pen' }" title="画笔粗细（仅影响画笔，不影响橡皮）">笔<input v-model.number="scratchPenWidth" data-testid="doc-scratch-pen-width" type="range" min="1" max="10" step="1" /><em>{{ scratchPenWidth }}</em></label>
                      <label class="sp-width" :class="{ current: scratchTool === 'eraser' }" title="橡皮大小（仅影响橡皮，不影响画笔）">橡皮<input v-model.number="scratchEraserWidth" data-testid="doc-scratch-eraser-width" type="range" min="8" max="64" step="2" /><em>{{ scratchEraserWidth }}</em></label>
                      <span class="sp-zoom" data-testid="doc-scratch-zoom">
                        <button class="sp-icon" title="缩小画布（Ctrl+滚轮）" data-testid="doc-scratch-zoom-out" @click="scratchSetZoom(scratchZoom - 0.1)"><ZoomOut :size="12" /></button>
                        <button class="sp-zoom-val" title="点击重置为 100% 并回到左上角" data-testid="doc-scratch-zoom-reset" @click="scratchResetView">{{ scratchZoomPercent }}%</button>
                        <button class="sp-icon" title="放大画布（Ctrl+滚轮）" data-testid="doc-scratch-zoom-in" @click="scratchSetZoom(scratchZoom + 0.1)"><ZoomIn :size="12" /></button>
                      </span>
                    <button class="sp-btn" :disabled="!scratchStrokes.length" @click="scratchUndo"><Undo2 :size="12" />撤销</button>
                    <button class="sp-btn danger" :disabled="!scratchStrokes.length" @click="scratchClear"><Trash2 :size="12" />清空</button>
                    <button class="icon-btn" title="收起草稿纸" @click="closeScratch"><X :size="14" /></button>
                  </div>
                </div>
                <canvas ref="scratchCanvasEl" class="sp-canvas" :class="{ panning: scratchTool === 'hand' || scratchPanning }" :style="scratchCanvasBgStyle"
                        @pointerdown.stop="scratchDown" @pointermove.stop="scratchMove" @pointerup.stop="scratchUp" @pointercancel.stop="scratchUp" @wheel="scratchWheel"></canvas>
                <div class="sp-tip">按住顶部标题栏拖动，拖到题目下方虚线吸附区松手会自动吸附；拖右下角放大只增加书写面积，原有字迹大小不变；双击标题栏回到右下角默认位置。画笔与橡皮粗细独立，Ctrl+滚轮或工具栏可缩放，按住鼠标中键或选「移动」可平移画布。</div>
                <div class="sp-resize" data-testid="doc-scratch-resize" title="拖动调整草稿板大小" @pointerdown.stop.prevent="scratchResizeStart"><MoveDiagonal2 :size="14" /></div>
              </div>
              <div v-if="scratchOpen && practiceBlock && !scratchDocked && scratchDragging" class="scratch-dock-hint" :class="{ active: scratchDockReady }" :style="scratchDockHintStyle" data-testid="doc-scratch-dock-zone">
                {{ scratchDockReady ? '松手吸附到题目下方' : '拖到这里松手 · 自动吸附回题目下方' }}
              </div>
            </template>
          </div>

          <!-- 整理模式 -->
          <div v-else class="organize-pane">
            <div class="org-scroll" @scroll.passive="onDocScroll('organize', $event)">
              <div class="org-hero">
                <div class="oh-text">
                  <h3><Sparkles :size="17" />增量整理：只处理新增内容，绝不重复消耗 token</h3>
                  <p>已整理过的内容块直接跳过；<b>你手动编辑过的块会被保护</b>，自动整理和 AI 都不会改动它（可单题点「重新整理」或恢复自动整理）。整理出的笔记带原文档页码与内容块链接，可随时跳回原文。</p>
                </div>
                <div class="oh-stats">
                  <div class="oh-stat"><b>{{ allPreview.newCount }}</b><span>待整理新增</span></div>
                  <div class="oh-stat"><b>{{ allPreview.organized }}</b><span>已整理（跳过）</span></div>
                  <div class="oh-stat warn"><b>{{ allPreview.manual }}</b><span>手动保护</span></div>
                  <div class="oh-stat"><b>{{ allPreview.useAi ? allPreview.tokens.toLocaleString() : 0 }}</b><span>预计 tokens</span></div>
                </div>
              </div>

              <div class="org-scope-grid">
                <div class="org-scope-card">
                  <div class="osc-head"><b>整份资料</b><small>{{ (doc.blocks || []).length }} 个内容块</small></div>
                  <p>只整理所有还没整理过的新题/新知识点；已有笔记的块不会再调用 AI。</p>
                  <div class="osc-btn-col">
                    <button class="btn primary" :disabled="state.docTask.active || !allPreview.newCount" @click="doOrganizeAll">
                      <Sparkles :size="13" />增量整理整份资料<span v-if="allPreview.newCount">（{{ allPreview.newCount }} 项）</span>
                    </button>
                    <button class="btn onecard-btn" :disabled="state.docTask.active || !allPreview.newCount" title="整份资料只生成 1 篇笔记 + 1 张学习卡片，之后新增内容继续追加进这张卡片" @click="doOrganizeOneCard">
                      <NotebookPen :size="13" />{{ combinedCardNote ? '追加新增内容到整份卡片' : '合并为 1 张卡片整理' }}<span v-if="allPreview.newCount">（{{ allPreview.newCount }} 项）</span>
                    </button>
                  </div>
                  <p class="osc-one-tip">想集中复习整卷/整章？选「合并为 1 张卡片整理」：所有新增块按题/知识点汇总到同一篇笔记的一张学习卡片里，只追加新增、手改保护照旧、不重复耗 token。</p>
                  <div v-if="combinedCardNote" class="osc-combined">
                    <span><NotebookPen :size="12" /> 已有整份卡片</span>
                    <button class="btn sm" @click="openCombinedNote"><ArrowUpRight :size="11" />打开整份卡片</button>
                  </div>
                </div>
                <div class="org-scope-card">
                  <div class="osc-head"><b>当前第 {{ readerPage }} 页</b><small>{{ pageBlockIds.length }} 个内容块</small></div>
                  <p>本页还未整理的新内容 {{ pagePreview.newCount }} 项；已整理 {{ pagePreview.organized }} 项、手动保护 {{ pagePreview.manual }} 项。</p>
                  <button class="btn" :disabled="state.docTask.active || !pagePreview.newCount" @click="doOrganizePage">
                    <Layers :size="13" />整理本页新增（{{ pagePreview.newCount }} 项）
                  </button>
                </div>
                <div class="org-scope-card ai-card">
                  <div class="osc-head"><b>整理方式</b><small :class="{ on: aiReady && useAi }">{{ aiReady && useAi ? '在线 AI 增强' : '本地规则整理' }}</small></div>
                  <label class="org-ai-toggle">
                    <input type="checkbox" v-model="useAi" :disabled="!aiReady" />
                    <span>调用在线 AI 增强（生成重点、关联知识、易错提醒、自测题与错题）</span>
                  </label>
                  <p v-if="!aiReady">当前未启用在线 AI 或处于复制桥接模式，将使用本地规则生成卡片，<b>不消耗 token</b>；可在「设置 → 模型内核」启用。</p>
                  <p v-else>只对下方「待整理」的块调用 AI；关闭后仅用本地规则生成，不消耗 token。</p>
                </div>
              </div>

              <div v-if="state.docTask.active && state.docTask.kind === 'organize' && state.docTask.docId === doc.id" class="org-progress">
                <div class="op-head"><LoaderCircle :size="14" class="spin" /><b>{{ state.docTask.detail || '正在整理…' }}</b><span>{{ state.docTask.current }} / {{ state.docTask.total }}</span></div>
                <div class="op-bar"><i :style="{ width: (state.docTask.total ? Math.round(state.docTask.current / state.docTask.total * 100) : 0) + '%' }"></i></div>
              </div>

              <div class="org-list-head">
                <b>内容块清单</b>
                <span class="faint">已整理 {{ allPreview.organized }} · 待整理 {{ allPreview.newCount }} · 手动保护 {{ allPreview.manual }}</span>
              </div>
              <div class="org-list">
                <div v-for="b in visibleOutlineBlocks" :key="'org-' + b.id" class="org-row" :class="{ active: selectedId === b.id, manual: b.manualEdit }" @contextmenu.prevent.stop="onBlockMenu($event, b)">
                  <span class="ol-badge" :class="b.type">{{ b.type === 'question' ? '题' : '知' }}</span>
                  <div class="or-main">
                    <b>{{ b.title || (b.type === 'question' ? '第' + (b.num || '?') + '题' : '知识点') }}</b>
                    <small>{{ isPdf ? '第 ' + b.page + ' 页 · ' : '' }}{{ (b.type === 'question' ? b.text : b.text || '').slice(0, 70) }}</small>
                    <span v-if="blockSubjectLabel(b) || blockChapterLabel(b)" class="or-tags">
                      <em v-if="blockSubjectLabel(b)" class="tag-subj">{{ blockSubjectLabel(b) }}</em>
                      <em v-if="blockChapterLabel(b)" class="tag-chap">{{ blockChapterLabel(b) }}</em>
                    </span>
                  </div>
                  <div class="or-status">
                    <template v-if="hasNote(b)">
                      <span class="or-chip done"><Check :size="11" />已整理</span>
                      <button class="btn sm" @click="openNoteOf(b)"><ArrowUpRight :size="11" />打开笔记</button>
                    </template>
                    <template v-else-if="b.manualEdit">
                      <span class="or-chip manual">手动改过 · 已保护</span>
                      <button class="btn sm" @click="doOrganizeSingle(b, true)">仍然整理</button>
                      <button class="btn sm" title="恢复后，下次增量整理会自动处理这块" @click="resetDocBlockManual(doc.id, b.id)">恢复自动</button>
                    </template>
                    <template v-else>
                      <span class="or-chip todo">待整理</span>
                      <button class="btn sm primary" :disabled="state.docTask.active" @click="doOrganizeSingle(b, false)"><Sparkles :size="11" />整理</button>
                    </template>
                    <button class="icon-btn" title="编辑内容块（保存后会被标记为手动编辑并受保护）" @click="openEdit(b)"><Edit3 :size="12" /></button>
                    <button v-if="isPdf" class="icon-btn" title="定位到原文" @click="locateBlock(b)"><ArrowUpRight :size="12" /></button>
                  </div>
                </div>
                <button v-if="outlineBlocks.length > visibleOutlineBlocks.length" class="ol-more" type="button" data-testid="doc-org-more" @click="loadMoreOutline">已显示 {{ visibleOutlineBlocks.length }} / {{ outlineBlocks.length }} · 加载更多</button>
                <div v-if="!outlineBlocks.length" class="ol-empty">没有可整理的内容块，可调整左上方筛选或重新解析资料。</div>
              </div>
            </div>
          </div>
        </section>
      </div>

      <!-- 内容块编辑弹层 -->
      <div v-if="editing" class="block-edit-mask" @click.self="!editSaving && (editing = null)">
        <div class="block-edit-card" :inert="editSaving" @paste="pastePhoto" @drop="dropPhoto" @dragover.prevent>
          <div class="bec-head">
            <b><Edit3 :size="15" />编辑内容块</b>
            <button class="icon-btn" @click="editing = null"><X :size="15" /></button>
          </div>
          <div class="bec-tip">保存后会标记为「手动改过」，后续批量增量整理与 AI 都不会改动这块内容；需要时可点「恢复自动」或单块「仍然整理」。</div>
          <div class="bec-grid">
            <label>类型
              <select v-model="editing.type">
                <option value="question">题目（可刷题）</option>
                <option value="knowledge">知识点（只阅读/整理）</option>
              </select>
            </label>
            <label>学科
              <select v-model="editing.subject">
                <option value="">自动识别（按正文判断）</option>
                <option v-for="s in editSubjectOptions" :key="'es-' + s" :value="s">{{ s }}</option>
              </select>
            </label>
          </div>
          <div class="bec-grid">
            <label>标题<input v-model="editing.title" maxlength="60" placeholder="如：第3题 · 氧化还原" /></label>
            <label>章节 / 考点<input v-model="editing.chapter" maxlength="60" placeholder="如：光的干涉 / 第二章" /></label>
          </div>
          <div class="photo-tools">
            <input ref="editPhotoInput" type="file" hidden accept=".png,.jpg,.jpeg,.bmp,.webp" @change="pickPhoto" />
            <button class="btn sm" :disabled="photoBusy" title="也可以拖入或粘贴照片" @click="editPhotoInput?.click()"><ImageIcon :size="13" />{{ editing.photoRel ? '更换照片' : '插入照片' }}</button>
            <button v-if="editing.photoRel" class="btn sm" :disabled="photoBusy" @click="editing.photoRel = ''; editing.ocrText = ''">移除附图</button>
            <button v-if="editImage || isPdf" class="btn sm" :disabled="photoBusy" @click="recognizePhoto">{{ photoBusy ? '处理中…' : '识别图片文字' }}</button>
            <button class="btn primary sm" :disabled="photoBusy" @click="askBlock(editingBlock, editing)"><Sparkles :size="13" />问 AI 解题</button>
          </div>
          <img v-if="editImage" class="photo-preview" :src="assetUrl(editImage)" alt="题图预览" title="点击放大" @click="previewPhoto(editImage)" />
          <div v-if="editing.ocrText" class="bec-block">
            <textarea v-model="editing.ocrText" rows="3" spellcheck="false"></textarea>
            <div class="photo-tools">
              <button class="btn sm" @click="editing.text = [editing.text, editing.ocrText].filter(Boolean).join('\n'); editing.ocrText = ''">追加到题干</button>
              <button class="btn sm" @click="editing.text = editing.ocrText; editing.ocrText = ''">替换题干</button>
              <button class="btn sm" @click="editing.ocrText = ''">丢弃识别结果</button>
            </div>
          </div>
          <label class="bec-block">题干 / 知识点正文
            <textarea v-model="editing.text" rows="7" spellcheck="false"></textarea>
          </label>
          <label v-if="editing.type === 'question'" class="bec-block">选项（每行一个，如 A. xxx；没有选项留空表示主观题）
            <textarea v-model="editing.optionsText" rows="5" spellcheck="false" placeholder="A. 选项一&#10;B. 选项二"></textarea>
          </label>
          <div v-if="editing.type === 'question'" class="bec-grid">
            <label>参考答案<input v-model="editing.answer" placeholder="选择题如 A / AC；主观题可写答案要点" /></label>
            <label>解析<textarea v-model="editing.analysis" rows="2" spellcheck="false"></textarea></label>
          </div>
          <div class="bec-actions">
            <button v-if="editingBlock && editingBlock.manualEdit" class="btn sm" @click="resetFromEditor">恢复自动整理资格</button>
            <span class="spacer"></span>
            <button class="btn" @click="editing = null">取消</button>
            <button class="btn primary" :disabled="photoBusy || editSaving" @click="saveEdit"><Save :size="13" />{{ editSaving ? '保存中…' : '保存修改' }}</button>
          </div>
        </div>
      </div>

      <!-- 底部状态条：任务进度（整理/解析） -->
      <div v-if="state.docImport.active" class="ds-import-strip">
        <LoaderCircle :size="13" class="spin" />
        <span>正在导入（{{ state.docImport.index }}/{{ state.docImport.count }}）{{ state.docImport.fileName }} · {{ importPercent }}%</span>
        <div class="dis-bar"><i :style="{ width: importPercent + '%' }"></i></div>
      </div>
    </template>

    <!-- V11.3.0 答题卡：作答状态总览与快速跳题 -->
    <Teleport to="body">
      <Transition name="as">
        <div v-if="answerSheetOpen" class="as-mask" data-testid="doc-answer-sheet" @click.self="answerSheetOpen = false" @contextmenu.prevent>
          <div class="as-panel" role="dialog" aria-modal="true" aria-label="答题卡">
            <div class="as-head">
              <div class="as-title">
                <span class="as-ico"><LayoutGrid :size="16" /></span>
                <div><b>答题卡</b><small>{{ doc ? (doc.title || doc.filename || '资料') : '资料' }} · 共 {{ questionCount }} 题</small></div>
              </div>
              <button class="icon-btn" title="关闭答题卡（Esc）" data-testid="doc-answer-sheet-close" @click="answerSheetOpen = false"><X :size="15" /></button>
            </div>
            <div class="as-summary">
              <span class="as-stat st-correct"><i></i>答对 {{ sheetStats.correct }}</span>
              <span class="as-stat st-wrong"><i></i>答错 {{ sheetStats.wrong }}</span>
              <span class="as-stat st-reference"><i></i>待自评 {{ sheetStats.reference }}</span>
              <span class="as-stat st-ungraded"><i></i>待补充 {{ sheetStats.ungraded }}</span>
              <span class="as-stat st-todo"><i></i>未做 {{ sheetStats.todo }}</span>
            </div>
            <div class="as-grid" data-testid="doc-answer-sheet-grid">
              <button v-for="(q, qi) in questionBlocks" :key="q.id" class="as-cell" :class="['st-' + questionStatus(q), { current: qi === practiceQIndex }]"
                      :data-testid="'doc-sheet-q-' + (qi + 1)" :data-status="questionStatus(q)" :title="'第 ' + (q.num || qi + 1) + ' 题 · ' + questionStatusLong(q)"
                      @click="jumpFromSheet(qi)">
                <b>{{ q.num || qi + 1 }}</b>
                <small>{{ questionStatusShort(q) }}</small>
              </button>
            </div>
            <div class="as-foot">
              <span class="as-legend"><i class="lg st-correct"></i>答对<i class="lg st-wrong"></i>答错<i class="lg st-reference"></i>待自评<i class="lg st-ungraded"></i>待补充<i class="lg st-todo"></i>未做</span>
              <button class="btn primary sm" @click="answerSheetOpen = false">继续作答</button>
            </div>
          </div>
        </div>
      </Transition>
    </Teleport>
  </div>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  ArrowLeft, FileText, Upload, Play, Pause, Square, ChevronLeft, ChevronRight, CheckCircle2, XCircle, Sparkles,
  BookOpen, ListChecks, Layers, Trash2, RefreshCw, Edit3, Save, X, Eye, EyeOff, Send, AlertTriangle, LoaderCircle,
  NotebookPen, ZoomIn, ZoomOut, RotateCcw, Check, ArrowUpRight, Lightbulb, Copy, Pencil, Eraser, Undo2, Image as ImageIcon, GripVertical, MoveDiagonal2, Hand, LayoutGrid, ListFilter
} from 'lucide-vue-next'
import {
  state, activeDoc, subjectList, toast, openDocument, closeDocument, updateDocMeta, deleteDocument,
  parseDocumentById, toggleDocParsePause, cancelDocParse, organizeDocBlocks, organizeDocAsOneCard, docOrganizePreview,
  submitDocAnswer, selfAssessDocAnswer, addDocBlockToMistake, patchDocBlock, resetDocBlockManual, reclassifyDocument,
  ensureBlockImage, selectNote, runAi, toggleRight, importDocsPick, aiAvailableSafe, copyText, readClipboardText, openImagePreview, confirmDialog
} from '../store.js'
import { assetUrl, call } from '../lib/bridge.js'
import { imeBlur } from '../lib/ime.js'
import { renderPdfPage } from '../lib/pdfCache.js'
import { blockFullText, cleanOcrText } from '../lib/docParser.js'
import { savePhoto, askAboutQuestion } from '../lib/photo.js'
import { parseChoiceAnswerKeys, choiceKeysFor, isChoiceBlock } from '../lib/choiceAnswer.js'
import { loadMemory, saveMemory } from '../lib/memory.js'
import { openContextMenu, selectedTextAt, editableTargetAt, editableSelection, insertIntoEditable, deleteEditableSelection, selectAllEditable, contextMenu } from '../lib/contextMenu.js'
import MathText from './MathText.vue'

const doc = activeDoc
const mode = ref('read')
const filterType = ref('all')
const outlinePage = ref(0)
const readerPage = ref(1)
const pdfZoom = ref(1.15)
const canvasEl = ref(null)
const readScrollEl = ref(null)
const renderBusy = ref(false)
const pdfError = ref('')
const renderSeq = { v: 0 }
const selectedId = ref('')
const practiceAnswer = ref('')
const practiceImageOpen = ref(false)
const previewError = ref(false)
async function loadPracticeImage(regenerate = false) {
  const block = practiceBlock.value
  if (!isPdf.value || !block?.rect || mode.value !== 'practice') return
  const rel = await ensureBlockImage(doc.value, block, regenerate)
  if (practiceBlock.value === block) previewError.value = !rel
}
// V12.0.0：折叠态不预裁题图，用户展开时再截取，减少切题阻塞。
function togglePracticeImage() {
  practiceImageOpen.value = !practiceImageOpen.value
  if (practiceImageOpen.value) loadPracticeImage()
}
function figuresOf(b) {
  return ((b && b.figures) || []).filter(f => f && f.rel)
}
function previewFigure(f) {
  const figs = figuresOf(practiceBlock.value)
  if (!f || !f.rel || !figs.length) return
  openImagePreview({
    title: `第 ${practiceBlock.value?.num || practiceQIndex.value + 1} 题图`,
    images: figs.map(x => ({ rel: x.rel, caption: x.caption || '题图' })),
    index: Math.max(0, figs.indexOf(f))
  })
}
const showAnswerMap = ref({})
const hideAnswerMap = ref({})
const answerSheetOpen = ref(false)
const submitting = ref(false)
const editing = ref(null)
const pageTextOpen = ref(false)
const highlightRect = ref(null)
const highlightPage = ref(0)
const useAi = ref(true)
const useAiParse = ref(true)

// ---------- V11.0.9 资料阅读断点记忆（每份资料：模式/页码/缩放/题目/筛选/滚动位置） ----------
const scrollSnapshot = { read: 0, practice: 0, organize: 0 }
let practiceScrollMap = {}
let docViewTimer = null
let docViewRestoredFor = ''
let docRestoreActive = false
let currentPracticeId = ''
let scrollApplyGuard = false
let scrollApplyTimer = null
let scrollRestoreTimer = null
let scrollRestoreToken = 0
let scrollRestoreState = { active: false, applied: 0, target: 0 }
function cancelScrollRestore() {
  scrollRestoreToken++
  scrollRestoreState.active = false
  if (scrollRestoreTimer) { clearTimeout(scrollRestoreTimer); scrollRestoreTimer = null }
}

function panelForMode(m) {
  if (m === 'read') return readScrollEl.value || document.querySelector('.read-scroll')
  if (m === 'practice') return document.querySelector('.practice-scroll')
  if (m === 'organize') return document.querySelector('.org-scroll')
  return null
}
function setPanelScrollInstant(el, top) {
  if (!el) return
  const y = Math.max(0, Math.round(Number(top) || 0))
  try { el.scrollTo({ top: y, behavior: 'instant' }) } catch (e) { el.scrollTop = y }
}
function armScrollApplyGuard() {
  scrollApplyGuard = true
  if (scrollApplyTimer) clearTimeout(scrollApplyTimer)
  scrollApplyTimer = setTimeout(() => { scrollApplyGuard = false; scrollApplyTimer = null }, 90)
}
function capturePracticeScroll(id) {
  const el = panelForMode('practice')
  if (!el || !id) return
  const top = Math.max(0, Math.round(el.scrollTop))
  practiceScrollMap[id] = top
  scrollSnapshot.practice = top
}
function captureScrollForMode(m) {
  if (m === 'practice') {
    const el = panelForMode('practice')
    if (el && currentPracticeId) { const top = Math.max(0, Math.round(el.scrollTop)); practiceScrollMap[currentPracticeId] = top; scrollSnapshot.practice = top }
    return
  }
  const el = panelForMode(m)
  if (el) scrollSnapshot[m] = Math.max(0, Math.round(el.scrollTop))
}
function applyActiveScroll() {
  const m = mode.value
  const el = panelForMode(m)
  if (!el) return
  const id = doc.value && doc.value.id
  let top = Math.max(0, Number(scrollSnapshot[m]) || 0)
  if (m === 'practice' && currentPracticeId) top = Math.max(0, Number(practiceScrollMap[currentPracticeId]) || 0)
  cancelScrollRestore()
  const token = scrollRestoreToken
  setPanelScrollInstant(el, top)
  armScrollApplyGuard()
  scrollRestoreState = { active: true, applied: el.scrollTop, target: top }
  let tries = 0
  // 文档图片 / 公式异步加载会让页面变高：短暂重试到目标位置，用户主动滚动则停止
  const schedule = () => {
    if (token !== scrollRestoreToken) return
    scrollRestoreTimer = setTimeout(() => {
      scrollRestoreTimer = null
      if (token !== scrollRestoreToken || !doc.value || doc.value.id !== id || mode.value !== m) return
      const el2 = panelForMode(m)
      if (!el2) return
      if (Math.abs(el2.scrollTop - scrollRestoreState.applied) > 8) { scrollRestoreState.active = false; return }
      const max = Math.max(0, el2.scrollHeight - el2.clientHeight)
      const desired = Math.min(scrollRestoreState.target, max)
      if (Math.abs(el2.scrollTop - desired) > 2 && (scrollRestoreState.target <= max || el2.scrollTop < max - 2)) {
        setPanelScrollInstant(el2, scrollRestoreState.target)
        armScrollApplyGuard()
        scrollRestoreState.applied = el2.scrollTop
      }
      if (++tries < 5) schedule()
      else scrollRestoreState.active = false
    }, tries < 2 ? 110 : 240)
  }
  schedule()
}
function queueDocViewSave(delay = 160) {
  if (docViewTimer) clearTimeout(docViewTimer)
  docViewTimer = setTimeout(() => { docViewTimer = null; saveDocViewNow() }, delay)
}
function saveDocViewNow(forceId = '') {
  if (docViewTimer) { clearTimeout(docViewTimer); docViewTimer = null }
  const d = doc.value
  const id = forceId || (d && d.id)
  if (!id || docViewRestoredFor !== id) return
  if (!forceId && (!d || d.status !== 'parsed')) return
  saveMemory('doc_view:' + id, {
    v: 2,
    mode: mode.value,
    readerPage: readerPage.value,
    pdfZoom: pdfZoom.value,
    selectedId: selectedId.value || '',
    filterType: filterType.value,
    outlinePage: outlinePage.value,
    pageTextOpen: !!pageTextOpen.value,
    readScrollTop: Math.max(0, Number(scrollSnapshot.read) || 0),
    orgScrollTop: Math.max(0, Number(scrollSnapshot.organize) || 0),
    practiceId: currentPracticeId || ((mode.value === 'practice' && selectedId.value) ? selectedId.value : ''),
    practiceScrollTop: Math.max(0, Number(scrollSnapshot.practice) || 0),
    practiceScrollMap: { ...practiceScrollMap },
    updatedAt: Date.now()
  })
}
function flushDocViewSave() {
  if (docViewTimer) { clearTimeout(docViewTimer); docViewTimer = null }
  saveDocViewNow()
}
function onDocMemFlush() { flushDocViewSave() }
function onDocScroll(m, event) {
  if (docRestoreActive || scrollApplyGuard) return
  const el = event && event.currentTarget
  if (!el) return
  const top = Math.max(0, Math.round(el.scrollTop))
  if (scrollRestoreState.active) {
    if (Math.abs(top - scrollRestoreState.applied) <= 8) return
    cancelScrollRestore()
  }
  if (m === 'practice') {
    const id = (mode.value === 'practice' && selectedId.value) ? selectedId.value : currentPracticeId
    if (id) practiceScrollMap[id] = top
    scrollSnapshot.practice = top
  } else {
    scrollSnapshot[m] = top
    if (m === 'organize') maybeLoadMoreOutline(el)
  }
  if (mode.value === m) queueDocViewSave()
}
function restoreDocViewFor(id) {
  const d = doc.value
  if (!d || d.id !== id) return false
  const saved = loadMemory('doc_view:' + id, null)
  const list = d.blocks || []
  const qs = list.filter(b => b.type === 'question')
  let savedMode = saved && ['read', 'practice', 'organize'].includes(saved.mode) ? saved.mode : 'read'
  if (savedMode === 'practice' && !qs.length) savedMode = 'read'
  const pages = Math.max(1, (d.pages && d.pages.length) || (d.stats && d.stats.pages) || 1)
  const page = saved ? Math.max(1, Math.min(pages, Math.round(Number(saved.readerPage) || 1))) : 1
  const zoomRaw = saved ? Number(saved.pdfZoom) : 1.15
  const zoom = Math.round(Math.max(0.7, Math.min(2.4, Number.isFinite(zoomRaw) ? zoomRaw : 1.15)) * 100) / 100
  const filter = saved && ['all', 'question', 'knowledge'].includes(saved.filterType) ? saved.filterType : 'all'
  let olPage = saved ? Math.max(0, Math.round(Number(saved.outlinePage) || 0)) : 0
  if (olPage > pages) olPage = 0
  let sel = saved && saved.selectedId ? String(saved.selectedId) : ''
  if (!list.some(b => b.id === sel)) sel = ''
  if (savedMode === 'practice') {
    if (!qs.some(b => b.id === sel)) sel = qs[0] ? qs[0].id : ''
  } else if (!sel) {
    sel = qs[0] ? qs[0].id : ((list[0] || {}).id || '')
  }
  practiceScrollMap = (saved && saved.practiceScrollMap && typeof saved.practiceScrollMap === 'object') ? { ...saved.practiceScrollMap } : {}
  const savedPid = (saved && saved.practiceId && qs.some(b => b.id === saved.practiceId)) ? saved.practiceId : ''
  if (!savedPid && saved && saved.practiceScrollTop && sel && qs.some(b => b.id === sel)) {
    practiceScrollMap[sel] = Math.max(0, Number(saved.practiceScrollTop) || 0)
  }
  if (savedPid && practiceScrollMap[savedPid] == null && saved && saved.practiceScrollTop) {
    practiceScrollMap[savedPid] = Math.max(0, Number(saved.practiceScrollTop) || 0)
  }
  currentPracticeId = (qs.some(b => b.id === sel)) ? sel : savedPid
  scrollSnapshot.read = saved ? Math.max(0, Number(saved.readScrollTop) || 0) : 0
  scrollSnapshot.practice = (currentPracticeId && practiceScrollMap[currentPracticeId] != null)
    ? Math.max(0, Number(practiceScrollMap[currentPracticeId]) || 0)
    : 0
  scrollSnapshot.organize = saved ? Math.max(0, Number(saved.orgScrollTop) || 0) : 0
  docRestoreActive = true
  mode.value = savedMode
  filterType.value = filter
  outlinePage.value = olPage
  readerPage.value = page
  pdfZoom.value = zoom
  pageTextOpen.value = !!(saved && saved.pageTextOpen) && savedMode === 'read'
  selectedId.value = sel
  docViewRestoredFor = id
  return true
}

// ---------- 刷题页草稿纸（悬浮可拖动 / 位置与开合全局记忆 / 笔迹按题保存） ----------
const SCRATCH_W = 860
const SCRATCH_H = 420
const SCRATCH_COLORS = ['#c4b2ff', '#ff8b9a', '#78c6ff', '#72e0b6', '#ffd166']
const SCRATCH_UI_KEY = 'studymoon_doc_scratch_ui_v1'
const SCRATCH_MIN_W = 400
const SCRATCH_MIN_H = 280
const SCRATCH_DEFAULT_W = 640
const SCRATCH_DEFAULT_H = 422
const SCRATCH_MIN_ZOOM = 0.5
const SCRATCH_MAX_ZOOM = 3
// V11.0.7 及以前的笔迹使用 860×420 逻辑坐标（随草稿板放大而被整体拉伸）；迁移到 1:1 世界坐标时按常见悬浮宽度缩放一次。
const SCRATCH_LEGACY_SCALE = 0.75
function scratchClampNum(v, min, max, fallback) {
  if (v === null || v === undefined || v === '' || typeof v === 'boolean') return fallback
  const n = Number(v)
  if (!Number.isFinite(n)) return fallback
  return Math.min(max, Math.max(min, n))
}
function scratchClampZoom(v) {
  const n = Number(v)
  if (!Number.isFinite(n)) return 1
  return Math.round(Math.min(SCRATCH_MAX_ZOOM, Math.max(SCRATCH_MIN_ZOOM, n)) * 100) / 100
}
function scratchUiLoad() {
  try {
    const raw = localStorage.getItem(SCRATCH_UI_KEY)
    const data = raw ? JSON.parse(raw) : null
    return data && typeof data === 'object' ? data : null
  } catch (e) { return null }
}
const savedScratchUi = scratchUiLoad()
const scratchOpen = ref(savedScratchUi ? savedScratchUi.open !== false : false)
const scratchDocked = ref(savedScratchUi ? savedScratchUi.docked === true : false)
const scratchSize = ref({
  w: savedScratchUi && Number.isFinite(Number(savedScratchUi.w)) ? Math.max(SCRATCH_MIN_W, Number(savedScratchUi.w)) : SCRATCH_DEFAULT_W,
  h: savedScratchUi && Number.isFinite(Number(savedScratchUi.h)) ? Math.max(SCRATCH_MIN_H, Number(savedScratchUi.h)) : SCRATCH_DEFAULT_H
})
const scratchPos = ref({
  x: savedScratchUi && Number.isFinite(savedScratchUi.x) ? savedScratchUi.x : null,
  y: savedScratchUi && Number.isFinite(savedScratchUi.y) ? savedScratchUi.y : null
})
const scratchDragging = ref(false)
const scratchDockReady = ref(false)
const scratchDockRect = ref(null)
const scratchResizing = ref(false)
const practicePaneEl = ref(null)
const scratchPanelEl = ref(null)
let scratchDragState = null
let scratchDockDragState = null
let scratchResizeState = null
let scratchResizeTimer = null
const scratchTool = ref('pen')
const scratchColor = ref(SCRATCH_COLORS[0])
const scratchPenWidth = ref(scratchClampNum(savedScratchUi && savedScratchUi.penWidth, 1, 10, 4))
const scratchEraserWidth = ref(scratchClampNum(savedScratchUi && savedScratchUi.eraserWidth, 8, 64, 24))
const scratchStrokes = ref([])
const scratchCanvasEl = ref(null)
// 画布视图：笔迹使用世界坐标（100% 时 1 世界像素 = 1 CSS 像素），放大草稿板只增加可见面积，不改变已有笔迹尺寸。
const scratchZoom = ref(1)
const scratchPan = ref({ x: 0, y: 0 })
const scratchPanning = ref(false)
const scratchZoomPercent = computed(() => Math.round(scratchZoom.value * 100))
let scratchDraw = null
let scratchPanState = null
let scratchCanvasObserver = null
let scratchViewSaveTimer = null
const scratchDockHintStyle = computed(() => {
  const r = scratchDockRect.value
  if (!r) return {}
  return { left: r.x + 'px', top: r.y + 'px', width: r.w + 'px', height: r.h + 'px' }
})
const scratchPanelStyle = computed(() => {
  if (scratchDocked.value) return {}
  const st = {}
  if (Number.isFinite(scratchPos.value.x)) { st.left = scratchPos.value.x + 'px'; st.right = 'auto' }
  if (Number.isFinite(scratchPos.value.y)) { st.top = scratchPos.value.y + 'px'; st.bottom = 'auto' }
  const w = Number(scratchSize.value.w), h = Number(scratchSize.value.h)
  if (Number.isFinite(w) && w > 0) st.width = Math.round(w) + 'px'
  if (Number.isFinite(h) && h > 0) st.height = Math.round(h) + 'px'
  return st
})
const scratchCanvasBgStyle = computed(() => {
  const z = scratchZoom.value || 1
  const size = Math.max(4, 22 * z)
  return {
    backgroundSize: `${size}px ${size}px`,
    backgroundPosition: `${-scratchPan.value.x * z}px ${-scratchPan.value.y * z}px`
  }
})

const isPdf = computed(() => !!doc.value && doc.value.kind === 'pdf')
const blocks = computed(() => (doc.value && doc.value.blocks) || [])
const questionBlocks = computed(() => blocks.value.filter(b => b.type === 'question'))
const questionCount = computed(() => questionBlocks.value.length)
const knowledgeCount = computed(() => blocks.value.filter(b => b.type === 'knowledge').length)
const pageCount = computed(() => Math.max(1, (doc.value && doc.value.pages && doc.value.pages.length) || (doc.value && doc.value.stats && doc.value.stats.pages) || 1))
const pageNumbers = computed(() => Array.from({ length: pageCount.value }, (_, i) => i + 1))
const pageBlockIds = computed(() => blocks.value.filter(b => b.page === readerPage.value).map(b => b.id))
const currentPageBlocks = computed(() => blocks.value.filter(b => b.page === readerPage.value))
const currentPageMeta = computed(() => (doc.value && doc.value.pages && doc.value.pages[readerPage.value - 1]) || null)
const pageText = computed(() => {
  if (!doc.value) return ''
  if (isPdf.value) return (currentPageMeta.value && currentPageMeta.value.text) || ''
  return (doc.value.pages && doc.value.pages[0] && doc.value.pages[0].text) || ''
})
const outlineBlocks = computed(() => blocks.value.filter(b => {
  if (filterType.value !== 'all' && b.type !== filterType.value) return false
  if (outlinePage.value && b.page !== outlinePage.value) return false
  return true
}))
// V12.0.0：大文档（上千内容块）首屏只渲染前 120 项，滚动/点按钮渐进加载；避免切换模式、点题时整列 DOM 重排卡顿。
const OUTLINE_PAGE_SIZE = 120
const outlineShowLimit = ref(OUTLINE_PAGE_SIZE)
const visibleOutlineBlocks = computed(() => {
  const all = outlineBlocks.value
  return all.length > outlineShowLimit.value ? all.slice(0, outlineShowLimit.value) : all
})
function loadMoreOutline() {
  const total = outlineBlocks.value.length
  if (outlineShowLimit.value >= total) return
  outlineShowLimit.value = Math.min(total, outlineShowLimit.value + OUTLINE_PAGE_SIZE)
}
function maybeLoadMoreOutline(el) {
  if (!el) return
  if (el.scrollTop + el.clientHeight >= el.scrollHeight - 320) loadMoreOutline()
}
function onOutlineScroll(e) { maybeLoadMoreOutline(e && e.currentTarget) }
watch([() => (doc.value && doc.value.id) || '', filterType, outlinePage], () => { outlineShowLimit.value = OUTLINE_PAGE_SIZE })
watch(() => blocks.value.length, () => { outlineShowLimit.value = OUTLINE_PAGE_SIZE })
const selectedBlock = computed(() => blocks.value.find(b => b.id === selectedId.value) || null)
const practiceBlock = computed(() => {
  const s = blocks.value.find(b => b.id === selectedId.value && b.type === 'question')
  return s || questionBlocks.value[0] || null
})
const practiceQIndex = computed(() => {
  if (!practiceBlock.value) return 0
  const i = questionBlocks.value.findIndex(b => b.id === practiceBlock.value.id)
  return i >= 0 ? i : 0
})
const answerVisible = computed(() => {
  const b = practiceBlock.value
  if (!b) return false
  if (hideAnswerMap.value[b.id]) return false
  return !!showAnswerMap.value[b.id] || !!progressOf(b)
})
const practiceStats = computed(() => {
  let correct = 0, wrong = 0, todo = 0
  for (const b of questionBlocks.value) {
    const p = progressOf(b)
    if (!p || !p.done) todo++
    else if (p.grade === 'correct') correct++
    else if (p.grade === 'wrong') wrong++
    else todo++
  }
  return { correct, wrong, todo }
})
const doneCount = computed(() => questionBlocks.value.filter(b => progressOf(b) && progressOf(b).done).length)
const sheetStats = computed(() => {
  let correct = 0, wrong = 0, reference = 0, ungraded = 0, todo = 0
  for (const b of questionBlocks.value) {
    const st = questionStatus(b)
    if (st === 'correct') correct++
    else if (st === 'wrong') wrong++
    else if (st === 'reference') reference++
    else if (st === 'ungraded') ungraded++
    else todo++
  }
  return { correct, wrong, reference, ungraded, todo }
})
const allPreview = computed(() => (doc.value ? docOrganizePreview(doc.value) : { total: 0, newCount: 0, organized: 0, manual: 0, empty: 0, tokens: 0, useAi: false }))
const combinedCardNote = computed(() => {
  if (!doc.value) return null
  return state.notes.find(n => n && !n.deletedAt && n.combinedDoc && n.sourceDocId === doc.value.id) || null
})
const pagePreview = computed(() => (doc.value ? docOrganizePreview(doc.value, pageBlockIds.value) : { newCount: 0, organized: 0, manual: 0 }))
const aiReady = computed(() => {
  try { return typeof aiAvailableSafe === 'function' ? aiAvailableSafe() : false } catch (e) { return false }
})
watch(aiReady, (v) => { if (!v) useAi.value = false }, { immediate: true })
const parsingThis = computed(() => !!(doc.value && state.docTask.active && state.docTask.kind === 'parse' && state.docTask.docId === doc.value.id))
const parseDetail = computed(() => {
  if (!doc.value) return ''
  if (parsingThis.value) return state.docTask.detail || '正在解析…'
  return (doc.value.parseProgress && doc.value.parseProgress.detail) || '正在解析…'
})
const parsePercent = computed(() => {
  if (!doc.value) return 0
  if (parsingThis.value) {
    const t = Number(state.docTask.total) || 1, c = Number(state.docTask.current) || 0
    return Math.max(2, Math.min(100, Math.round(c / t * 100)))
  }
  const p = doc.value.parseProgress || {}
  const t = Number(p.total) || 1, c = Number(p.current) || 0
  return Math.max(2, Math.min(100, Math.round(c / t * 100)))
})
const parsePhase = computed(() => {
  if (!doc.value) return 'read'
  if (parsingThis.value) return state.docTask.phase || (state.docTask.detail && state.docTask.detail.indexOf('OCR') >= 0 ? 'ocr' : 'parse')
  return (doc.value.parseProgress && doc.value.parseProgress.phase) || 'read'
})
const importPercent = computed(() => {
  const it = state.docImport
  if (!it.total) return 0
  return Math.max(1, Math.min(100, Math.round(it.loaded / it.total * 100)))
})
const highlightStyle = computed(() => {
  const b = blocks.value.find(x => x.id === selectedId.value)
  const pg = doc.value && doc.value.pages && doc.value.pages[readerPage.value - 1]
  const r = highlightRect.value
  if (!r || !pg || !pg.w || !pg.h) return { display: 'none' }
  return {
    left: (r.x / pg.w * 100) + '%', top: (r.y / pg.h * 100) + '%',
    width: (r.w / pg.w * 100) + '%', height: (r.h / pg.h * 100) + '%'
  }
})
const editingBlock = computed(() => (editing.value ? blocks.value.find(b => b.id === editing.value.id) || null : null))
const manualSubjectValue = computed(() => {
  const d = doc.value
  if (!d) return ''
  return d.subject && d.subjectManual !== false ? d.subject : ''
})
const editSubjectOptions = computed(() => {
  const names = subjectList.value.map(s => s.name)
  const cur = String((editing.value && editing.value.subject) || '').trim()
  if (cur && !names.includes(cur)) names.push(cur)
  return names
})
const docSubjectOptions = computed(() => {
  const names = subjectList.value.map(s => s.name)
  const cur = manualSubjectValue.value
  if (cur && !names.includes(cur)) names.unshift(cur)
  return names.map(name => ({ name }))
})
function blockSubjectLabel(b) {
  if (!b) return ''
  if (doc.value && doc.value.subject && doc.value.subjectManual !== false) return doc.value.subject
  return b.subject || (doc.value && doc.value.autoSubject) || ''
}
function blockChapterLabel(b) { return b && b.chapter ? String(b.chapter) : '' }

function docExtLabel(d) {
  const e = String((d && d.ext) || '').toLowerCase()
  if (e === '.pdf') return 'PDF'
  if (e === '.docx') return 'Word'
  if (e === '.doc') return 'Word 旧版'
  return (e || '资料').replace('.', '').toUpperCase()
}
function progressOf(b) { return b && doc.value && doc.value.progress ? doc.value.progress[b.id] || null : null }
const activeNoteIds = computed(() => new Set((state.notes || []).filter(n => n && !n.deletedAt).map(n => n.id)))
function hasNote(b) { return !!(b && b.noteId && activeNoteIds.value.has(b.noteId)) }
function noteTitleOf(b) {
  const n = b && b.noteId ? state.notes.find(x => x.id === b.noteId) : null
  return (n && n.title) || (b && b.noteTitle) || '已整理笔记'
}
function openNoteOf(b) {
  if (!b || !b.noteId) return
  const n = state.notes.find(x => x.id === b.noteId && !x.deletedAt)
  if (!n) { toast('对应笔记已被删除，可重新整理这一块', 'info'); return }
  selectNote(n.id)
}
function hasMistake(b) { return !!(b && ((b.mistakeId && state.mistakes.some(m => m.id === b.mistakeId)) || state.mistakes.some(m => m.sourceDocId === doc.value?.id && m.sourceBlockId === b.id))) }
function gradeClass(g) { return g === 'correct' ? 'correct' : g === 'wrong' ? 'wrong' : g === 'reference' ? 'reference' : 'ungraded' }
function gradeToLabel(g) {
  if (g === 'correct') return '答对'
  if (g === 'wrong') return '答错'
  if (g === 'reference') return '待自评'
  if (g === 'ungraded') return '待补充答案'
  return '已作答'
}
function progressLabel(g) { return gradeToLabel(g) }

function onTitleChange(e) {
  const v = String(e.target.value || '').trim() || '未命名资料'
  if (doc.value && v !== doc.value.title) updateDocMeta(doc.value.id, { title: v })
}
async function onSubjectChange(e) {
  if (!doc.value) return
  const v = String(e.target.value || '')
  const id = doc.value.id
  await updateDocMeta(id, { subject: v, subjectManual: !!v })
  if (v) toast(`已固定资料学科为「${v}」`, 'success')
  else {
    const r = await reclassifyDocument(id)
    if (!r || (!r.typeChanged && !r.subjectChanged)) toast('已恢复按题目自动识别学科', 'success')
  }
}
async function reclassify() {
  if (!doc.value) return
  if (state.docTask.active) { toast('当前有任务进行中，请稍候', 'info'); return }
  if (doc.value.status !== 'parsed') { toast('请等待资料解析完成后再重新分类', 'info'); return }
  await reclassifyDocument(doc.value.id)
}

async function reparse() {
  if (!doc.value) return
  if (state.docTask.active) { toast('当前有任务进行中，请稍候', 'info'); return }
  const ok = await confirmDialog({ title: '重新解析资料？', message: '重新解析会重新切分题目/知识点，之前的整理关联会清空。', detail: '已生成的笔记与错题仍会保留，但不再与旧分块关联；结构相同的题目会保留作答进度。解析失败或取消时会保留上次结果。', confirmText: '重新解析' })
  if (!ok) return
  await parseDocumentById(doc.value.id, { useAi: useAiParse.value && aiReady.value })
}
async function removeDoc() {
  if (!doc.value) return
  const ok = await confirmDialog({ title: '删除资料', message: `删除资料《${doc.value.title || doc.value.filename || ''}》？`, detail: '已整理出的笔记与错题会保留，原资料与分块数据将被删除。', danger: true, confirmText: '删除资料' })
  if (!ok) return
  await deleteDocument(doc.value.id)
}

// ---------- 大纲与跳转 ----------
function selectOutlineBlock(b) {
  if (!b) return
  selectedId.value = b.id
  if (mode.value === 'read') {
    if (isPdf.value && b.page) { highlightRect.value = b.rect || null; highlightPage.value = b.page; if (b.page !== readerPage.value) readerPage.value = b.page }
  } else if (mode.value === 'practice') {
    if (b.type !== 'question') { locateBlock(b); toast('这是知识点，已为你定位到原文；如需刷题可在「整理 → 编辑」把它改为题目', 'info') }
  } else if (mode.value === 'organize') {
    if (isPdf.value && b.page && readerPage.value !== b.page) readerPage.value = b.page
  }
}
function locateBlock(b) {
  if (!b) return
  selectedId.value = b.id
  mode.value = 'read'
  if (isPdf.value && b.page) {
    highlightRect.value = b.rect || null; highlightPage.value = b.page
    readerPage.value = b.page
  }
}
function jumpToBlock(b, act) {
  selectedId.value = b.id
  if (act === 'practice' && b.type === 'question') { mode.value = 'practice' }
  else if (isPdf.value && b.page) { mode.value = 'read'; highlightRect.value = b.rect || null; highlightPage.value = b.page; readerPage.value = b.page }
  else { mode.value = 'read' }
}
function goPage(n) {
  const p = Math.max(1, Math.min(pageCount.value, Math.round(Number(n) || 1)))
  const changed = p !== readerPage.value
  highlightRect.value = null
  readerPage.value = p
  pdfError.value = ''
  if (changed) {
    scrollSnapshot.read = 0
    cancelScrollRestore()
    nextTick(() => {
      if (mode.value !== 'read') return
      const el = panelForMode('read')
      if (!el) return
      cancelScrollRestore()
      setPanelScrollInstant(el, 0)
      armScrollApplyGuard()
      queueDocViewSave()
    })
  }
}
function setPdfZoom(z) {
  const next = Math.round(Math.max(0.7, Math.min(2.4, Number(z) || 1.15)) * 100) / 100
  pdfZoom.value = next
}
function enterPractice() {
  mode.value = 'practice'
  if (!questionBlocks.value.length) return
  if (!blocks.value.some(b => b.id === selectedId.value && b.type === 'question')) selectedId.value = questionBlocks.value[0].id
  syncAnswerFromProgress()
}
function questionStatus(b) {
  const p = progressOf(b)
  if (!p || !p.done) return 'todo'
  if (p.grade === 'correct') return 'correct'
  if (p.grade === 'wrong') return 'wrong'
  if (p.grade === 'reference') return 'reference'
  if (p.grade === 'ungraded') return 'ungraded'
  return 'todo'
}
function questionStatusShort(b) {
  const st = questionStatus(b)
  return st === 'correct' ? '答对' : st === 'wrong' ? '答错' : st === 'reference' ? '自评' : st === 'ungraded' ? '待补' : '未做'
}
function questionStatusLong(b) {
  const st = questionStatus(b)
  return st === 'correct' ? '答对' : st === 'wrong' ? '答错' : st === 'reference' ? '待自评' : st === 'ungraded' ? '待补充答案' : '未做'
}
function jumpFromSheet(i) {
  answerSheetOpen.value = false
  gotoQuestionByIndex(i)
}
function revealAnswerFor(id) {
  if (!id) return
  hideAnswerMap.value = { ...hideAnswerMap.value, [id]: false }
  showAnswerMap.value = { ...showAnswerMap.value, [id]: true }
}
function gotoQuestionByIndex(i) {
  const q = questionBlocks.value[i]
  if (!q) return
  // 题目切换的滚动位置由 selectedId watcher 按题恢复（切回做过的题回到上次停下的位置）
  selectedId.value = q.id
  syncAnswerFromProgress()
}
function syncAnswerFromProgress() {
  const b = practiceBlock.value
  const p = b ? progressOf(b) : null
  practiceAnswer.value = (p && p.myAnswer) || ''
}
function selectedChoiceKeys(b) {
  if (!b || !isChoiceBlock(b)) return ''
  return parseChoiceAnswerKeys(b.options, practiceAnswer.value)
}
function isMultiAnswer(b) {
  if (!b || !isChoiceBlock(b)) return false
  const keys = choiceKeysFor(b)
  if (keys.length > 1) return true
  return /multi|多选/i.test(String(b.qtype || ''))
}
function isOptionSelected(key) {
  const b = practiceBlock.value
  const k = String(key || '').toUpperCase()
  if (b && isChoiceBlock(b)) return selectedChoiceKeys(b).includes(k)
  return String(practiceAnswer.value || '').toUpperCase().indexOf(k) >= 0
}
function optionIsCorrect(key) {
  const b = practiceBlock.value
  if (!b) return false
  if (isChoiceBlock(b)) return choiceKeysFor(b).includes(String(key || '').toUpperCase())
  return /^[A-H]$/i.test(String(b.answer || '').trim()) && String(b.answer || '').trim().toUpperCase() === String(key || '').toUpperCase()
}
function answerDisplayText(b) {
  if (!b) return ''
  if (isChoiceBlock(b)) {
    const keys = choiceKeysFor(b)
    if (keys) {
      const opts = b.options || []
      return keys.split('').map(k => {
        const o = opts.find(x => String((x && x.key) || '').toUpperCase() === k)
        return o && o.text ? `${k}. ${o.text}` : k
      }).join('；')
    }
  }
  return String(b.answer || '')
}
function pickOption(key) {
  const k = String(key || '').toUpperCase()
  if (!k) return
  if (isMultiAnswer(practiceBlock.value)) {
    const cur = selectedChoiceKeys(practiceBlock.value).split('').filter(Boolean)
    const at = cur.indexOf(k)
    if (at >= 0) cur.splice(at, 1); else cur.push(k)
    practiceAnswer.value = cur.sort().join('')
  } else {
    practiceAnswer.value = k
  }
}
function onOptionClick(e, key) {
  pickOption(key)
  // 鼠标点选后释放焦点，确保紧接着按 Enter / Space / 字母键执行的是刷题快捷键而不是再次触发按钮
  const el = e && e.currentTarget
  if (el && typeof el.blur === 'function') el.blur()
}
async function doSubmit() {
  const b = practiceBlock.value
  if (!b || !doc.value || submitting.value) return
  const ans = String(practiceAnswer.value || '').trim()
  if (!ans) {
    toast((b.options && b.options.length) ? '请先选择一个选项，再提交答案' : '请先填写你的答案，再提交', 'info')
    return
  }
  submitting.value = true
  try {
    const g = await submitDocAnswer(doc.value.id, b.id, ans)
    if (g && g.grade !== 'ungraded') revealAnswerFor(b.id)
  } catch (e) {
    toast('提交失败：' + (e && e.message ? e.message : e), 'error')
  } finally {
    submitting.value = false
  }
}
const selfAssessBusy = ref('')
async function doSelfAssess(b, ok) {
  if (!doc.value || !b || selfAssessBusy.value) return
  selfAssessBusy.value = b.id
  try { await selfAssessDocAnswer(doc.value.id, b.id, ok) }
  catch (e) { toast('自评保存失败：' + (e && e.message ? e.message : e), 'error') }
  finally { selfAssessBusy.value = '' }
}
function toggleReveal(b) {
  if (!b) return
  if (answerVisible.value) {
    hideAnswerMap.value = { ...hideAnswerMap.value, [b.id]: true }
    showAnswerMap.value = { ...showAnswerMap.value, [b.id]: false }
  } else {
    revealAnswerFor(b.id)
  }
  nextTick(() => {
    const p = document.querySelector('.practice-scroll')
    if (p && answerVisible.value) {
      const panel = p.querySelector('.q-answer-panel')
      if (panel && typeof panel.scrollIntoView === 'function') panel.scrollIntoView({ block: 'nearest', behavior: 'smooth' })
    }
  })
}
async function doAddMistake(b) {
  if (!doc.value || !b) return
  await addDocBlockToMistake(doc.value.id, b.id, { silent: false })
}
async function doOrganizeBlock(b) {
  if (!doc.value || !b) return
  const hadNote = hasNote(b)
  const res = await organizeDocBlocks(doc.value.id, [b.id], { useAi: useAi.value && aiReady.value, forceManual: true, reorganize: hadNote })
  if (res && res.created) {
    const live = blocks.value.find(x => x.id === b.id) || b
    if (live.answer || live.analysis) revealAnswerFor(b.id)
  }
}
async function doOrganizeAllPractice() {
  if (!doc.value) return
  const res = await organizeDocBlocks(doc.value.id, null, { useAi: useAi.value && aiReady.value })
  if (res && res.created && practiceBlock.value) {
    const b = practiceBlock.value
    if (b.answer || b.analysis) revealAnswerFor(b.id)
  }
}
async function doOrganizeSingle(b, forceManual) {
  if (!doc.value || !b) return
  if (hasNote(b)) { openNoteOf(b); return }
  await organizeDocBlocks(doc.value.id, [b.id], { useAi: useAi.value && aiReady.value, forceManual: !!forceManual })
}
async function doOrganizeAll() {
  if (!doc.value) return
  await organizeDocBlocks(doc.value.id, null, { useAi: useAi.value && aiReady.value })
}
async function doOrganizeOneCard() {
  if (!doc.value) return
  await organizeDocAsOneCard(doc.value.id, null, { useAi: useAi.value && aiReady.value })
}
function openCombinedNote() {
  if (combinedCardNote.value) selectNote(combinedCardNote.value.id)
}
async function doOrganizePage() {
  if (!doc.value) return
  await organizeDocBlocks(doc.value.id, pageBlockIds.value, { useAi: useAi.value && aiReady.value })
}
async function askAi(b) {
  if (!b || !doc.value) return
  const full = blockFullText(b).slice(0, 3600)
  toggleRight(true)
  const q = `请针对资料《${doc.value.title || doc.value.filename}》中的内容给出详细讲解（先给结论/答案，再分步骤推理，指出关键公式、易错点和相关知识点）：\n\n${full}`
  try { await runAi('followup', { question: q, userLabel: '资料库详解' }) } catch (e) { toast('发起 AI 详解失败：' + (e.message || e), 'error') }
}

// ---------- V11.1.0 资料库右键菜单 ----------
function askSelectionExplain(sel) {
  const text = String(sel || '').trim()
  if (!text) { toast('没有选中的文字', 'info'); return }
  toggleRight(true)
  const title = (doc.value && (doc.value.title || doc.value.filename)) || '资料'
  runAi('followup', {
    selection: text,
    question: `请解释我在资料《${title}》中选中的这段内容：先用一句话给结论，再分点说明原理、推导过程与易错提醒。`
  })
}
function openInlineEditMenu(e, el) {
  const sel = editableSelection(el)
  openContextMenu(e, {
    title: '输入框编辑', subtitle: '剪切、复制、粘贴与全选', icon: Copy, tone: 'blue',
    items: [
      { group: '文本编辑' },
      { label: '剪切', icon: Copy, shortcut: 'Ctrl+X', disabled: !sel, action: async () => { const ok = await copyText(sel, { silent: true }); if (ok) deleteEditableSelection(el) } },
      { label: '复制', icon: Copy, shortcut: 'Ctrl+C', disabled: !sel, action: () => copyText(sel, { message: '已复制文字' }) },
      { label: '粘贴', desc: '从剪贴板粘贴到光标位置', icon: Copy, shortcut: 'Ctrl+V', action: async () => { const t = await readClipboardText(); if (!t) { toast('剪贴板中没有可粘贴的文字', 'info'); return } insertIntoEditable(el, t) } },
      { label: '全选文本', icon: Copy, shortcut: 'Ctrl+A', action: () => selectAllEditable(el) },
      { sep: true },
      { label: '用星月助手解释选中内容', icon: Sparkles, disabled: !sel, action: () => askSelectionExplain(sel) }
    ]
  })
}
function openDataViewSwitch() {
  return [
    { sep: true },
    { group: '资料视图' },
    { label: '阅读模式', desc: '原版式阅读 PDF / Word 全文', icon: BookOpen, checked: mode.value === 'read', action: () => { mode.value = 'read' } },
    { label: '刷题模式', desc: '逐题作答、判分与草稿演算', icon: ListChecks, checked: mode.value === 'practice', action: () => enterPractice() },
    { label: '整理模式', desc: '查看内容块并整理成笔记', icon: Layers, checked: mode.value === 'organize', action: () => { mode.value = 'organize' } }
  ]
}
function onReadMenu(e) {
  const target = e.target && e.target.nodeType === 1 ? e.target : (e.target ? e.target.parentElement : null)
  const sel = selectedTextAt(target)
  const items = []
  const img = target && target.closest ? target.closest('img') : null
  if (img) {
    const src = String(img.currentSrc || img.src || '')
    const m = src.match(/media\.studymoon\.local\/(.+)$/)
    if (m) {
      items.push({ group: '图片' })
      items.push({ label: '查看大图', desc: '在灯箱中缩放查看原图', icon: ImageIcon, action: () => openImagePreview({ title: img.alt || '资料图片', images: [{ rel: decodeURIComponent(m[1].split('?')[0]), caption: img.alt || '原图' }] }) })
      items.push({ sep: true })
    }
  }
  if (sel && sel.trim()) {
    items.push({ group: '选中内容' })
    items.push({ label: '复制选中内容', desc: '只复制高亮文字', icon: Copy, shortcut: 'Ctrl+C', action: () => copyText(sel, { message: '已复制选中内容' }) })
    items.push({ label: '用星月助手解释', desc: '发送到右侧 AI 讲解这段资料', icon: Sparkles, action: () => askSelectionExplain(sel) })
    items.push({ sep: true })
  }
  items.push({ group: '本页操作' })
  items.push({ label: '复制本页文字', desc: pageText.value ? (isPdf.value ? '复制当前页提取出的文字' : '复制全文纯文本') : '本页暂未提取到文字', icon: Copy, action: () => copyCurrentPageText() })
  if (pageBlockIds.value.length) items.push({ label: '整理本页内容块', desc: '本页共有 ' + pageBlockIds.value.length + ' 个题目/知识点块', icon: Layers, action: () => { mode.value = 'organize'; if (pageBlockIds.value[0]) selectedId.value = pageBlockIds.value[0]; toast('已切换到整理模式，可整理本页内容', 'info') } })
  if (isPdf.value) {
    items.push({ label: '上一页', desc: '第 ' + Math.max(1, readerPage.value - 1) + ' 页', icon: ChevronLeft, disabled: readerPage.value <= 1, action: () => goPage(readerPage.value - 1) })
    items.push({ label: '下一页', desc: '第 ' + Math.min(pageCount.value, readerPage.value + 1) + ' 页', icon: ChevronRight, disabled: readerPage.value >= pageCount.value, action: () => goPage(readerPage.value + 1) })
    items.push({ sep: true })
    items.push({ group: '页面缩放 · 当前 ' + Math.round((pdfZoom.value || 1) * 100) + '%' })
    items.push({ label: '放大页面', icon: ZoomIn, action: () => setPdfZoom((pdfZoom.value || 1) + 0.15) })
    items.push({ label: '缩小页面', icon: ZoomOut, action: () => setPdfZoom((pdfZoom.value || 1) - 0.15) })
    items.push({ label: '适合宽度', desc: '恢复页宽自适应显示', icon: RotateCcw, action: () => setPdfZoom(1.15) })
    items.push({ label: '重置为 100%', icon: RotateCcw, action: () => setPdfZoom(1) })
  }
  items.push(...openDataViewSwitch())
  openContextMenu(e, {
    title: '资料阅读 · ' + (doc.value ? (doc.value.title || doc.value.filename || '未命名资料') : ''),
    subtitle: isPdf.value ? ('第 ' + readerPage.value + ' / ' + pageCount.value + ' 页 · 缩放 ' + Math.round((pdfZoom.value || 1) * 100) + '%') : 'Word 流式阅读',
    icon: BookOpen, tone: 'blue', width: 304, items
  })
}
function onOptionMenu(e, b, o) {
  if (!b || !o) return
  const optText = o.key + '. ' + o.text
  const items = [
    { group: '选项 ' + o.key },
    { label: '复制该选项', desc: '复制「' + o.key + '. ' + String(o.text || '').slice(0, 16) + (String(o.text || '').length > 16 ? '…' : '') + '」', icon: Copy, action: () => copyText(optText, { message: '已复制选项 ' + o.key }) },
    { label: '复制题干文字', icon: FileText, action: () => copyText(b.text || blockFullText(b), { message: '已复制题干文字' }) },
    { sep: true },
    { label: '用 AI 详解本题', desc: '讲解题干、选项与易错点', icon: Sparkles, disabled: !doc.value, action: () => askAi(b) },
    { label: answerVisible.value ? '隐藏参考答案' : '显示参考答案', icon: answerVisible.value ? EyeOff : Eye, action: () => toggleReveal(b) }
  ]
  if (!hasMistake(b)) items.push({ label: '收进错题本', desc: '按本题原图与解析收录', icon: NotebookPen, action: () => doAddMistake(b) })
  openContextMenu(e, { title: '选项 ' + o.key, subtitle: '第 ' + (b.num || (practiceQIndex.value + 1)) + ' 题', icon: ListChecks, tone: 'violet', items })
}
function onQuestionMenu(e, b) {
  if (!b) return
  const ed = editableTargetAt(e.target)
  if (ed) { openInlineEditMenu(e, ed); return }
  const sel = selectedTextAt(e.target)
  const items = []
  if (sel && sel.trim()) {
    items.push({ group: '选中内容' })
    items.push({ label: '复制选中内容', icon: Copy, shortcut: 'Ctrl+C', action: () => copyText(sel, { message: '已复制选中内容' }) })
    items.push({ label: '用星月助手解释', desc: '讲解选中文字的原理与易错点', icon: Sparkles, action: () => askSelectionExplain(sel) })
    items.push({ sep: true })
  }
  items.push({ group: '本题操作 · 第 ' + (b.num || (practiceQIndex.value + 1)) + ' 题' })
  items.push({ label: '复制题干', desc: '复制当前题目的题干与选项文字', icon: Copy, action: () => copyText(b.text || blockFullText(b), { message: '已复制题干' }) })
  items.push({ label: answerVisible.value ? '隐藏参考答案' : '显示参考答案', icon: answerVisible.value ? EyeOff : Eye, action: () => toggleReveal(b) })
  items.push({ label: hasMistake(b) ? '已在错题本' : '收进错题本', desc: hasMistake(b) ? '本题已收录，可在错题本中查看' : '收录本题原图、答案与解析', icon: NotebookPen, checked: hasMistake(b), disabled: hasMistake(b), action: () => doAddMistake(b) })
  items.push({ label: hasNote(b) ? '重新整理本题' : '整理本题', desc: hasNote(b) ? '原地更新关联笔记，并同步答案/解析到刷题页' : '生成关联笔记，并把答案/解析同步到刷题页', icon: Sparkles, disabled: state.docTask.active, action: () => doOrganizeBlock(b) })
  items.push({ label: '让 AI 详解本题', desc: '在右侧打开详细讲解', icon: Sparkles, action: () => askAi(b) })
  items.push({ label: '编辑题目', desc: '修改题干、选项、答案或类型', icon: Edit3, action: () => openEdit(b) })
  if (hasNote(b)) items.push({ label: '打开关联笔记', desc: noteTitleOf(b), icon: ArrowUpRight, action: () => openNoteOf(b) })
  items.push({ sep: true })
  items.push({ group: '题目导航与草稿' })
  items.push({ label: '上一题', icon: ChevronLeft, disabled: practiceQIndex.value <= 0, action: () => gotoQuestionByIndex(practiceQIndex.value - 1) })
  items.push({ label: '下一题', desc: '前往下一道题', icon: ChevronRight, disabled: practiceQIndex.value >= questionBlocks.value.length - 1, action: () => gotoQuestionByIndex(practiceQIndex.value + 1) })
  items.push({ label: scratchOpen.value ? '收起草稿纸' : '打开草稿纸', desc: '在本题下方/悬浮窗中演算，按题自动保存', icon: Pencil, checked: scratchOpen.value, action: () => toggleScratch() })
  if (isPdf.value) items.push({ label: '查看原文位置', desc: '跳到 PDF 第 ' + b.page + ' 页并高亮', icon: FileText, action: () => locateBlock(b) })
  items.push(...openDataViewSwitch())
  openContextMenu(e, {
    title: '第 ' + (b.num || (practiceQIndex.value + 1)) + ' 题 · 刷题操作',
    subtitle: (doc.value ? (doc.value.title || doc.value.filename || '资料') : '') + (progressOf(b) ? ' · ' + gradeToLabel(progressOf(b).grade) : ' · 未作答'),
    icon: ListChecks, tone: 'violet', width: 308, items
  })
}
function onBlockMenu(e, b) {
  if (!b) return
  const ed = editableTargetAt(e.target)
  if (ed) { openInlineEditMenu(e, ed); return }
  const items = [
    { group: '内容块操作' },
    { label: '编辑内容块', desc: '修改后标记为手动编辑并受保护', icon: Edit3, action: () => openEdit(b) },
    { label: '复制内容块', desc: '复制标题、题干/正文与选项', icon: Copy, action: () => copyText(blockFullText(b), { message: '已复制内容块' }) },
    { label: '用 AI 详解', desc: '在右侧打开详细讲解', icon: Sparkles, action: () => askAi(b) }
  ]
  if (isPdf.value) items.push({ label: '定位到原文', desc: '跳到 PDF 第 ' + b.page + ' 页并高亮', icon: ArrowUpRight, action: () => locateBlock(b) })
  if (b.type === 'question') {
    items.push({ label: '去刷题模式做这题', desc: '切换刷题并定位到本题', icon: ListChecks, action: () => { mode.value = 'practice'; selectedId.value = b.id; syncAnswerFromProgress() } })
    if (!hasMistake(b)) items.push({ label: '收进错题本', icon: NotebookPen, action: () => doAddMistake(b) })
  }
  items.push({ sep: true })
  items.push({ group: '整理与笔记' })
  if (hasNote(b)) items.push({ label: '打开关联笔记', desc: noteTitleOf(b), icon: ArrowUpRight, action: () => openNoteOf(b) })
  else items.push({ label: b.manualEdit ? '仍然整理这块' : '整理这块', desc: b.manualEdit ? '手动改过的内容，确认后交给 AI 整理' : '生成关联笔记并写入整理结果', icon: Sparkles, disabled: state.docTask.active, action: () => doOrganizeSingle(b, !!b.manualEdit) })
  if (b.manualEdit) items.push({ label: '恢复自动整理', desc: '取消手动保护，下次增量整理会处理这块', icon: RotateCcw, action: () => resetDocBlockManual(doc.value.id, b.id) })
  items.push(...openDataViewSwitch())
  openContextMenu(e, {
    title: b.title || (b.type === 'question' ? '第' + (b.num || '?') + '题' : '知识点'),
    subtitle: (b.type === 'question' ? '题目' : '知识点') + (isPdf.value ? ' · 第 ' + b.page + ' 页' : '') + (b.manualEdit ? ' · 手动保护' : '') + (hasNote(b) ? ' · 已整理' : ' · 待整理'),
    icon: b.type === 'question' ? ListChecks : BookOpen, tone: b.type === 'question' ? 'violet' : 'mint', width: 306, items
  })
}
function onScratchMenu(e) {
  if (!practiceBlock.value) return
  const z = Math.round((scratchZoom.value || 1) * 100)
  const items = [
    { group: '草稿工具' },
    { label: '画笔', desc: '书写与推导，当前粗细 ' + scratchPenWidth.value, icon: Pencil, checked: scratchTool.value === 'pen', action: () => { scratchTool.value = 'pen' } },
    { label: '橡皮', desc: '擦除笔迹，当前大小 ' + scratchEraserWidth.value, icon: Eraser, checked: scratchTool.value === 'eraser', action: () => { scratchTool.value = 'eraser' } },
    { label: '移动画布', desc: '拖动画布查看不同区域', icon: Hand, checked: scratchTool.value === 'hand', action: () => { scratchTool.value = 'hand' } },
    { sep: true },
    { group: '笔刷与橡皮粗细' },
    { label: '画笔加粗', desc: '当前 ' + scratchPenWidth.value + '（最大 10）', icon: Pencil, disabled: scratchPenWidth.value >= 10, action: () => { scratchPenWidth.value = Math.min(10, scratchPenWidth.value + 1) } },
    { label: '画笔变细', desc: '当前 ' + scratchPenWidth.value + '（最小 1）', icon: Pencil, disabled: scratchPenWidth.value <= 1, action: () => { scratchPenWidth.value = Math.max(1, scratchPenWidth.value - 1) } },
    { label: '橡皮增大', desc: '当前 ' + scratchEraserWidth.value + '（最大 64）', icon: Eraser, disabled: scratchEraserWidth.value >= 64, action: () => { scratchEraserWidth.value = Math.min(64, scratchEraserWidth.value + 4) } },
    { label: '橡皮减小', desc: '当前 ' + scratchEraserWidth.value + '（最小 8）', icon: Eraser, disabled: scratchEraserWidth.value <= 8, action: () => { scratchEraserWidth.value = Math.max(8, scratchEraserWidth.value - 4) } },
    { sep: true },
    { group: '撤销与视图 · 缩放 ' + z + '%' },
    { label: '撤销上一笔', icon: Undo2, disabled: !scratchStrokes.value.length, action: () => scratchUndo() },
    { label: '清空全部笔迹', desc: '清空当前题目的草稿内容', icon: Trash2, danger: true, disabled: !scratchStrokes.value.length, action: () => scratchClear() },
    { label: '缩小画布', icon: ZoomOut, action: () => scratchSetZoom((scratchZoom.value || 1) - 0.1) },
    { label: '放大画布', desc: '只缩放画布，不改变原有字迹大小', icon: ZoomIn, action: () => scratchSetZoom((scratchZoom.value || 1) + 0.1) },
    { label: '重置为 100% 并回到左上角', icon: RotateCcw, action: () => scratchResetView() },
    { sep: true },
    { group: '草稿纸位置' }
  ]
  if (scratchDocked.value) items.push({ label: '拖出为悬浮草稿板', desc: '可自由拖动、缩放大小，并按题记忆位置', icon: MoveDiagonal2, action: () => undockScratch() })
  else {
    items.push({ label: '吸附回题目下方', desc: '停靠在当前题目卡片下方随页面滚动', icon: GripVertical, action: () => dockScratch() })
    items.push({ label: '回到右下角默认位置', desc: '重置悬浮草稿板的位置与大小', icon: MoveDiagonal2, action: () => resetScratchPos() })
  }
  items.push({ label: '收起草稿纸', desc: '笔迹已按题目自动保存，下次打开会恢复', icon: X, action: () => closeScratch() })
  openContextMenu(e, {
    title: '草稿纸 · 第 ' + (practiceBlock.value.num || (practiceQIndex.value + 1)) + ' 题',
    subtitle: scratchDocked.value ? '已吸附在题目下方 · 缩放 ' + z + '%' : '悬浮草稿板 · 可拖动/缩放 · 缩放 ' + z + '%',
    icon: Pencil, tone: 'amber', width: 306, items
  })
}

// ---------- 内容块编辑 ----------
const editPhotoInput = ref(null)
const editSaving = ref(false)
const photoBusy = ref(false)
const editImage = computed(() => editing.value?.photoRel || editingBlock.value?.imageRel || '')
function previewPhoto(rel, title = '题目照片') {
  if (rel) openImagePreview({ title, images: [{ rel, caption: title }] })
}
async function attachPhoto(file) {
  const draft = editing.value
  if (!file || !draft || photoBusy.value) return
  photoBusy.value = true
  try {
    const rel = await savePhoto(file)
    if (editing.value === draft) { draft.photoRel = rel; draft.ocrText = '' }
  } catch (e) { toast(e.message || '插入照片失败', 'error') }
  finally { photoBusy.value = false }
}
function pickPhoto(event) {
  const file = event.target.files?.[0]
  event.target.value = ''
  attachPhoto(file)
}
function pastePhoto(event) {
  const file = Array.from(event.clipboardData?.files || []).find(f => f.type.startsWith('image/'))
  if (file) { event.preventDefault(); event.stopPropagation(); attachPhoto(file) }
}
function dropPhoto(event) {
  const file = Array.from(event.dataTransfer?.files || []).find(f => f.type.startsWith('image/'))
  if (file) { event.preventDefault(); attachPhoto(file) }
}
async function recognizePhoto() {
  const draft = editing.value
  if (!draft || photoBusy.value) return
  photoBusy.value = true
  try {
    const rel = editImage.value || await ensureBlockImage(doc.value, editingBlock.value)
    if (!rel) throw new Error('没有可识别的题图，请先插入照片')
    // 与 store.js / StudyCardView / docParser 口径一致：先标准识别，结果为空时以 forceEnhance 增强重试一次；
    // 仅保留 forceEnhance，不引入 forceExternal/forceFormula（全局策略由宿主统一约束）。
    let result = '', lastInfo = ''
    for (const attempt of [{ rel }, { rel, forceEnhance: true }]) {
      let res = null
      try { res = await call('ocrAsset', attempt, 120000) } catch (e) { lastInfo = e && e.message || ''; continue }
      if (editing.value !== draft) return
      lastInfo = (res && res.info) || lastInfo
      result = cleanOcrText(res && res.text || '')
      if (result) break
    }
    if (!result) throw new Error(lastInfo || '没有识别到文字，请尝试更清晰的图片')
    draft.ocrText = result
  } catch (e) { toast(e.message || '未能识别照片', 'error') }
  finally { photoBusy.value = false }
}
async function askPhoto() {
  const d = doc.value
  try { await askAboutQuestion(pageText.value, currentPageMeta.value?.ocrRel, '照片', () => doc.value === d) }
  catch (e) { toast(e.message, 'error') }
}
async function askBlock(block, draft = null) {
  const d = doc.value
  if (!d || !block) return
  try {
    const text = draft ? [draft.text, draft.optionsText].filter(Boolean).join('\n') : blockFullText({ ...block, answer: '', analysis: '' })
    const rel = (draft || block).photoRel || await ensureBlockImage(d, block)
    const stillCurrent = () => doc.value === d && (draft ? editing.value === draft : practiceBlock.value === block)
    await askAboutQuestion(text, rel, draft ? '题目编辑' : '刷题', stillCurrent)
  } catch (e) { toast(e.message || '打开 AI 提问失败', 'error') }
}
function openEdit(b) {
  if (!b) return
  const manualDocSubj = doc.value && doc.value.subject && doc.value.subjectManual !== false ? doc.value.subject : ''
  editing.value = {
    id: b.id, type: b.type || 'question', title: b.title || '', text: b.text || '', photoRel: b.photoRel || '', ocrText: '',
    subject: manualDocSubj || b.subject || '', chapter: b.chapter || '',
    optionsText: (b.options || []).map(o => `${o.key}. ${o.text}`).join('\n'),
    answer: b.answer || '', analysis: b.analysis || ''
  }
}
function parseOptionsText(txt) {
  const out = []
  String(txt || '').split(/\n+/).forEach(line => {
    const m = /^\s*([A-H])\s*[.．、:：)）]\s*(.*)$/.exec(line)
    if (m) out.push({ key: m[1], text: m[2].trim() })
  })
  return out
}
async function saveEdit() {
  const e = editing.value
  if (!e || !doc.value) return
  const text = String(e.text || '').trim() || (e.photoRel ? '请结合附图作答' : '')
  if (!text) { toast('正文不能为空', 'info'); return }
  const opts = e.type === 'question' ? parseOptionsText(e.optionsText) : []
  // V11.3.6：手动编辑保留原卷选项裁图（未改动占位文本“见原卷选项图”时继续用清晰原图）
  if (e.type === 'question' && doc.value) {
    const oldBlock = (doc.value.blocks || []).find(b => b && b.id === e.id)
    const oldOpts = (oldBlock && oldBlock.options) || []
    for (const o of opts) {
      const prev = oldOpts.find(p => p && String(p.key).toUpperCase() === String(o.key).toUpperCase())
      if (prev && prev.imgRel && (!o.text || o.text === '见原卷选项图')) {
        o.imgRel = prev.imgRel
        o.fromCrop = true
        o.text = prev.text || '见原卷选项图'
      }
    }
  }
  const patch = {
    photoRel: e.photoRel || '',
    type: e.type === 'knowledge' ? 'knowledge' : 'question',
    title: String(e.title || '').trim() || (e.type === 'knowledge' ? '知识点' : '第' + ((editingBlock.value && editingBlock.value.num) || '?') + '题'),
    text, options: opts, answer: e.type === 'question' ? String(e.answer || '').trim() : '', analysis: e.type === 'question' ? String(e.analysis || '').trim() : '',
    subject: String(e.subject || '').trim(), chapter: String(e.chapter || '').trim()
  }
  if (editSaving.value || photoBusy.value) return
  editSaving.value = true
  let saved = false
  try { saved = await patchDocBlock(doc.value.id, e.id, patch, true, true) }
  finally { editSaving.value = false }
  if (!saved) { toast('尚未写入磁盘。请检查存储空间及数据目录权限后重试。', 'error'); return }
  if (editing.value !== e) return
  editing.value = null
  toast('已保存修改，并标记为「手动改过」；后续批量 AI 整理不会再改动它', 'success')
}
function resetFromEditor() {
  if (!doc.value || !editing.value) return
  resetDocBlockManual(doc.value.id, editing.value.id)
  editing.value = null
}
async function copyCurrentPageText() {
  const txt = pageText.value || ''
  if (!txt) { toast('本页没有可复制的文字', 'info'); return }
  // WebView2 权限策略会拒绝浏览器剪贴板写入，优先走宿主 copyText，失败再回退浏览器 API
  let ok = false
  try { const r = await call('copyText', { text: txt }, 10000); ok = r ? r.ok !== false : true } catch (e) {}
  if (!ok) { try { await navigator.clipboard.writeText(txt); ok = true } catch (e) {} }
  toast(ok ? '已复制本页文字' : '复制失败，可手动选择页面文字复制', ok ? 'success' : 'error')
}

// ---------- 刷题草稿纸：Canvas 笔迹（按资料 + 题目分别保存在本机） ----------
function scratchKey() {
  return (doc.value && practiceBlock.value) ? `studymoon_doc_scratch_v1:${doc.value.id}:${practiceBlock.value.id}` : ''
}
function scratchParseStrokeList(arr) {
  if (!Array.isArray(arr)) return []
  return arr.filter(st => st && Array.isArray(st.points) && st.points.length).map(st => ({
    color: st.color || '#c4b2ff',
    width: Math.max(1, Number(st.width) || 4),
    erase: !!st.erase,
    points: st.points.map(p => ({ x: Number(p.x) || 0, y: Number(p.y) || 0 }))
  }))
}
function scratchLoad() {
  const key = scratchKey()
  let parsed = null
  if (key) {
    try {
      const raw = localStorage.getItem(key)
      parsed = raw ? JSON.parse(raw) : null
    } catch (e) { parsed = null }
  }
  let list = []
  let view = { zoom: 1, x: 0, y: 0 }
  let migrated = false
  if (Array.isArray(parsed)) {
    // 旧版 V11.0.7 及以前：按 860×420 逻辑坐标保存；迁移为固定屏幕坐标，避免放大草稿板时笔迹一起被拉大
    migrated = true
    list = scratchParseStrokeList(parsed).map(st => ({
      ...st,
      width: Math.max(1, st.width * SCRATCH_LEGACY_SCALE),
      points: st.points.map(p => ({ x: p.x * SCRATCH_LEGACY_SCALE, y: p.y * SCRATCH_LEGACY_SCALE }))
    }))
  } else if (parsed && parsed.v === 2 && Array.isArray(parsed.strokes)) {
    list = scratchParseStrokeList(parsed.strokes)
    const v = parsed.view && typeof parsed.view === 'object' ? parsed.view : {}
    view = {
      zoom: scratchClampZoom(v.zoom),
      x: Number.isFinite(Number(v.x)) ? Number(v.x) : 0,
      y: Number.isFinite(Number(v.y)) ? Number(v.y) : 0
    }
  }
  scratchStrokes.value = list
  scratchZoom.value = view.zoom
  scratchPan.value = { x: view.x, y: view.y }
  scratchDraw = null
  scratchPanState = null
  scratchPanning.value = false
  if (migrated && key) {
    try { localStorage.setItem(key, JSON.stringify({ v: 2, strokes: list, view })) } catch (e) {}
  }
}
function scratchSave() {
  const key = scratchKey()
  if (!key) return
  if (scratchViewSaveTimer) { clearTimeout(scratchViewSaveTimer); scratchViewSaveTimer = null }
  try {
    localStorage.setItem(key, JSON.stringify({
      v: 2,
      strokes: scratchStrokes.value,
      view: { zoom: scratchZoom.value, x: scratchPan.value.x, y: scratchPan.value.y }
    }))
  } catch (e) {}
}
function scratchSaveViewSoon() {
  if (scratchViewSaveTimer) clearTimeout(scratchViewSaveTimer)
  scratchViewSaveTimer = setTimeout(() => { scratchViewSaveTimer = null; scratchSave() }, 140)
}
function scratchDpr() {
  return Math.min(2, Math.max(1, window.devicePixelRatio || 1))
}
function scratchApplyWorldTransform(ctx) {
  const dpr = scratchDpr()
  const z = scratchZoom.value || 1
  const pan = scratchPan.value
  ctx.setTransform(dpr * z, 0, 0, dpr * z, -pan.x * z * dpr, -pan.y * z * dpr)
}
function scratchCtx() {
  const c = scratchCanvasEl.value
  if (!c) return null
  return c.getContext('2d')
}
function scratchDot(ctx, st, p) {
  if (!ctx) return
  scratchApplyWorldTransform(ctx)
  ctx.save()
  ctx.globalCompositeOperation = st.erase ? 'destination-out' : 'source-over'
  ctx.fillStyle = st.color || '#c4b2ff'
  ctx.beginPath()
  ctx.arc(p.x, p.y, Math.max(1, Number(st.width) || 4) / 2, 0, Math.PI * 2)
  ctx.fill()
  ctx.restore()
}
function scratchSegment(ctx, st, a, b) {
  if (!ctx) return
  scratchApplyWorldTransform(ctx)
  ctx.save()
  ctx.globalCompositeOperation = st.erase ? 'destination-out' : 'source-over'
  ctx.strokeStyle = st.color || '#c4b2ff'
  ctx.lineWidth = Math.max(1, Number(st.width) || 4)
  ctx.lineCap = 'round'
  ctx.lineJoin = 'round'
  ctx.beginPath()
  ctx.moveTo(a.x, a.y)
  ctx.lineTo(b.x, b.y)
  ctx.stroke()
  ctx.restore()
}
function scratchRedraw() {
  const c = scratchCanvasEl.value
  if (!c) return
  const cssW = Math.max(1, c.clientWidth), cssH = Math.max(1, c.clientHeight)
  const dpr = scratchDpr()
  const pw = Math.round(cssW * dpr), ph = Math.round(cssH * dpr)
  if (c.width !== pw) c.width = pw
  if (c.height !== ph) c.height = ph
  const ctx = c.getContext('2d')
  if (!ctx) return
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
  ctx.clearRect(0, 0, cssW, cssH)
  for (const st of scratchStrokes.value) {
    if (!st || !Array.isArray(st.points) || !st.points.length) continue
    if (st.points.length === 1) { scratchDot(ctx, st, st.points[0]); continue }
    for (let i = 1; i < st.points.length; i++) scratchSegment(ctx, st, st.points[i - 1], st.points[i])
  }
}
function setupScratchCanvas() {
  if (!scratchCanvasEl.value) return
  scratchLoad()
  nextTick(scratchRedraw)
  scratchRedraw()
}
function scratchSetZoom(next, anchor = null) {
  const z1 = scratchZoom.value || 1
  const z2 = scratchClampZoom(next)
  if (Math.abs(z2 - z1) < 0.0001) return
  const c = scratchCanvasEl.value
  const aw = anchor && Number.isFinite(anchor.x) ? anchor.x : (c ? c.clientWidth / 2 : 300)
  const ah = anchor && Number.isFinite(anchor.y) ? anchor.y : (c ? c.clientHeight / 2 : 200)
  const wx = scratchPan.value.x + aw / z1
  const wy = scratchPan.value.y + ah / z1
  scratchZoom.value = z2
  scratchPan.value = { x: wx - aw / z2, y: wy - ah / z2 }
  scratchRedraw()
  scratchSave()
}
function scratchResetView() {
  scratchZoom.value = 1
  scratchPan.value = { x: 0, y: 0 }
  scratchRedraw()
  scratchSave()
}
function scratchWheel(ev) {
  const c = scratchCanvasEl.value
  if (!c) return
  if (ev.ctrlKey || ev.metaKey) {
    ev.preventDefault()
    const r = c.getBoundingClientRect()
    const factor = ev.deltaY < 0 ? 1.1 : 1 / 1.1
    scratchSetZoom(scratchZoom.value * factor, { x: ev.clientX - r.left - c.clientLeft, y: ev.clientY - r.top - c.clientTop })
    return
  }
  const moved = Math.abs(scratchPan.value.x) > 0.5 || Math.abs(scratchPan.value.y) > 0.5
  if (scratchZoom.value > 1.001 || moved) {
    ev.preventDefault()
    const z = scratchZoom.value || 1
    scratchPan.value = {
      x: scratchPan.value.x + (ev.deltaX || 0) / z,
      y: scratchPan.value.y + (ev.deltaY || 0) / z
    }
    scratchRedraw()
    scratchSaveViewSoon()
  }
}
function scratchUiSave() {
  try {
    localStorage.setItem(SCRATCH_UI_KEY, JSON.stringify({
      x: Number.isFinite(scratchPos.value.x) ? scratchPos.value.x : null,
      y: Number.isFinite(scratchPos.value.y) ? scratchPos.value.y : null,
      w: Math.round(Number(scratchSize.value.w) || SCRATCH_DEFAULT_W),
      h: Math.round(Number(scratchSize.value.h) || SCRATCH_DEFAULT_H),
      open: !!scratchOpen.value,
      docked: !!scratchDocked.value,
      penWidth: Math.round(scratchClampNum(scratchPenWidth.value, 1, 10, 4)),
      eraserWidth: Math.round(scratchClampNum(scratchEraserWidth.value, 8, 64, 24))
    }))
  } catch (e) {}
}
function scratchClampPos(x, y, panelW, panelH) {
  const pane = practicePaneEl.value
  if (!pane) return { x: Math.round(x), y: Math.round(y) }
  const pad = 8
  const maxX = Math.max(pad, pane.clientWidth - panelW - pad)
  const maxY = Math.max(pad, pane.clientHeight - panelH - pad)
  return {
    x: Math.round(Math.max(pad, Math.min(maxX, x))),
    y: Math.round(Math.max(pad, Math.min(maxY, y)))
  }
}
function fitScratchPos(toDefault = false) {
  if (scratchDocked.value) return
  const pane = practicePaneEl.value
  if (!pane || !pane.clientWidth || !pane.clientHeight) return
  const availW = Math.max(240, pane.clientWidth - 16)
  const availH = Math.max(220, pane.clientHeight - 16)
  const minW = Math.min(SCRATCH_MIN_W, availW)
  const minH = Math.min(SCRATCH_MIN_H, availH)
  const curW = Number.isFinite(Number(scratchSize.value.w)) ? Number(scratchSize.value.w) : SCRATCH_DEFAULT_W
  const curH = Number.isFinite(Number(scratchSize.value.h)) ? Number(scratchSize.value.h) : SCRATCH_DEFAULT_H
  const w = Math.round(Math.min(availW, Math.max(minW, curW)))
  const h = Math.round(Math.min(availH, Math.max(minH, curH)))
  if (w !== scratchSize.value.w || h !== scratchSize.value.h) scratchSize.value = { w, h }
  let x = scratchPos.value.x
  let y = scratchPos.value.y
  if (toDefault || !Number.isFinite(x) || !Number.isFinite(y)) {
    x = pane.clientWidth - w - 18
    y = pane.clientHeight - h - 18
  }
  scratchPos.value = scratchClampPos(x, y, w, h)
}
function resetScratchPos() {
  fitScratchPos(true)
  scratchUiSave()
}
function scratchStopPointerOps() {
  scratchDragState = null
  scratchDockDragState = null
  scratchDragging.value = false
  scratchDockReady.value = false
  scratchDockRect.value = null
  scratchResizeState = null
  scratchResizing.value = false
  scratchPanState = null
  scratchPanning.value = false
  window.removeEventListener('pointermove', scratchDragMove, true)
  window.removeEventListener('pointerup', scratchDragEnd, true)
  window.removeEventListener('pointercancel', scratchDragEnd, true)
  window.removeEventListener('pointermove', scratchDockDragMove, true)
  window.removeEventListener('pointerup', scratchDockDragEnd, true)
  window.removeEventListener('pointercancel', scratchDockDragEnd, true)
  window.removeEventListener('pointermove', scratchResizeMove, true)
  window.removeEventListener('pointerup', scratchResizeEnd, true)
  window.removeEventListener('pointercancel', scratchResizeEnd, true)
}
function computeScratchDockSlot() {
  const pane = practicePaneEl.value
  const card = pane ? pane.querySelector('.q-card') : null
  if (!pane || !card) return null
  const paneRect = pane.getBoundingClientRect()
  const cardRect = card.getBoundingClientRect()
  const cardLeft = Math.max(8, cardRect.left - paneRect.left)
  const cardRight = Math.min(pane.clientWidth - 8, cardRect.right - paneRect.left)
  const cardW = Math.max(240, cardRight - cardLeft)
  const slotW = Math.min(880, cardW)
  const slotX = Math.max(8, Math.min(pane.clientWidth - slotW - 8, cardLeft + (cardW - slotW) / 2))
  const slotH = 120
  let slotY = cardRect.bottom - paneRect.top + 14
  const maxY = pane.clientHeight - slotH - 8
  if (slotY > maxY) slotY = Math.max(8, maxY)
  if (slotY < 8) slotY = 8
  return { x: Math.round(slotX), y: Math.round(slotY), w: Math.round(slotW), h: slotH }
}
function updateScratchDockReady(ev) {
  const slot = scratchDockRect.value
  const pane = practicePaneEl.value
  if (!slot || !pane) { scratchDockReady.value = false; return }
  const paneRect = pane.getBoundingClientRect()
  const px = ev.clientX - paneRect.left
  const py = ev.clientY - paneRect.top
  const padX = 28
  const padY = 46
  scratchDockReady.value = px >= slot.x - padX && px <= slot.x + slot.w + padX && py >= slot.y - padY && py <= slot.y + slot.h + 28
}
function dockScratch() {
  if (scratchDocked.value) return
  scratchStopPointerOps()
  scratchDocked.value = true
  scratchUiSave()
  nextTick(() => {
    setupScratchCanvas()
    requestAnimationFrame(() => {
      try { scratchPanelEl.value?.scrollIntoView({ block: 'nearest', behavior: 'smooth' }) } catch (e) {}
    })
  })
}
function undockScratch() {
  if (!scratchDocked.value) return
  scratchStopPointerOps()
  scratchDocked.value = false
  nextTick(() => {
    fitScratchPos(false)
    setupScratchCanvas()
    scratchUiSave()
  })
}
function scratchDragMove(ev) {
  if (!scratchDragState) return
  if (scratchDragState.pointerId != null && ev.pointerId !== scratchDragState.pointerId) return
  const pane = practicePaneEl.value
  if (!pane) return
  ev.preventDefault()
  const paneRect = pane.getBoundingClientRect()
  scratchPos.value = scratchClampPos(
    ev.clientX - paneRect.left - scratchDragState.dx,
    ev.clientY - paneRect.top - scratchDragState.dy,
    scratchDragState.panelW,
    scratchDragState.panelH
  )
  updateScratchDockReady(ev)
}
function scratchDragEnd(ev) {
  if (!scratchDragState) return
  if (ev && ev.pointerId != null && scratchDragState.pointerId != null && ev.pointerId !== scratchDragState.pointerId) return
  const shouldDock = !!scratchDockReady.value && (!ev || ev.type !== 'pointercancel')
  scratchDragState = null
  scratchDragging.value = false
  scratchDockReady.value = false
  scratchDockRect.value = null
  window.removeEventListener('pointermove', scratchDragMove, true)
  window.removeEventListener('pointerup', scratchDragEnd, true)
  window.removeEventListener('pointercancel', scratchDragEnd, true)
  if (shouldDock) {
    dockScratch()
  } else {
    scratchUiSave()
  }
}
function scratchDragStart(ev) {
  if (scratchDocked.value) return
  if (ev.pointerType === 'mouse' && ev.button !== 0) return
  const pane = practicePaneEl.value
  const el = scratchPanelEl.value
  if (!pane || !el) return
  ev.preventDefault()
  const paneRect = pane.getBoundingClientRect()
  const panelRect = el.getBoundingClientRect()
  scratchDragState = {
    pointerId: ev.pointerId,
    dx: ev.clientX - panelRect.left,
    dy: ev.clientY - panelRect.top,
    panelW: scratchSize.value.w,
    panelH: scratchSize.value.h
  }
  scratchDockRect.value = computeScratchDockSlot()
  scratchDockReady.value = false
  scratchDragging.value = true
  try { ev.currentTarget.setPointerCapture(ev.pointerId) } catch (e) {}
  window.addEventListener('pointermove', scratchDragMove, { passive: false, capture: true })
  window.addEventListener('pointerup', scratchDragEnd, true)
  window.addEventListener('pointercancel', scratchDragEnd, true)
  scratchUiSave()
}
function scratchDockDragStart(ev) {
  if (!scratchDocked.value) return
  if (ev.pointerType === 'mouse' && ev.button !== 0) return
  const pane = practicePaneEl.value
  const el = scratchPanelEl.value
  if (!pane || !el) return
  const panelRect = el.getBoundingClientRect()
  scratchDockDragState = {
    pointerId: ev.pointerId,
    startX: ev.clientX,
    startY: ev.clientY,
    panelLeft: panelRect.left,
    panelTop: panelRect.top
  }
  try { ev.currentTarget.setPointerCapture(ev.pointerId) } catch (e) {}
  window.addEventListener('pointermove', scratchDockDragMove, { passive: false, capture: true })
  window.addEventListener('pointerup', scratchDockDragEnd, true)
  window.addEventListener('pointercancel', scratchDockDragEnd, true)
}
function scratchDockDragEnd(ev) {
  if (!scratchDockDragState) return
  if (ev && ev.pointerId != null && scratchDockDragState.pointerId != null && ev.pointerId !== scratchDockDragState.pointerId) return
  scratchDockDragState = null
  window.removeEventListener('pointermove', scratchDockDragMove, true)
  window.removeEventListener('pointerup', scratchDockDragEnd, true)
  window.removeEventListener('pointercancel', scratchDockDragEnd, true)
}
function scratchDockDragMove(ev) {
  if (!scratchDockDragState) return
  const state = scratchDockDragState
  if (state.pointerId != null && ev.pointerId !== state.pointerId) return
  if (Math.hypot(ev.clientX - state.startX, ev.clientY - state.startY) < 8) return
  const pane = practicePaneEl.value
  if (!pane) return
  ev.preventDefault()
  scratchDockDragEnd(ev)
  const paneRect = pane.getBoundingClientRect()
  const w = Number(scratchSize.value.w) || SCRATCH_DEFAULT_W
  const h = Number(scratchSize.value.h) || SCRATCH_DEFAULT_H
  const startPos = scratchClampPos(state.panelLeft - paneRect.left, state.panelTop - paneRect.top, w, h)
  scratchDocked.value = false
  scratchStopPointerOps()
  scratchPos.value = startPos
  scratchDragState = {
    pointerId: ev.pointerId,
    dx: Math.max(12, Math.min(w - 12, ev.clientX - state.panelLeft)),
    dy: Math.max(10, Math.min(40, ev.clientY - state.panelTop)),
    panelW: w,
    panelH: h
  }
  scratchDockRect.value = computeScratchDockSlot()
  scratchDockReady.value = false
  scratchDragging.value = true
  window.addEventListener('pointermove', scratchDragMove, { passive: false, capture: true })
  window.addEventListener('pointerup', scratchDragEnd, true)
  window.addEventListener('pointercancel', scratchDragEnd, true)
  nextTick(() => setupScratchCanvas())
  scratchDragMove(ev)
}
function scratchResizeMove(ev) {
  if (!scratchResizeState) return
  if (scratchResizeState.pointerId != null && ev.pointerId !== scratchResizeState.pointerId) return
  const pane = practicePaneEl.value
  if (!pane) return
  ev.preventDefault()
  const availW = Math.max(240, pane.clientWidth - 16)
  const availH = Math.max(220, pane.clientHeight - 16)
  const minW = Math.min(SCRATCH_MIN_W, availW)
  const minH = Math.min(SCRATCH_MIN_H, availH)
  const w = Math.round(Math.max(minW, Math.min(availW, scratchResizeState.startW + ev.clientX - scratchResizeState.startX)))
  const h = Math.round(Math.max(minH, Math.min(availH, scratchResizeState.startH + ev.clientY - scratchResizeState.startY)))
  scratchSize.value = { w, h }
  // 悬浮在右下角附近时，向右/向下放大不再被面板边界卡住：自动把左/上边向外让位
  let nx = scratchPos.value.x
  let ny = scratchPos.value.y
  if (nx + w > pane.clientWidth - 8) nx = pane.clientWidth - w - 8
  if (ny + h > pane.clientHeight - 8) ny = pane.clientHeight - h - 8
  const oldX = Number(scratchPos.value.x) || 0
  const oldY = Number(scratchPos.value.y) || 0
  const nextPos = scratchClampPos(nx, ny, w, h)
  // V11.0.8：面板因边界让位而移动时，用平移偏移补偿，保证已有笔迹在屏幕上的位置不变。
  const shiftX = oldX - nextPos.x
  const shiftY = oldY - nextPos.y
  if (shiftX || shiftY) {
    const z = scratchZoom.value || 1
    scratchPan.value = {
      x: scratchPan.value.x - shiftX / z,
      y: scratchPan.value.y - shiftY / z
    }
    scratchSaveViewSoon()
  }
  scratchPos.value = nextPos
  scratchRedraw()
}
function scratchResizeEnd(ev) {
  if (!scratchResizeState) return
  if (ev && ev.pointerId != null && scratchResizeState.pointerId != null && ev.pointerId !== scratchResizeState.pointerId) return
  scratchResizeState = null
  scratchResizing.value = false
  window.removeEventListener('pointermove', scratchResizeMove, true)
  window.removeEventListener('pointerup', scratchResizeEnd, true)
  window.removeEventListener('pointercancel', scratchResizeEnd, true)
  scratchUiSave()
}
function scratchResizeStart(ev) {
  if (scratchDocked.value) return
  if (ev.pointerType === 'mouse' && ev.button !== 0) return
  ev.preventDefault()
  scratchResizeState = {
    pointerId: ev.pointerId,
    startX: ev.clientX,
    startY: ev.clientY,
    startW: scratchSize.value.w,
    startH: scratchSize.value.h
  }
  scratchResizing.value = true
  try { ev.currentTarget.setPointerCapture(ev.pointerId) } catch (e) {}
  window.addEventListener('pointermove', scratchResizeMove, { passive: false, capture: true })
  window.addEventListener('pointerup', scratchResizeEnd, true)
  window.addEventListener('pointercancel', scratchResizeEnd, true)
  scratchUiSave()
}
function closeScratch() {
  scratchOpen.value = false
  scratchDraw = null
  scratchSave()
  scratchUiSave()
}
function toggleScratch() {
  if (!practiceBlock.value) return
  if (scratchOpen.value) { closeScratch(); return }
  scratchOpen.value = true
  nextTick(() => {
    fitScratchPos(false)
    setupScratchCanvas()
    scratchUiSave()
  })
}
function onScratchWindowResize() {
  if (!scratchOpen.value || scratchDocked.value) return
  clearTimeout(scratchResizeTimer)
  scratchResizeTimer = setTimeout(() => { if (scratchOpen.value && !scratchDocked.value) { fitScratchPos(false); nextTick(scratchRedraw) } }, 60)
}
function pickScratchColor(c) {
  scratchColor.value = c
  scratchTool.value = 'pen'
}
function scratchPoint(ev) {
  const c = scratchCanvasEl.value
  if (!c) return { x: 0, y: 0 }
  const r = c.getBoundingClientRect()
  const z = scratchZoom.value || 1
  return {
    x: scratchPan.value.x + (ev.clientX - r.left - c.clientLeft) / z,
    y: scratchPan.value.y + (ev.clientY - r.top - c.clientTop) / z
  }
}
function scratchDown(ev) {
  const c = scratchCanvasEl.value
  if (!practiceBlock.value || !c) return
  const wantPan = scratchTool.value === 'hand' || (ev.pointerType === 'mouse' && ev.button === 1)
  if (wantPan) {
    if (ev.pointerType === 'mouse' && ev.button !== 0 && ev.button !== 1) return
    ev.preventDefault()
    try { c.setPointerCapture(ev.pointerId) } catch (e) {}
    scratchPanState = { pointerId: ev.pointerId, startX: ev.clientX, startY: ev.clientY, panX: scratchPan.value.x, panY: scratchPan.value.y }
    scratchPanning.value = true
    return
  }
  if (ev.pointerType === 'mouse' && ev.button !== 0) return
  ev.preventDefault()
  try { c.setPointerCapture(ev.pointerId) } catch (e) {}
  const pt = scratchPoint(ev)
  const erase = scratchTool.value === 'eraser'
  const width = erase
    ? scratchClampNum(scratchEraserWidth.value, 8, 64, 24)
    : scratchClampNum(scratchPenWidth.value, 1, 10, 4)
  const st = {
    color: erase ? '#000000' : scratchColor.value,
    width,
    erase, points: [pt]
  }
  scratchStrokes.value.push(st)
  const ctx = scratchCtx()
  scratchDot(ctx, st, pt)
  scratchDraw = { stroke: st, last: pt, ctx }
}
function scratchMove(ev) {
  if (scratchPanState) {
    if (ev.pointerId !== scratchPanState.pointerId) return
    ev.preventDefault()
    const z = scratchZoom.value || 1
    scratchPan.value = {
      x: scratchPanState.panX - (ev.clientX - scratchPanState.startX) / z,
      y: scratchPanState.panY - (ev.clientY - scratchPanState.startY) / z
    }
    scratchRedraw()
    return
  }
  if (!scratchDraw) return
  ev.preventDefault()
  const pt = scratchPoint(ev)
  const last = scratchDraw.last
  const dx = pt.x - last.x, dy = pt.y - last.y
  if (dx * dx + dy * dy < 1.5) return
  scratchDraw.stroke.points.push(pt)
  scratchSegment(scratchDraw.ctx, scratchDraw.stroke, last, pt)
  scratchDraw.last = pt
}
function scratchUp(ev) {
  if (scratchPanState) {
    if (ev && ev.pointerId != null && ev.pointerId !== scratchPanState.pointerId) return
    try { if (scratchCanvasEl.value && ev && ev.pointerId != null) scratchCanvasEl.value.releasePointerCapture(ev.pointerId) } catch (e) {}
    scratchPanState = null
    scratchPanning.value = false
    scratchSave()
    return
  }
  if (!scratchDraw) return
  try { if (scratchCanvasEl.value && ev && ev.pointerId != null) scratchCanvasEl.value.releasePointerCapture(ev.pointerId) } catch (e) {}
  scratchDraw = null
  scratchSave()
}
function scratchUndo() {
  if (!scratchStrokes.value.length) return
  scratchStrokes.value = scratchStrokes.value.slice(0, -1)
  scratchSave()
  scratchRedraw()
}
function scratchClear() {
  if (!scratchStrokes.value.length) return
  scratchStrokes.value = []
  scratchDraw = null
  scratchSave()
  scratchRedraw()
}

// ---------- PDF 渲染 ----------
async function renderCurrentPage() {
  if (!doc.value || doc.value.kind !== 'pdf' || mode.value !== 'read' || doc.value.status !== 'parsed') return
  await nextTick()
  const canvas = canvasEl.value
  if (!canvas) return
  const my = ++renderSeq.v
  renderBusy.value = true; pdfError.value = ''
  try {
    await renderPdfPage(doc.value, readerPage.value, canvas, pdfZoom.value)
    if (my !== renderSeq.v) return
  } catch (e) {
    if (my === renderSeq.v) pdfError.value = '页面渲染失败：' + ((e && e.message) || e)
  } finally {
    if (my === renderSeq.v) renderBusy.value = false
  }
}

function applyDocFocus() {
  const f = state.docFocus
  if (!f || !doc.value) return
  const d = doc.value
  if (d.status === 'parsed' && !editing.value) {
    if (f.page) readerPage.value = Math.max(1, Math.min(pageCount.value, Number(f.page) || 1))
    let b = f.blockId ? blocks.value.find(x => x.id === f.blockId) : null
    if (!b && f.page) b = blocks.value.find(x => x.page === f.page)
    if (b) {
      selectedId.value = b.id
      if (isPdf.value && b.page) { readerPage.value = b.page; highlightRect.value = b.rect || null; highlightPage.value = b.page }
    }
    state.docFocus = null
    if (f.page || f.blockId) {
      if (b && mode.value === 'practice' && b.type === 'question') {
        if (currentPracticeId) practiceScrollMap[currentPracticeId] = 0
        practiceScrollMap[b.id] = 0
        scrollSnapshot.practice = 0
        currentPracticeId = b.id
      } else if (mode.value === 'read') {
        scrollSnapshot.read = 0
      }
    }
    nextTick(() => {
      renderCurrentPage()
      if (f.page || f.blockId) { applyActiveScroll(); queueDocViewSave() }
    })
  }
}

// ---------- V11.3.0 刷题键盘操作 ----------
function isTypingEl(t) {
  if (!t) return false
  const tag = String(t.tagName || '').toUpperCase()
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || t.isContentEditable === true || !!(t.closest && t.closest('[contenteditable="true"]'))
}
function isButtonLike(t) {
  if (!t || !t.closest) return false
  return !!t.closest('button, a, [role="button"], [role="link"], [role="menuitem"]')
}
function practiceOverlayOpen() {
  if (editing.value || document.querySelector('.moon-ask')) return true
  if (state.dialog && state.dialog.open) return true
  if (contextMenu.value && contextMenu.value.open) return true
  const m = state.modals || {}
  return !!(m.canvas || m.review || m.command || m.settings || m.formula || m.orbital || m.mistake || m.history || m.studyTab || state.onboarding.open || state.onboarding.tour || state.announcement.open || state.noteInk.active)
}
function onPracticeKeydown(e) {
  if (e.isComposing || e.defaultPrevented) return
  if (state.dialog && state.dialog.open) return
  if (e.key === 'Escape' && answerSheetOpen.value) {
    e.preventDefault(); e.stopImmediatePropagation(); answerSheetOpen.value = false
    return
  }
  if (mode.value !== 'practice' || !practiceBlock.value || !doc.value) return
  if (practiceOverlayOpen() || answerSheetOpen.value) return
  const t = e.target
  const typing = isTypingEl(t)
  const mod = e.ctrlKey || e.metaKey
  if (mod && e.key === 'Enter') {
    e.preventDefault()
    if (!submitting.value) doSubmit()
    return
  }
  if (mod || e.altKey) return
  if (typing) return
  const key = e.key || ''
  if (key === 'ArrowLeft') {
    e.preventDefault()
    if (practiceQIndex.value > 0) gotoQuestionByIndex(practiceQIndex.value - 1)
    return
  }
  if (key === 'ArrowRight') {
    e.preventDefault()
    if (practiceQIndex.value < questionBlocks.value.length - 1) gotoQuestionByIndex(practiceQIndex.value + 1)
    return
  }
  const onBtn = isButtonLike(t)
  if (onBtn && (key === 'Enter' || key === ' ' || e.code === 'Space')) return
  if (key === 'Enter') {
    e.preventDefault()
    if (!submitting.value) doSubmit()
    return
  }
  if (key === ' ' || e.code === 'Space' || key.toLowerCase() === 'r') {
    e.preventDefault()
    toggleReveal(practiceBlock.value)
    return
  }
  const opts = practiceBlock.value.options || []
  if (!opts.length) return
  if (/^[1-8]$/.test(key)) {
    const o = opts[Number(key) - 1]
    if (o) { e.preventDefault(); pickOption(o.key) }
    return
  }
  if (/^[a-hA-H]$/.test(key)) {
    const o = opts.find(x => String((x && x.key) || '').toUpperCase() === key.toUpperCase())
    if (o) { e.preventDefault(); pickOption(o.key) }
  }
}

// ---------- watchers ----------
watch(() => doc.value && doc.value.id, (id, old) => {
  // 切换 / 关闭资料前，先按旧资料把当前断点落盘（此时各 ref 还是旧资料的）
  if (old && old !== id && docViewRestoredFor === old) {
    if (docViewTimer) { clearTimeout(docViewTimer); docViewTimer = null }
    saveDocViewNow(old)
  }
  renderSeq.v++
  renderBusy.value = false; pdfError.value = ''
  pageTextOpen.value = false; highlightRect.value = null; highlightPage.value = 0
  editing.value = null; showAnswerMap.value = {}; hideAnswerMap.value = {}; answerSheetOpen.value = false; submitting.value = false; practiceAnswer.value = ''
  scratchStrokes.value = []; scratchDraw = null
  outlinePage.value = 0; filterType.value = 'all'; readerPage.value = 1; mode.value = 'read'
  docViewRestoredFor = ''
  if (docViewTimer) { clearTimeout(docViewTimer); docViewTimer = null }
  cancelScrollRestore()
  scrollSnapshot.read = 0; scrollSnapshot.practice = 0; scrollSnapshot.organize = 0
  practiceScrollMap = {}; currentPracticeId = ''
  docRestoreActive = true
  if (id) {
    const d = doc.value
    const firstQ = (d.blocks || []).find(b => b.type === 'question')
    if (d.status === 'parsed') {
      restoreDocViewFor(id)
      if (d.kind === 'pdf' && d.pages && d.pages.length) readerPage.value = Math.max(1, Math.min(d.pages.length, readerPage.value))
      applyDocFocus()
      nextTick(() => {
        docRestoreActive = false
        if (doc.value && doc.value.id === id) {
          applyActiveScroll()
          if (mode.value === 'read') renderCurrentPage()
          if (mode.value === 'practice' && scratchOpen.value) nextTick(() => { fitScratchPos(false); setupScratchCanvas() })
          queueDocViewSave(80)
        }
      })
    } else {
      selectedId.value = firstQ ? firstQ.id : ((d.blocks || [])[0] || {}).id || ''
      applyDocFocus()
      nextTick(() => { docRestoreActive = false })
    }
  } else {
    selectedId.value = ''
    docRestoreActive = false
  }
}, { immediate: true })
watch(() => doc.value && doc.value.status, (s) => {
  if (s === 'parsed') {
    const d = doc.value
    const id = d && d.id
    if (id && docViewRestoredFor !== id) {
      // 重新打开 / 解析完成：恢复上次的阅读模式、页码、题目与滚动位置
      restoreDocViewFor(id)
      applyDocFocus()
      nextTick(() => {
        docRestoreActive = false
        if (doc.value && doc.value.id === id) {
          applyActiveScroll()
          renderCurrentPage()
          if (mode.value === 'practice' && scratchOpen.value) nextTick(() => { fitScratchPos(false); setupScratchCanvas() })
          queueDocViewSave(80)
        }
      })
    } else {
      if (!selectedId.value) { const firstQ = (d.blocks || []).find(b => b.type === 'question'); selectedId.value = firstQ ? firstQ.id : ((d.blocks || [])[0] || {}).id || '' }
      nextTick(renderCurrentPage)
    }
  }
})
watch([mode, readerPage, pdfZoom], () => {
  if (mode.value === 'read' && isPdf.value) nextTick(renderCurrentPage)
})
watch(mode, (m, old) => {
  const id = doc.value && doc.value.id
  if (!docRestoreActive && old && doc.value && doc.value.status === 'parsed') captureScrollForMode(old)
  if (m === 'practice') {
    if (questionBlocks.value.length && !blocks.value.some(b => b.id === selectedId.value && b.type === 'question')) selectedId.value = questionBlocks.value[0].id
    if (!docRestoreActive) {
      if (blocks.value.some(b => b.id === selectedId.value && b.type === 'question')) currentPracticeId = selectedId.value
      if (currentPracticeId) scrollSnapshot.practice = Math.max(0, Number(practiceScrollMap[currentPracticeId]) || 0)
    }
    syncAnswerFromProgress()
    if (scratchOpen.value) nextTick(() => { fitScratchPos(false); setupScratchCanvas() })
  } else {
    scratchDraw = null
    if (m === 'read') nextTick(renderCurrentPage)
  }
  if (!docRestoreActive && old && doc.value && doc.value.status === 'parsed') {
    nextTick(() => {
      if (docRestoreActive || !doc.value || doc.value.id !== id || mode.value !== m) return
      applyActiveScroll()
      queueDocViewSave()
    })
  }
})
watch(selectedId, (id, old) => {
  if (mode.value === 'practice' && !docRestoreActive) {
    if (old && old === currentPracticeId) capturePracticeScroll(old)
    currentPracticeId = (id && blocks.value.some(b => b.id === id && b.type === 'question')) ? id : ''
    scrollSnapshot.practice = currentPracticeId ? Math.max(0, Number(practiceScrollMap[currentPracticeId]) || 0) : 0
    const target = currentPracticeId
    if (target) {
      nextTick(() => {
        if (docRestoreActive || mode.value !== 'practice' || currentPracticeId !== target) return
        const el = panelForMode('practice')
        if (!el) return
        setPanelScrollInstant(el, scrollSnapshot.practice)
        armScrollApplyGuard()
        queueDocViewSave()
      })
    }
    syncAnswerFromProgress()
  }
  if (!docRestoreActive) queueDocViewSave()
})
watch([readerPage, pdfZoom, filterType, outlinePage, pageTextOpen], () => {
  if (!docRestoreActive) queueDocViewSave()
})
watch(mode, (m) => { if (m !== 'practice') answerSheetOpen.value = false })
watch([practiceBlock, mode], () => {
  previewError.value = false
  // V12.0.0：每次进入/切换题目默认收起原题照片，用户仍可点击「展开原题照片/原题截图」按需截取查看。
  practiceImageOpen.value = false
}, { immediate: true })
watch(() => practiceBlock.value && practiceBlock.value.id, () => {
  scratchDraw = null
  if (mode.value === 'practice' && scratchOpen.value) nextTick(() => { setupScratchCanvas(); fitScratchPos(false) })
})
watch(blocks, (list) => {
  if (!list || !list.length) { if (selectedId.value) selectedId.value = ''; return }
  if (selectedId.value && list.some(b => b.id === selectedId.value)) return
  const firstQ = list.find(b => b.type === 'question') || list[0]
  selectedId.value = firstQ ? firstQ.id : ''
}, { flush: 'post' })

watch([scratchPenWidth, scratchEraserWidth], () => {
  scratchUiSave()
})
watch(scratchCanvasEl, (el, oldEl) => {
  if (oldEl && scratchCanvasObserver) scratchCanvasObserver.unobserve(oldEl)
  if (el && scratchCanvasObserver) { scratchCanvasObserver.observe(el); nextTick(scratchRedraw) }
})
onMounted(() => {
  applyDocFocus()
  if (doc.value && doc.value.status === 'parsed') nextTick(renderCurrentPage)
  window.addEventListener('keydown', onPracticeKeydown)
  window.addEventListener('resize', onScratchWindowResize)
  window.addEventListener('pagehide', onDocMemFlush)
  window.addEventListener('blur', onDocMemFlush)
  if (typeof ResizeObserver !== 'undefined') {
    scratchCanvasObserver = new ResizeObserver(() => { scratchRedraw() })
    if (scratchCanvasEl.value) { scratchCanvasObserver.observe(scratchCanvasEl.value); nextTick(scratchRedraw) }
  }
})
watch(() => state.docFocus, (f) => { if (f) applyDocFocus() })
onBeforeUnmount(() => {
  flushDocViewSave()
  renderSeq.v++; scratchDraw = null
  clearTimeout(scratchResizeTimer)
  if (scrollApplyTimer) { clearTimeout(scrollApplyTimer); scrollApplyTimer = null }
  cancelScrollRestore()
  if (docViewTimer) { clearTimeout(docViewTimer); docViewTimer = null }
  if (scratchViewSaveTimer) { clearTimeout(scratchViewSaveTimer); scratchViewSaveTimer = null }
  if (scratchCanvasObserver) { scratchCanvasObserver.disconnect(); scratchCanvasObserver = null }
  window.removeEventListener('keydown', onPracticeKeydown)
  window.removeEventListener('resize', onScratchWindowResize)
  window.removeEventListener('pagehide', onDocMemFlush)
  window.removeEventListener('blur', onDocMemFlush)
  scratchStopPointerOps()
})
</script>

<style scoped>
.doc-studio { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; background: var(--bg); color: var(--text); position: relative; }
.spacer { flex: 1; }
.spin { animation: spin 1s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }

/* 空首页 */
.doc-empty-home { flex: 1; overflow: auto; display: flex; flex-direction: column; align-items: center; padding: 48px 28px 32px; text-align: center; }
.deh-orb { width: 68px; height: 68px; border-radius: 22px; display: flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--accent-softer)); color: var(--accent); border: 1px solid var(--line-strong); margin-bottom: 14px; }
.doc-empty-home h2 { margin: 0 0 8px; font-size: 21px; font-weight: 800; }
.doc-empty-home > p { margin: 0 0 16px; max-width: 620px; color: var(--muted); font-size: 13px; line-height: 1.75; }
.deh-actions { display: flex; gap: 8px; margin-bottom: 22px; }
.deh-docs { width: min(620px, 100%); display: flex; flex-direction: column; gap: 7px; margin-bottom: 18px; }
.deh-doc-card { display: flex; align-items: center; gap: 10px; padding: 10px 12px; border-radius: 12px; background: var(--card); border: 1px solid var(--line); text-align: left; color: var(--text); }
.deh-doc-card:hover { border-color: var(--line-strong); background: var(--card-2); }
.deh-ico { width: 34px; height: 34px; border-radius: 10px; display: flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.deh-info { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.deh-info b { font-size: 13px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.deh-info small { font-size: 11px; color: var(--muted); }
.deh-info small .err { color: var(--danger); }
.deh-tips { display: flex; flex-wrap: wrap; justify-content: center; gap: 8px 16px; color: var(--faint); font-size: 11.5px; max-width: 720px; }
.deh-tips span { display: inline-flex; align-items: center; gap: 4px; }

/* 顶栏 */
.ds-top { flex-shrink: 0; display: flex; align-items: center; gap: 12px; padding: 10px 16px; border-bottom: 1px solid var(--line); background: var(--card); flex-wrap: wrap; }
.ds-back { display: inline-flex; align-items: center; gap: 4px; height: 30px; padding: 0 9px; border-radius: 8px; color: var(--muted); font-size: 12px; }
.ds-back:hover { background: var(--accent-soft); color: var(--accent); }
.ds-title-wrap { flex: 1; min-width: 200px; display: flex; flex-direction: column; gap: 3px; }
.ds-title { background: transparent; border: 1px solid transparent; border-radius: 7px; height: 28px; padding: 0 6px; margin-left: -6px; font-size: 16px; font-weight: 700; color: var(--text); outline: none; width: min(520px, 100%); }
.ds-title:hover, .ds-title:focus { border-color: var(--line-strong); background: var(--field); }
.ds-meta { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; font-size: 11px; color: var(--muted); }
.ds-file-pill, .ds-ocr-pill, .ds-count-pill, .ds-ai-pill { display: inline-flex; align-items: center; gap: 3px; padding: 1px 6px; border-radius: 5px; background: var(--field); border: 1px solid var(--line); }
.ds-ai-pill.ai { color: #a58bff; border-color: color-mix(in srgb, #a58bff 35%, transparent); background: color-mix(in srgb, #a58bff 12%, transparent); }
.ds-ai-toggle { display: inline-flex; align-items: center; gap: 4px; padding: 0 5px; border-radius: 6px; border: 1px solid var(--line); background: var(--field); font-size: 11px; color: var(--text); cursor: pointer; user-select: none; }
.ds-ai-toggle input { margin: 0; accent-color: #8b6dff; }
.ds-ai-toggle.disabled { opacity: .45; cursor: not-allowed; }
.dpp-tag.ai { color: #c4b2ff; background: color-mix(in srgb, #8b6dff 18%, transparent); border-color: color-mix(in srgb, #8b6dff 34%, transparent); }
.ds-ocr-pill { color: #63d7a8; border-color: color-mix(in srgb, #63d7a8 30%, transparent); background: color-mix(in srgb, #63d7a8 10%, transparent); }
.ds-subject { height: 22px; border-radius: 6px; border: 1px solid var(--line); background: var(--field); color: var(--text); font-size: 11px; padding: 0 5px; outline: none; }
.ds-modes { display: inline-flex; padding: 3px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); gap: 2px; }
.ds-modes button { display: inline-flex; align-items: center; gap: 5px; height: 29px; padding: 0 11px; border-radius: 7px; font-size: 12.5px; color: var(--muted); }
.ds-modes button:hover { color: var(--text); }
.ds-modes button.active { background: var(--accent-soft); color: var(--accent); font-weight: 700; }
.mbadge { font-size: 10px; padding: 0 4px; height: 16px; line-height: 16px; border-radius: 5px; background: var(--card); color: var(--muted); }
.mbadge.accent { background: var(--accent); color: #14141f; font-weight: 700; }
.ds-top-actions { display: flex; gap: 4px; }
.icon-btn { width: 28px; height: 28px; display: inline-flex; align-items: center; justify-content: center; border-radius: 7px; color: var(--muted); flex-shrink: 0; }
.icon-btn:hover:not(:disabled) { background: var(--accent-soft); color: var(--accent); }
.icon-btn:disabled { opacity: .35; cursor: not-allowed; }
.icon-btn.danger:hover { background: var(--pink-soft); color: var(--danger); }

/* 解析进度 / 错误 */
.ds-parse-panel, .ds-error-panel { flex: 1; display: flex; align-items: center; justify-content: center; padding: 24px; overflow: auto; }
.dpp-card, .dep-card { width: min(560px, 100%); background: var(--card); border: 1px solid var(--line-strong); border-radius: 18px; padding: 26px 26px 22px; text-align: center; box-shadow: var(--shadow-lg); }
.dpp-orb { width: 56px; height: 56px; margin: 0 auto 12px; border-radius: 18px; display: flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); }
.dpp-card h3, .dep-card h3 { margin: 0 0 8px; font-size: 17px; }
.dpp-detail { margin: 0 0 14px; font-size: 13px; color: var(--muted); min-height: 20px; }
.dpp-bar, .op-bar, .dis-bar { height: 8px; border-radius: 99px; background: var(--field); overflow: hidden; }
.dpp-bar i, .op-bar i, .dis-bar i { display: block; height: 100%; border-radius: 99px; background: linear-gradient(90deg, var(--accent), #66d9b7); transition: width 220ms ease; }
.dpp-row { display: flex; justify-content: space-between; align-items: center; margin-top: 7px; font-size: 11px; color: var(--faint); }
.dpp-tag { padding: 1px 6px; border-radius: 5px; background: var(--field); color: var(--muted); }
.dpp-actions, .dep-actions { display: flex; justify-content: center; gap: 8px; margin-top: 16px; }
.dpp-tip { margin: 14px 0 0; font-size: 11.5px; color: var(--faint); line-height: 1.65; }
.dep-card > svg { color: var(--amber); margin-bottom: 8px; }
.dep-card p { margin: 0; color: var(--muted); font-size: 13px; line-height: 1.7; white-space: pre-wrap; }

/* 主体三栏 */
.ds-body { flex: 1; min-height: 0; display: flex; overflow: hidden; }
.ds-outline { width: 246px; flex-shrink: 0; border-right: 1px solid var(--line); background: var(--card); display: flex; flex-direction: column; min-height: 0; }
.outline-head { padding: 8px; border-bottom: 1px solid var(--line); display: flex; flex-direction: column; gap: 6px; }
.ol-tabs { display: flex; gap: 3px; background: var(--field); padding: 2px; border-radius: 8px; }
.ol-tabs button { flex: 1; height: 25px; font-size: 11px; border-radius: 6px; color: var(--muted); display: inline-flex; align-items: center; justify-content: center; gap: 3px; }
.ol-tabs button i { font-style: normal; font-size: 10px; opacity: .75; }
.ol-tabs button.active { background: var(--card); color: var(--accent); font-weight: 700; box-shadow: 0 1px 4px rgba(0,0,0,.12); }
.ol-page-filter { height: 26px; width: 100%; border-radius: 7px; border: 1px solid var(--line); background: var(--field); color: var(--text-2); font-size: 11.5px; padding: 0 6px; outline: none; }
.outline-list { flex: 1; overflow: auto; padding: 6px; display: flex; flex-direction: column; gap: 4px; }
.ol-item { display: flex; align-items: flex-start; gap: 7px; padding: 7px 7px; border-radius: 9px; border: 1px solid transparent; text-align: left; color: var(--text-2); background: transparent; content-visibility: auto; contain-intrinsic-size: auto 54px; }
.ol-more { flex: none; margin: 6px 4px 2px; padding: 6px 8px; border-radius: 8px; border: 1px dashed var(--line); background: var(--field); color: var(--muted); font-size: 11px; cursor: pointer; }
.ol-more:hover { color: var(--accent); border-color: var(--line-strong); }
.ol-item:hover { background: var(--accent-softer); color: var(--text); }
.ol-item.active { background: var(--accent-soft); color: var(--text); border-color: var(--line-strong); }
.ol-item.manual { border-left: 2px solid var(--amber); }
.ol-badge { width: 20px; height: 20px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; font-size: 10.5px; font-weight: 700; flex-shrink: 0; margin-top: 1px; }
.ol-badge.question { background: color-mix(in srgb, var(--accent) 18%, transparent); color: var(--accent); }
.ol-badge.knowledge { background: color-mix(in srgb, #63d7a8 16%, transparent); color: #45c595; }
.ol-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.ol-title { font-size: 12px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ol-main small { font-size: 10.5px; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ol-tags, .or-tags { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; margin-top: 1px; }
.ol-tags em, .or-tags em, .q-tag { font-style: normal; font-size: 10px; line-height: 1.45; padding: 0 5px; border-radius: 5px; white-space: nowrap; max-width: 140px; overflow: hidden; text-overflow: ellipsis; }
.tag-subj, .q-tag.subj { background: color-mix(in srgb, var(--accent) 14%, transparent); color: var(--accent); border: 1px solid color-mix(in srgb, var(--accent) 26%, transparent); }
.tag-chap, .q-tag.chap { background: color-mix(in srgb, #63d7a8 12%, transparent); color: #45c595; border: 1px solid color-mix(in srgb, #63d7a8 24%, transparent); }
.q-tag { display: inline-flex; align-items: center; }
.ol-status { display: flex; flex-direction: column; gap: 3px; padding-top: 3px; }
.st-dot { width: 6px; height: 6px; border-radius: 50%; }
.st-dot.manual { background: var(--amber); }
.st-dot.done { background: var(--accent); }
.st-dot.wrong { background: var(--danger); }
.st-dot.right { background: #45c595; }
.ol-empty { padding: 18px 8px; text-align: center; color: var(--faint); font-size: 11.5px; line-height: 1.65; }

.ds-center { flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column; overflow: hidden; }

/* 阅读 */
.read-pane { flex: 1; min-height: 0; display: flex; flex-direction: column; }
.read-toolbar { flex-shrink: 0; display: flex; align-items: center; gap: 8px; padding: 7px 12px; border-bottom: 1px solid var(--line); background: var(--card-2); flex-wrap: wrap; }
.pg-nav, .zoom-nav { display: inline-flex; align-items: center; gap: 3px; font-size: 11.5px; color: var(--muted); }
.pg-input { width: 44px; height: 26px; border-radius: 6px; border: 1px solid var(--line); background: var(--field); color: var(--text); text-align: center; font-size: 12px; outline: none; }
.pg-total { white-space: nowrap; }
.word-pill { display: inline-flex; align-items: center; gap: 5px; font-size: 11.5px; color: var(--muted); }
.page-tag { font-size: 10.5px; padding: 2px 6px; border-radius: 5px; }
.page-tag.ocr { color: #45c595; background: color-mix(in srgb, #45c595 14%, transparent); }
.page-tag.warn { color: var(--amber); background: color-mix(in srgb, var(--amber) 14%, transparent); }
.read-scroll { flex: 1; overflow: auto; padding: 16px 18px 36px; }
.pdf-stage { display: flex; flex-direction: column; align-items: center; gap: 10px; }
.pdf-canvas-wrap { position: relative; width: min(100%, 940px); background: #fff; border-radius: 6px; box-shadow: 0 10px 34px rgba(0,0,0,.28); overflow: hidden; line-height: 0; }
.pdf-canvas { width: 100% !important; height: auto !important; display: block; }
.pdf-canvas-wrap.rendering .pdf-canvas { opacity: .5; }
.pdf-render-mask { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; color: #454b68; font-size: 12px; background: rgba(255,255,255,.35); }
.pdf-highlight { position: absolute; border: 2px solid var(--accent); background: color-mix(in srgb, var(--accent) 16%, transparent); border-radius: 6px; pointer-events: none; box-shadow: 0 0 0 3px color-mix(in srgb, var(--accent) 18%, transparent); }
.pdf-error { display: flex; align-items: center; gap: 8px; padding: 10px 12px; border-radius: 10px; background: var(--pink-soft); color: var(--danger); font-size: 12px; }
.page-block-chips { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; max-width: 940px; font-size: 11px; color: var(--faint); }
.pbc { height: 24px; padding: 0 8px; border-radius: 7px; font-size: 11px; background: var(--card); border: 1px solid var(--line); color: var(--text-2); }
.pbc:hover { border-color: var(--accent); color: var(--accent); }
.pbc.question { border-left: 2px solid var(--accent); }
.pbc.knowledge { border-left: 2px solid #45c595; }
.page-text-panel { max-width: 940px; margin: 14px auto 0; background: var(--card); border: 1px solid var(--line); border-radius: 12px; padding: 10px 12px; }
.ptp-head { display: flex; align-items: center; justify-content: space-between; margin-bottom: 6px; font-size: 12px; }
.ptp-text { margin: 0; white-space: pre-wrap; word-break: break-word; font-family: inherit; font-size: 12.5px; line-height: 1.75; color: var(--text-2); max-height: 280px; overflow: auto; user-select: text; }
.ptp-empty { font-size: 12px; color: var(--faint); line-height: 1.65; }
.docx-stage { display: flex; justify-content: center; }
.docx-paper { width: min(100%, 880px); background: var(--card); border: 1px solid var(--line); border-radius: 12px; padding: 26px 34px 34px; box-shadow: 0 10px 30px rgba(0,0,0,.16); font-size: 14px; line-height: 1.85; color: var(--text); user-select: text; }
.docx-paper :deep(h1) { font-size: 22px; margin: 0 0 14px; }
.docx-paper :deep(h2) { font-size: 18px; margin: 20px 0 10px; }
.docx-paper :deep(h3) { font-size: 15.5px; margin: 16px 0 8px; }
.docx-paper :deep(p) { margin: 0 0 10px; }
.docx-paper :deep(img) { max-width: 100%; height: auto; border-radius: 6px; }
.docx-paper :deep(table) { border-collapse: collapse; width: 100%; margin: 10px 0; }
.docx-paper :deep(td), .docx-paper :deep(th) { border: 1px solid var(--line-strong); padding: 5px 8px; }
.docx-paper :deep(ul), .docx-paper :deep(ol) { padding-left: 22px; }
.docx-empty { color: var(--faint); text-align: center; padding: 40px 0; }

/* 刷题 */
.practice-pane { flex: 1; min-height: 0; display: flex; flex-direction: column; position: relative; overflow: hidden; }
.practice-top { flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 8px 14px; border-bottom: 1px solid var(--line); background: var(--card-2); flex-wrap: wrap; }
.pt-nav { display: inline-flex; align-items: center; gap: 8px; }
.pt-pos { font-size: 12.5px; color: var(--muted); }
.pt-pos b { color: var(--accent); }
.pt-stats { display: inline-flex; align-items: center; gap: 10px; font-size: 11.5px; color: var(--muted); }
.pt-stats .ok { color: #45c595; display: inline-flex; align-items: center; gap: 3px; }
.pt-stats .bad { color: var(--danger); display: inline-flex; align-items: center; gap: 3px; }
.pt-tools { display: inline-flex; align-items: center; gap: 6px; flex-wrap: wrap; margin-left: auto; }
.pt-tools .btn.active { border-color: var(--accent); background: var(--accent-soft); color: var(--accent); font-weight: 700; }
.practice-scroll, .org-scroll { flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; padding: 16px 18px 36px; }
.organize-pane { flex: 1; min-height: 0; display: flex; flex-direction: column; overflow: hidden; }
.org-scroll { height: 100%; }
.practice-empty { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; text-align: center; padding: 40px 24px; color: var(--muted); gap: 8px; }
.practice-empty svg { color: var(--amber); }
.practice-empty h3 { margin: 0; font-size: 16px; color: var(--text); }
.practice-empty p { margin: 0; max-width: 520px; font-size: 12.5px; line-height: 1.75; }
.pe-actions { display: flex; gap: 8px; margin-top: 10px; }
.q-card { max-width: 880px; margin: 0 auto; background: var(--card); border: 1px solid var(--line); border-radius: 16px; padding: 18px 20px 18px; box-shadow: 0 8px 24px rgba(0,0,0,.12); }
.q-head { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; margin-bottom: 12px; }
.q-num { font-size: 13px; font-weight: 800; color: var(--accent); }
.q-page { display: inline-flex; align-items: center; gap: 2px; font-size: 11px; padding: 2px 7px; border-radius: 6px; background: var(--field); color: var(--muted); cursor: pointer; }
.q-page:hover { color: var(--accent); background: var(--accent-soft); }
.q-flag { font-size: 10.5px; padding: 2px 6px; border-radius: 5px; background: var(--field); color: var(--muted); }
.q-flag.manual { color: var(--amber); background: color-mix(in srgb, var(--amber) 14%, transparent); }
.q-flag.correct { color: #45c595; background: color-mix(in srgb, #45c595 14%, transparent); }
.q-flag.wrong { color: var(--danger); background: var(--pink-soft); }
.q-flag.reference, .q-flag.ungraded { color: var(--amber); background: color-mix(in srgb, var(--amber) 14%, transparent); }
.q-stem { font-size: 14.5px; line-height: 1.85; color: var(--text); margin-bottom: 12px; white-space: pre-wrap; word-break: break-word; user-select: text; }
.q-figures { display: flex; flex-wrap: wrap; gap: 12px; margin: 2px 0 14px; align-items: flex-start; }
.q-figure { margin: 0; padding: 6px; border: 1px solid var(--line); border-radius: 10px; background: #fff; cursor: zoom-in; max-width: min(100%, 340px); box-shadow: 0 2px 8px rgba(0,0,0,.08); transition: border-color .15s, transform .15s; }
.q-figure:hover { border-color: var(--accent); transform: translateY(-1px); }
.q-figure img { display: block; max-width: 100%; max-height: 230px; width: auto; height: auto; border-radius: 4px; }
.q-figure figcaption { display: flex; align-items: center; gap: 4px; margin-top: 5px; font-size: 11px; color: #4a5568; }
.q-figure .qf-zoom { margin-left: auto; color: var(--accent); font-weight: 600; }
.q-image-opt { margin: 0 0 12px; }
.q-img-toggle { display: inline-flex; align-items: center; gap: 5px; font-size: 11px; padding: 3px 8px; border-radius: 7px; border: 1px solid var(--line); background: var(--field); color: var(--muted); cursor: pointer; }
.q-img-toggle:hover { color: var(--accent); border-color: var(--line-strong); }
.q-image { margin: 8px 0 0; }
.q-image img { max-width: 100%; max-height: 360px; border-radius: 8px; border: 1px solid var(--line); }
.q-image img.short-preview { max-height: 128px; cursor: zoom-in; }
.q-image img.short-preview.photo-origin { max-height: 360px; }
.q-options { display: flex; flex-direction: column; gap: 8px; margin-bottom: 12px; }
.q-option { display: flex; align-items: flex-start; gap: 9px; padding: 9px 11px; border-radius: 10px; border: 1px solid var(--line); background: var(--field); text-align: left; color: var(--text-2); font-size: 13.5px; line-height: 1.65; }
.q-option:hover { border-color: var(--line-strong); color: var(--text); }
.q-option.selected { border-color: var(--accent); background: var(--accent-soft); color: var(--text); }
.q-option.correct { border-color: #45c595; background: color-mix(in srgb, #45c595 14%, transparent); color: var(--text); }
.q-option.wrong { border-color: var(--danger); background: var(--pink-soft); color: var(--text); }
.qo-key { width: 22px; height: 22px; border-radius: 6px; background: var(--card); border: 1px solid var(--line-strong); display: inline-flex; align-items: center; justify-content: center; font-size: 11.5px; font-weight: 700; flex-shrink: 0; color: var(--accent); }
.qo-text { flex: 1; min-width: 0; }
.qo-img { display: block; height: auto; max-height: 72px; max-width: min(100%, 340px); width: auto; object-fit: contain; object-position: left center; background: #fff; border-radius: 6px; padding: 3px 7px; box-sizing: border-box; border: 1px solid rgba(255,255,255,.08); }
.qo-hint { font-size: 11px; color: var(--faint); }
.q-input-wrap { margin-bottom: 12px; }
.q-input { width: 100%; border-radius: 10px; border: 1px solid var(--line-strong); background: var(--field); color: var(--text); font-size: 13.5px; line-height: 1.7; padding: 10px 12px; resize: vertical; outline: none; font-family: inherit; }
.q-input:focus { border-color: var(--accent); }
.q-actions { display: flex; flex-wrap: wrap; gap: 7px; margin-top: 6px; }
.q-result { margin-top: 14px; border-radius: 10px; padding: 10px 12px; border: 1px solid var(--line); background: var(--field); font-size: 12.5px; }
.q-result.correct { border-color: color-mix(in srgb, #45c595 45%, transparent); background: color-mix(in srgb, #45c595 10%, transparent); }
.q-result.wrong { border-color: color-mix(in srgb, var(--danger) 45%, transparent); background: var(--pink-soft); }
.q-result.reference, .q-result.ungraded { border-color: color-mix(in srgb, var(--amber) 42%, transparent); background: color-mix(in srgb, var(--amber) 9%, transparent); }
.qr-line { display: flex; flex-wrap: wrap; gap: 6px 14px; align-items: center; }
.qr-line b { font-size: 12.5px; }
.qr-self { display: flex; align-items: center; gap: 7px; margin-top: 8px; flex-wrap: wrap; color: var(--muted); font-size: 12px; }
.qr-next-row { display: flex; align-items: center; justify-content: flex-start; gap: 10px; flex-wrap: wrap; margin-top: 11px; padding-top: 10px; border-top: 1px dashed color-mix(in srgb, var(--line-strong) 80%, transparent); font-size: 12px; color: var(--muted); }
.qr-next-row .qr-next-btn { height: 38px; padding: 0 20px; border-radius: 11px; font-size: 13.5px; font-weight: 800; gap: 5px; box-shadow: 0 5px 16px color-mix(in srgb, var(--accent) 32%, transparent); }
.qr-next-row .qr-next-btn:hover { filter: brightness(1.06); }
.qr-next-row.last { justify-content: flex-end; color: var(--faint); }
.q-answer-panel { margin-top: 14px; border-radius: 12px; border: 1px solid var(--line); background: var(--card-2); padding: 12px 14px; display: flex; flex-direction: column; gap: 10px; }
.qap-row { display: flex; gap: 10px; align-items: flex-start; }
.qap-label { width: 58px; flex-shrink: 0; font-size: 11.5px; font-weight: 700; color: var(--accent); padding-top: 2px; }
.qap-body { flex: 1; font-size: 13px; line-height: 1.75; color: var(--text); white-space: pre-wrap; word-break: break-word; user-select: text; }
.qap-body em { color: var(--faint); font-style: normal; }
.qap-note { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding-top: 8px; border-top: 1px dashed var(--line-strong); font-size: 12px; color: var(--muted); flex-wrap: wrap; }

/* 刷题草稿纸：可吸附回原位，也可拖成悬浮窗并自由缩放；位置/大小/开合全局记忆，笔迹按题保存 */
.scratch-panel { display: flex; flex-direction: column; background: var(--card); border: 1px solid var(--line-strong); border-radius: 14px; padding: 10px 12px 14px; box-shadow: 0 12px 32px rgba(0,0,0,.24); touch-action: none; }
.scratch-panel:not(.docked) { position: absolute; z-index: 35; right: 16px; bottom: 16px; width: min(640px, calc(100% - 16px)); max-height: calc(100% - 16px); }
.scratch-panel.docked { position: static; width: 100%; max-width: 880px; margin: 14px auto 0; box-shadow: 0 8px 24px rgba(0,0,0,.12); touch-action: auto; }
.scratch-dock-hint { position: absolute; z-index: 36; pointer-events: none; display: flex; align-items: center; justify-content: center; text-align: center; padding: 8px; border-radius: 12px; border: 1.5px dashed var(--line-strong); background: color-mix(in srgb, var(--accent) 6%, transparent); color: var(--muted); font-size: 11.5px; line-height: 1.5; transition: border-color .12s ease, background .12s ease, color .12s ease; }
.scratch-dock-hint.active { border-color: var(--accent); background: var(--accent-soft); color: var(--accent); font-weight: 700; box-shadow: inset 0 0 0 1px var(--accent); }
.scratch-panel.dragging, .scratch-panel.resizing { border-color: var(--accent); box-shadow: 0 18px 44px rgba(0,0,0,.34); user-select: none; }
.sp-head { flex-shrink: 0; display: flex; align-items: flex-start; justify-content: space-between; gap: 8px; flex-wrap: wrap; margin-bottom: 8px; }
.sp-title { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; font-size: 12.5px; color: var(--text); }
.sp-title svg { color: var(--accent); }
.sp-drag-handle { flex: 1; min-width: 200px; padding: 3px 6px; margin: -3px 0; border-radius: 8px; cursor: grab; user-select: none; touch-action: none; }
.sp-drag-handle:hover { background: var(--field); }
.scratch-panel.dragging .sp-drag-handle { cursor: grabbing; background: var(--accent-soft); }
.sp-grip { color: var(--muted) !important; flex-shrink: 0; }
.sp-title small { font-size: 10.5px; font-weight: 400; color: var(--muted); }
.sp-tools { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.sp-btn { display: inline-flex; align-items: center; gap: 3px; height: 27px; padding: 0 8px; border-radius: 7px; border: 1px solid var(--line); background: var(--field); color: var(--text-2); font-size: 11px; cursor: pointer; }
.sp-btn:hover:not(:disabled) { border-color: var(--line-strong); color: var(--text); }
.sp-btn.active { background: var(--accent-soft); border-color: var(--accent); color: var(--accent); font-weight: 700; }
.sp-btn.danger:hover:not(:disabled) { color: var(--danger); background: var(--pink-soft); border-color: color-mix(in srgb, var(--danger) 40%, transparent); }
.sp-btn:disabled { opacity: .35; cursor: not-allowed; }
.sp-colors { display: inline-flex; align-items: center; gap: 4px; padding: 0 3px; }
.sp-color { width: 18px; height: 18px; border-radius: 50%; border: 2px solid transparent; cursor: pointer; box-shadow: inset 0 0 0 1px rgba(255,255,255,.18); }
.sp-color.active { border-color: var(--text); box-shadow: 0 0 0 2px var(--accent-soft); }
.sp-width { display: inline-flex; align-items: center; gap: 4px; font-size: 10.5px; color: var(--muted); white-space: nowrap; }
.sp-width input { width: 46px; accent-color: var(--accent); }
.sp-width em { font-style: normal; min-width: 15px; text-align: right; font-variant-numeric: tabular-nums; color: var(--muted); }
.sp-width.current { color: var(--accent); font-weight: 700; }
.sp-width.current em { color: var(--accent); }
.sp-zoom { display: inline-flex; align-items: center; gap: 2px; padding: 1px; border: 1px solid var(--line); border-radius: 7px; background: var(--field); }
.sp-icon { width: 22px; height: 23px; display: inline-flex; align-items: center; justify-content: center; border: 0; border-radius: 5px; background: transparent; color: var(--muted); cursor: pointer; }
.sp-icon:hover { background: var(--accent-soft); color: var(--accent); }
.sp-zoom-val { min-width: 38px; height: 23px; padding: 0 4px; border: 0; border-radius: 5px; background: transparent; color: var(--text-2); font-size: 10.5px; font-weight: 700; font-variant-numeric: tabular-nums; cursor: pointer; }
.sp-zoom-val:hover { background: var(--accent-soft); color: var(--accent); }
.sp-canvas.panning { cursor: grab; }
.scratch-panel .sp-canvas.panning:active { cursor: grabbing; }
.sp-canvas { display: block; width: 100%; flex: 1 1 auto; height: 0; min-height: 90px; border-radius: 10px; border: 1px solid var(--line); background-color: var(--field); background-image: linear-gradient(rgba(180,161,255,.08) 1px, transparent 1px), linear-gradient(90deg, rgba(180,161,255,.08) 1px, transparent 1px); background-size: 22px 22px; touch-action: none; cursor: crosshair; }
.scratch-panel.docked .sp-canvas { flex: 0 0 auto; height: auto; min-height: 0; aspect-ratio: 860 / 420; }
.sp-tip { flex-shrink: 0; margin-top: 6px; font-size: 10.5px; line-height: 1.55; color: var(--faint); user-select: none; }
.sp-resize { position: absolute; right: 2px; bottom: 2px; width: 24px; height: 24px; display: flex; align-items: center; justify-content: center; border-bottom-right-radius: 12px; color: var(--muted); cursor: nwse-resize; touch-action: none; z-index: 2; }
.sp-resize:hover { color: var(--accent); background: var(--accent-soft); }

/* 整理 */
.org-hero { max-width: 980px; margin: 0 auto 14px; display: flex; gap: 18px; align-items: center; justify-content: space-between; padding: 16px 18px; border-radius: 14px; border: 1px solid var(--line-strong); background: linear-gradient(135deg, var(--accent-softer), var(--card)); flex-wrap: wrap; }
.oh-text { flex: 1; min-width: 260px; }
.oh-text h3 { margin: 0 0 6px; font-size: 15px; display: flex; align-items: center; gap: 6px; }
.oh-text h3 svg { color: var(--accent); }
.oh-text p { margin: 0; font-size: 12px; line-height: 1.75; color: var(--muted); }
.oh-stats { display: flex; gap: 8px; flex-wrap: wrap; }
.oh-stat { min-width: 84px; padding: 8px 10px; border-radius: 10px; background: var(--card); border: 1px solid var(--line); text-align: center; display: flex; flex-direction: column; gap: 2px; }
.oh-stat b { font-size: 18px; color: var(--accent); }
.oh-stat.warn b { color: var(--amber); }
.oh-stat span { font-size: 10.5px; color: var(--muted); }
.org-scope-grid { max-width: 980px; margin: 0 auto 14px; display: grid; grid-template-columns: repeat(auto-fit, minmax(250px, 1fr)); gap: 10px; }
.org-scope-card { background: var(--card); border: 1px solid var(--line); border-radius: 12px; padding: 12px 14px; display: flex; flex-direction: column; gap: 8px; }
.osc-head { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; }
.osc-head b { font-size: 13px; }
.osc-head small { font-size: 11px; color: var(--muted); }
.osc-head small.on { color: #45c595; }
.org-scope-card p { margin: 0; font-size: 11.5px; line-height: 1.65; color: var(--muted); flex: 1; }
.osc-btn-col { display: flex; flex-direction: column; gap: 7px; }
.osc-btn-col .btn { width: 100%; justify-content: center; }
.org-scope-card .osc-one-tip { flex: 0; font-size: 11px; line-height: 1.6; color: var(--muted); padding: 6px 8px; border-radius: 8px; background: var(--accent-softer); border: 1px dashed var(--line-strong); }
.onecard-btn { border-color: var(--accent) !important; color: var(--accent) !important; background: var(--accent-softer) !important; }
.onecard-btn:hover:not(:disabled) { filter: brightness(1.08); }
.osc-combined { display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap; font-size: 11px; color: var(--text-2); padding-top: 2px; }
.osc-combined > span { display: inline-flex; align-items: center; gap: 4px; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 100%; }
.org-ai-toggle { display: flex; align-items: flex-start; gap: 7px; font-size: 12px; color: var(--text-2); line-height: 1.55; cursor: pointer; }
.org-ai-toggle input { margin-top: 2px; accent-color: var(--accent); }
.org-progress { max-width: 980px; margin: 0 auto 14px; padding: 10px 12px; border-radius: 11px; border: 1px solid var(--line-strong); background: var(--card); }
.op-head { display: flex; align-items: center; gap: 7px; font-size: 12px; margin-bottom: 7px; }
.op-head b { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.op-head span { color: var(--muted); font-size: 11px; }
.org-list-head { max-width: 980px; margin: 0 auto 7px; display: flex; align-items: baseline; justify-content: space-between; gap: 10px; font-size: 12px; flex-wrap: wrap; }
.org-list-head .faint { color: var(--faint); font-size: 11px; }
.org-list { max-width: 980px; margin: 0 auto; display: flex; flex-direction: column; gap: 6px; }
.org-row { display: flex; align-items: center; gap: 9px; padding: 9px 11px; border-radius: 11px; background: var(--card); border: 1px solid var(--line); }
.org-row:hover { border-color: var(--line-strong); }
.org-row.active { border-color: var(--accent); }
.org-row.manual { border-left: 3px solid var(--amber); }
.or-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.or-main b { font-size: 12.5px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.or-main small { font-size: 11px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.or-status { display: flex; align-items: center; gap: 5px; flex-shrink: 0; flex-wrap: wrap; justify-content: flex-end; }
.or-chip { display: inline-flex; align-items: center; gap: 3px; height: 22px; padding: 0 7px; border-radius: 6px; font-size: 10.5px; }
.or-chip.done { color: #45c595; background: color-mix(in srgb, #45c595 12%, transparent); }
.or-chip.manual { color: var(--amber); background: color-mix(in srgb, var(--amber) 13%, transparent); }
.or-chip.todo { color: var(--muted); background: var(--field); }

/* 编辑弹层 */
.photo-tools { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.photo-preview { align-self: flex-start; max-width: 100%; max-height: 110px; border: 1px solid var(--line); border-radius: 8px; cursor: zoom-in; }
.photo-reader { display: block; margin: 0 auto; padding: 0; background: none; border: 0; cursor: zoom-in; }
.photo-reader img { display: block; max-width: 100%; height: auto; border-radius: 8px; }
.block-edit-mask { position: absolute; inset: 0; z-index: 40; background: rgba(8, 10, 20, .55); display: flex; align-items: center; justify-content: center; padding: 18px; }
.block-edit-card { width: min(720px, 100%); max-height: 92%; overflow: auto; background: var(--card); border: 1px solid var(--line-strong); border-radius: 16px; padding: 16px 18px 14px; box-shadow: var(--shadow-lg); display: flex; flex-direction: column; gap: 10px; }
.bec-head { display: flex; align-items: center; justify-content: space-between; }
.bec-head b { display: inline-flex; align-items: center; gap: 6px; font-size: 14px; }
.bec-tip { font-size: 11.5px; color: var(--muted); line-height: 1.65; padding: 8px 10px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); }
.bec-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.bec-grid label, .bec-block { display: flex; flex-direction: column; gap: 4px; font-size: 11.5px; color: var(--muted); }
.block-edit-card input, .block-edit-card select, .block-edit-card textarea { border-radius: 8px; border: 1px solid var(--line-strong); background: var(--field); color: var(--text); font-size: 12.5px; padding: 7px 9px; outline: none; font-family: inherit; line-height: 1.6; }
.block-edit-card textarea { resize: vertical; }
.bec-actions { display: flex; align-items: center; gap: 8px; margin-top: 2px; }

.ds-import-strip { position: absolute; left: 50%; bottom: 16px; transform: translateX(-50%); z-index: 50; display: flex; align-items: center; gap: 8px; padding: 8px 12px; border-radius: 11px; background: var(--card); border: 1px solid var(--line-strong); box-shadow: var(--shadow-lg); font-size: 12px; }
.dis-bar { width: 110px; height: 6px; }
@media (max-width: 1040px) { .ds-outline { width: 200px; } .ds-title-wrap { min-width: 140px; } }

/* ---------- V11.3.0 刷题快捷键提示 ---------- */
.pt-sheet-count { margin-left: 2px; padding: 1px 5px; border-radius: 999px; background: var(--field); border: 1px solid var(--line); font-size: 10px; font-weight: 700; color: var(--muted); line-height: 1.45; }
.pt-tools .btn.active .pt-sheet-count { background: color-mix(in srgb, var(--accent) 18%, transparent); border-color: transparent; color: var(--accent); }
.q-keys { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 13px; margin-top: 9px; padding: 0 2px; font-size: 11px; color: var(--faint); line-height: 1.5; }
.q-keys span { display: inline-flex; align-items: center; gap: 4px; white-space: nowrap; }
.q-keys kbd { display: inline-flex; align-items: center; justify-content: center; min-width: 18px; height: 19px; padding: 0 5px; border-radius: 5px; background: var(--field); border: 1px solid var(--line); box-shadow: 0 1px 0 var(--line); font-family: inherit; font-size: 10px; font-weight: 700; color: var(--muted); }

/* ---------- V11.3.0 答题卡 ---------- */
.as-mask { position: fixed; inset: 0; z-index: 640; display: flex; align-items: center; justify-content: center; padding: 24px; background: rgba(6, 8, 16, .58); backdrop-filter: blur(8px); }
.as-panel { width: min(640px, 100%); max-height: min(78vh, 680px); display: flex; flex-direction: column; border-radius: 20px; background: var(--card); border: 1px solid var(--line-strong); box-shadow: var(--shadow-lg); overflow: hidden; color: var(--text); }
.as-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 15px 18px 12px; border-bottom: 1px solid var(--line); flex-shrink: 0; }
.as-title { display: flex; align-items: center; gap: 10px; min-width: 0; }
.as-ico { width: 34px; height: 34px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.as-title b { display: block; font-size: 14.5px; font-weight: 800; line-height: 1.3; }
.as-title small { display: block; margin-top: 1px; font-size: 11px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 440px; }
.as-summary { display: flex; flex-wrap: wrap; gap: 6px 14px; padding: 11px 18px 10px; font-size: 11.5px; color: var(--muted); flex-shrink: 0; }
.as-stat { display: inline-flex; align-items: center; gap: 5px; font-weight: 600; }
.as-stat i, .as-legend .lg { width: 8px; height: 8px; border-radius: 50%; display: inline-block; background: var(--c, var(--faint)); flex-shrink: 0; }
.as-panel .st-correct { --c: #45c595; }
.as-panel .st-wrong { --c: var(--danger); }
.as-panel .st-reference { --c: var(--amber); }
.as-panel .st-ungraded { --c: #8aa4ff; }
.as-panel .st-todo { --c: var(--faint); }
.as-stat.st-correct, .as-stat.st-wrong, .as-stat.st-reference, .as-stat.st-ungraded { color: color-mix(in srgb, var(--c) 82%, var(--text)); }
.as-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(76px, 1fr)); gap: 8px; padding: 4px 18px 14px; overflow-y: auto; min-height: 0; }
.as-cell { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px; min-height: 54px; padding: 6px 5px; border-radius: 12px; border: 1px solid color-mix(in srgb, var(--c) 42%, var(--line)); background: color-mix(in srgb, var(--c) 10%, var(--field)); color: var(--text); transition: transform 130ms var(--ease), filter 130ms var(--ease), box-shadow 130ms var(--ease); }
.as-cell b { font-size: 14px; font-weight: 800; line-height: 1.25; }
.as-cell small { font-size: 10px; font-weight: 650; line-height: 1.25; color: color-mix(in srgb, var(--c) 78%, var(--text)); }
.as-cell:hover { transform: translateY(-1px); filter: brightness(1.08); }
.as-cell.current { box-shadow: 0 0 0 2px var(--card), 0 0 0 4px var(--accent); border-color: color-mix(in srgb, var(--accent) 60%, var(--c)); }
.as-foot { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; padding: 11px 18px 13px; border-top: 1px solid var(--line); background: var(--card-2); flex-shrink: 0; }
.as-legend { display: flex; align-items: center; flex-wrap: wrap; gap: 4px 6px; font-size: 11px; color: var(--muted); }
.as-legend .lg { margin-left: 7px; }
.as-legend .lg:first-child { margin-left: 0; }
.as-enter-active, .as-leave-active { transition: opacity 170ms var(--ease); }
.as-enter-active .as-panel, .as-leave-active .as-panel { transition: transform 190ms var(--ease), opacity 170ms var(--ease); }
.as-enter-from, .as-leave-to { opacity: 0; }
.as-enter-from .as-panel, .as-leave-to .as-panel { opacity: 0; transform: translateY(10px) scale(.97); }
@media (max-width: 560px) { .as-mask { padding: 12px; } .as-grid { grid-template-columns: repeat(auto-fill, minmax(64px, 1fr)); padding: 4px 13px 12px; } .as-head, .as-summary, .as-foot { padding-left: 13px; padding-right: 13px; } }
</style>
