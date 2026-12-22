// 全局统一只读文本 → HTML 渲染器：MathText.vue 与 AI 面板共用，保证所有界面识别规则一致
// 独立于纯函数 mathtext.js，避免 Node 单元测试导入 KaTeX 样式文件
import { buildReadableTokens, escapeHtml } from './mathtext.js'
import { renderTex } from './tex.js'

// opts.breakLines：是否把换行转成 <br>（摘要/标题类传 false，由外层 CSS 控制截断）
export function renderReadableHtml(text, opts = {}) {
  const src = text == null ? '' : String(text)
  if (!src) return ''
  const breakLines = opts.breakLines !== false
  const out = []
  for (const tok of buildReadableTokens(src)) {
    if (tok.type === 'text') {
      let s = escapeHtml(tok.text)
      if (breakLines) s = s.replace(/\n/g, '<br>')
      out.push(s)
    } else if (tok.type === 'sup') out.push('<sup class="mt-sup">' + escapeHtml(tok.text) + '</sup>')
    else if (tok.type === 'sub') out.push('<sub class="mt-sub">' + escapeHtml(tok.text) + '</sub>')
    else if (tok.type === 'inline') out.push('<span class="mt-inline">' + renderTex(tok.latex, false) + '</span>')
    else if (tok.type === 'display') out.push('<span class="mt-display">' + renderTex(tok.latex, true) + '</span>')
  }
  return out.join('')
}
