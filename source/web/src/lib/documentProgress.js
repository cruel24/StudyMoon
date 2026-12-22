// 资料重新解析时，把旧分块的作答进度迁移到结构等价的新分块上；无法匹配的进度丢弃。
function norm(s) {
  return String(s == null ? '' : s).replace(/\s+/g, '').trim().toLowerCase()
}

// 题干规范化：不同解析器/模型对「（ ）」答案括号、下划线填空和句末标点的保留不一致，比较时统一去掉，
// 避免同一道题因末尾多了「（ ）」就被误判为新题而丢失作答进度。
function normStem(s) {
  return norm(s)
    .replace(/[（(\[【][）)\]】]/g, '')
    .replace(/_{2,}|＿{2,}/g, '')
    .replace(/[。．.；;，,、:：]+$/g, '')
}

function blockType(b) {
  return b && b.type === 'knowledge' ? 'knowledge' : 'question'
}

function optionsKey(b) {
  return Array.isArray(b && b.options)
    ? b.options.map(o => `${String((o && o.key) || '').toUpperCase()}.${norm(o && o.text)}`).join('|')
    : ''
}

export function progressBlockKey(b) {
  if (!b) return ''
  const page = Number(b.page) || 0
  const num = b.num != null && b.num !== '' ? String(b.num) : ''
  return `${blockType(b)}|${page}|${num}|${normStem(b.text || '')}|${optionsKey(b)}`
}

// 宽松身份键：同类型 + 完全相同的规范化题干与选项（不含页码/题号），用于解析器调整页码或题号时的兜底迁移。
function progressLooseKey(b) {
  if (!b) return ''
  const stem = normStem(b.text || '')
  if (!stem) return ''
  return `${blockType(b)}|${stem}|${optionsKey(b)}`
}

export function remapDocProgress(oldBlocks, oldProgress, newBlocks) {
  const oldList = Array.isArray(oldBlocks) ? oldBlocks : []
  const newList = Array.isArray(newBlocks) ? newBlocks : []
  const oldProg = (oldProgress && typeof oldProgress === 'object' && !Array.isArray(oldProgress)) ? oldProgress : {}
  if (!oldList.length || !newList.length || !Object.keys(oldProg).length) return {}

  const cloneEntry = (entry) => JSON.parse(JSON.stringify(entry))
  const oldById = new Map(oldList.filter(b => b && b.id).map(b => [b.id, b]))
  const buckets = new Map()
  const pushBucket = (map, key, item) => {
    if (!key) return
    if (!map.has(key)) map.set(key, [])
    map.get(key).push(item)
  }
  for (const ob of oldList) {
    if (!ob || !ob.id) continue
    const entry = oldProg[ob.id]
    if (!entry || typeof entry !== 'object') continue
    pushBucket(buckets, progressBlockKey(ob), { oldId: ob.id, entry })
  }

  const used = new Set()
  const out = {}
  const take = (bucket) => {
    if (!bucket) return null
    while (bucket.length) {
      const hit = bucket.shift()
      if (!used.has(hit.oldId)) { used.add(hit.oldId); return hit }
    }
    return null
  }

  // 1) 分块 id 恰好没变：直接沿用
  for (const nb of newList) {
    if (!nb || !nb.id || out[nb.id]) continue
    const entry = oldProg[nb.id]
    if (entry && typeof entry === 'object' && !Array.isArray(entry) && oldById.has(nb.id) && !used.has(nb.id)) {
      out[nb.id] = cloneEntry(entry)
      used.add(nb.id)
    }
  }

  // 2) 按「类型+页码+题号+规范化题干+选项」匹配同结构的块（重复结构按出现顺序一一对应）
  for (const nb of newList) {
    if (!nb || !nb.id || out[nb.id]) continue
    const hit = take(buckets.get(progressBlockKey(nb)))
    if (hit && hit.entry && typeof hit.entry === 'object') out[nb.id] = cloneEntry(hit.entry)
  }

  // 3) 兜底：解析器改了页码/题号编号方式时，按同类型 + 完全相同的规范化题干与选项迁移
  const looseBuckets = new Map()
  for (const ob of oldList) {
    if (!ob || !ob.id || used.has(ob.id)) continue
    const entry = oldProg[ob.id]
    if (!entry || typeof entry !== 'object') continue
    pushBucket(looseBuckets, progressLooseKey(ob), { oldId: ob.id, entry })
  }
  for (const nb of newList) {
    if (!nb || !nb.id || out[nb.id]) continue
    const hit = take(looseBuckets.get(progressLooseKey(nb)))
    if (hit && hit.entry && typeof hit.entry === 'object') out[nb.id] = cloneEntry(hit.entry)
  }
  return out
}
