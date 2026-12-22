// 选项卡（studyCard）布局操作：组合 / 拆分 / 独立移出 / 上移下移 / 整组移动（纯 JSON 变换，经 setContent 写回并触发自动保存）
import { uid } from './doc.js'

function clone(o) { return JSON.parse(JSON.stringify(o)) }
function ensureNonEmpty(doc) {
  if (!doc.content || !doc.content.length) doc.content = [{ type: 'paragraph' }]
}

export function normalizeGid(g) { return g ? String(g) : '' }

export function listCardsInDoc(doc) {
  const out = []
  for (const block of (doc && doc.content) || []) {
    if (!block) continue
    if (block.type === 'studyCard') out.push({ kind: block.attrs?.kind || 'note', title: block.attrs?.title || '', inGroup: false })
    else if (block.type === 'cardGroup') {
      for (const ch of block.content || []) {
        if (ch && ch.type === 'studyCard') out.push({ kind: ch.attrs?.kind || 'note', title: ch.attrs?.title || '', inGroup: true })
      }
    }
  }
  return out
}

export function makeGroupNode(cards, title) {
  return {
    type: 'cardGroup',
    attrs: { gid: uid('cg'), title: title || '选项卡组合', collapsed: false },
    content: cards
  }
}

function writeDoc(editor, json) {
  ensureNonEmpty(json)
  editor.commands.setContent(json, { emitUpdate: true })
}

export function groupCardsInEditor(editor, kinds, title) {
  if (!editor) return false
  const wanted = new Set((kinds || []).filter(Boolean))
  if (wanted.size < 2) return false
  const json = clone(editor.getJSON())
  const blocks = json.content || []
  const out = []
  let bucket = null
  let insertAt = -1
  for (const block of blocks) {
    if (block.type === 'studyCard' && wanted.has(block.attrs?.kind)) {
      if (!bucket) { bucket = []; insertAt = out.length }
      bucket.push(block)
      continue
    }
    if (block.type === 'cardGroup') {
      const remain = [], picked = []
      for (const ch of block.content || []) {
        if (ch && ch.type === 'studyCard' && wanted.has(ch.attrs?.kind)) picked.push(ch)
        else remain.push(ch)
      }
      if (picked.length) {
        if (!bucket) { bucket = []; insertAt = out.length }
        bucket.push(...picked)
        if (!remain.length) continue
        if (remain.length === 1) { out.push(remain[0]); continue }
        block.content = remain
        out.push(block)
        continue
      }
      out.push(block)
      continue
    }
    out.push(block)
  }
  if (!bucket || bucket.length < 2) return false
  out.splice(Math.max(0, Math.min(out.length, insertAt)), 0, makeGroupNode(bucket, title))
  json.content = out
  writeDoc(editor, json)
  return true
}

export function ungroupInEditor(editor, gid) {
  if (!editor) return false
  const json = clone(editor.getJSON())
  let changed = false
  const out = []
  for (const block of json.content || []) {
    if (block.type === 'cardGroup' && normalizeGid(block.attrs?.gid) === normalizeGid(gid)) {
      changed = true
      for (const ch of block.content || []) if (ch && ch.type === 'studyCard') out.push(ch)
      continue
    }
    out.push(block)
  }
  if (!changed) return false
  json.content = out
  writeDoc(editor, json)
  return true
}

export function detachCardFromGroup(editor, kind) {
  if (!editor) return false
  const json = clone(editor.getJSON())
  let changed = false
  const out = []
  for (const block of json.content || []) {
    if (block.type === 'cardGroup') {
      const children = block.content || []
      const idx = children.findIndex(ch => ch && ch.type === 'studyCard' && (ch.attrs?.kind || 'note') === kind)
      if (idx >= 0) {
        changed = true
        const remain = children.filter((_, i) => i !== idx)
        if (!remain.length) {
          // 组内只剩这一张：整组解散，卡片独立
          out.push(children[idx])
        } else if (remain.length === 1) {
          out.push(remain[0], children[idx])
        } else {
          block.content = remain
          out.push(block, children[idx])
        }
        continue
      }
    }
    out.push(block)
  }
  if (!changed) return false
  json.content = out
  writeDoc(editor, json)
  return true
}

export function moveCardInEditor(editor, kind, dir) {
  if (!editor) return false
  const json = clone(editor.getJSON())
  const step = dir < 0 ? -1 : 1
  const swapInList = (list) => {
    if (!Array.isArray(list)) return false
    const idx = list.findIndex(n => n && n.type === 'studyCard' && (n.attrs?.kind || 'note') === kind)
    if (idx < 0) return false
    const target = idx + step
    if (target < 0 || target >= list.length) return false
    // 顶层移动时越过相邻块；组内只交换卡片
    const tmp = list[idx]; list[idx] = list[target]; list[target] = tmp
    return true
  }
  let changed = false
  for (const block of json.content || []) {
    if (block && block.type === 'cardGroup') {
      if (swapInList(block.content)) { changed = true; break }
    }
  }
  if (!changed) changed = swapInList(json.content)
  if (!changed) return false
  writeDoc(editor, json)
  return true
}

export function moveGroupInEditor(editor, gid, dir) {
  if (!editor) return false
  const json = clone(editor.getJSON())
  const list = json.content || []
  const idx = list.findIndex(n => n && n.type === 'cardGroup' && normalizeGid(n.attrs?.gid) === normalizeGid(gid))
  if (idx < 0) return false
  const target = idx + (dir < 0 ? -1 : 1)
  if (target < 0 || target >= list.length) return false
  const tmp = list[idx]; list[idx] = list[target]; list[target] = tmp
  writeDoc(editor, json)
  return true
}

export function removeEmptyGroups(doc) {
  if (!doc || !Array.isArray(doc.content)) return doc
  doc.content = doc.content.filter(b => !(b && b.type === 'cardGroup' && (!b.content || !b.content.length)))
  return doc
}