// 文件夹树与排序的纯函数，供侧栏/store 与回归测试共用。
export function buildFolderTree(folders) {
  const fs = [...(folders || [])].filter(f => f && f.id).sort((a, b) => (Number(a.sort) || 0) - (Number(b.sort) || 0))
  const byId = new Map(fs.map(f => [f.id, f]))
  const rootOf = (f) => {
    let cur = f
    const seen = new Set()
    while (cur && cur.parentId && byId.has(cur.parentId) && !seen.has(cur.id)) {
      seen.add(cur.id)
      cur = byId.get(cur.parentId)
    }
    return cur
  }
  // 根节点必须按自身 sort 排序，不能被某个 sort 较小的子文件夹“抢先”带出来
  const roots = fs.filter(f => { const r = rootOf(f); return r && r.id === f.id })
  const tree = roots.map(r => ({
    ...r,
    children: fs.filter(c => c.id !== r.id && rootOf(c) && rootOf(c).id === r.id)
  }))
  // 兜底：父级成环等异常数据也必须可见，不能整组消失
  const covered = new Set()
  for (const r of tree) { covered.add(r.id); for (const c of r.children) covered.add(c.id) }
  for (const f of fs) {
    if (covered.has(f.id)) continue
    const root = rootOf(f)
    const anchor = root || f
    const children = fs.filter(c => c.id !== anchor.id && rootOf(c) && rootOf(c).id === anchor.id && !covered.has(c.id))
    tree.push({ ...anchor, children })
    covered.add(anchor.id); for (const c of children) covered.add(c.id)
    covered.add(f.id)
  }
  return tree
}

// 把任意深度的历史文件夹压平为最多两级的 parentId（大文件夹 → 子文件夹）。
export function clampFolderParent(folders, parentId) {
  if (!parentId) return null
  const byId = new Map((folders || []).filter(f => f && f.id).map(f => [f.id, f]))
  let cur = byId.get(parentId)
  if (!cur) return null
  let guard = 0
  while (cur && cur.parentId && byId.has(cur.parentId) && guard++ < 20) cur = byId.get(cur.parentId)
  return cur ? cur.id : null
}

// 按「根文件夹 → 其子文件夹 → 下一个根」深度优先展开 id 顺序，宿主用该顺序写全局 sort。
export function buildFolderPersistOrder(folders) {
  const list = (folders || []).filter(f => f && f.id).map((f, idx) => ({ ...f, _idx: idx }))
  const byParent = new Map()
  for (const f of list) {
    const p = f.parentId || null
    if (!byParent.has(p)) byParent.set(p, [])
    byParent.get(p).push(f)
  }
  for (const arr of byParent.values()) {
    arr.sort((a, b) => ((Number(a.sort) || 0) - (Number(b.sort) || 0)) || (a._idx - b._idx))
  }
  const out = []
  const seen = new Set()
  const walk = (pid, depth = 0) => {
    if (depth > 32) return
    const arr = byParent.get(pid) || []
    for (const f of arr) {
      if (seen.has(f.id)) continue
      seen.add(f.id)
      out.push(f.id)
      walk(f.id, depth + 1)
    }
  }
  walk(null)
  // 兜底：父级丢失或成环的文件夹也要写入顺序，避免宿主保留旧 sort 造成刷新后乱序。
  for (const f of list) {
    if (seen.has(f.id)) continue
    seen.add(f.id)
    out.push(f.id)
    walk(f.id, 1)
  }
  return out
}

export function folderDescendantIdsOf(folders, rootId) {
  const out = []
  const walk = (id) => {
    if (!id || out.includes(id)) return
    out.push(id)
    for (const f of (folders || [])) if (f && f.parentId === id) walk(f.id)
  }
  walk(rootId)
  return out
}