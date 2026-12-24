// 轻量 Canvas 2D 矢量画板引擎：笔迹平滑、图形、文字、套索、整笔/局部擦除与多页数据
export const PAPER_TYPES = [
  { id: 'dots', name: '点阵' }, { id: 'grid', name: '方格' }, { id: 'lines', name: '横线' },
  { id: 'cornell', name: '康奈尔' }, { id: 'blank', name: '空白' }
]
export const INK_COLORS = ['#f4f1ff', '#b4a1ff', '#8fcaff', '#66d9b7', '#ffd18b', '#ff879d', '#ff5c7a', '#363a55']
export const HIGHLIGHT_COLORS = ['#ffd18b', '#b4a1ff', '#66d9b7', '#ff879d', '#8fcaff']
export const ORBITAL_COUNTS = { s: 1, p: 3, d: 5, f: 7 }

export function newPageId() { return 'pg_' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6) }
export function newItemId() { return 'it_' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6) }
export function makePage(opts = {}) {
  return { id: newPageId(), w: opts.w || 1200, h: opts.h || 560, bg: opts.bg || null, bgType: opts.bgType || 'dots', infinite: !!opts.infinite, items: [] }
}

function dist2(a, b) { const dx = a[0] - b[0], dy = a[1] - b[1]; return dx * dx + dy * dy }
function pointSegDist(px, py, x1, y1, x2, y2) {
  const dx = x2 - x1, dy = y2 - y1
  const len2 = dx * dx + dy * dy
  if (len2 < 1e-6) return Math.hypot(px - x1, py - y1)
  let t = ((px - x1) * dx + (py - y1) * dy) / len2
  t = Math.max(0, Math.min(1, t))
  return Math.hypot(px - (x1 + t * dx), py - (y1 + t * dy))
}

export function boundsOfItem(it) {
  if (!it) return null
  if (it.type === 'stroke') {
    if (!it.points || !it.points.length) return null
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity
    for (const p of it.points) { if (p[0] < minX) minX = p[0]; if (p[0] > maxX) maxX = p[0]; if (p[1] < minY) minY = p[1]; if (p[1] > maxY) maxY = p[1] }
    const pad = (it.width || 4) / 2
    return { x: minX - pad, y: minY - pad, w: maxX - minX + pad * 2, h: maxY - minY + pad * 2 }
  }
  if (it.type === 'line') {
    const pad = (it.width || 4) / 2 + (it.arrow ? 6 : 0)
    const x = Math.min(it.x1, it.x2) - pad, y = Math.min(it.y1, it.y2) - pad
    return { x, y, w: Math.abs(it.x2 - it.x1) + pad * 2, h: Math.abs(it.y2 - it.y1) + pad * 2 }
  }
  if (it.type === 'rect' || it.type === 'photo') return { x: it.x, y: it.y, w: it.w, h: it.h }
  if (it.type === 'ellipse') return { x: it.cx - it.rx, y: it.cy - it.ry, w: it.rx * 2, h: it.ry * 2 }
  if (it.type === 'text') {
    const lines = String(it.text || '').split('\n')
    const w = Math.max(...lines.map(l => l.length)) * (it.size || 32) * 0.95
    const h = lines.length * (it.size || 32) * 1.2
    return { x: it.x - 4, y: it.y - (it.size || 32) * 0.95, w: w + 8, h: h + 8 }
  }
  return null
}

export function boundsOfItems(items) {
  let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity
  for (const it of items) {
    const b = boundsOfItem(it); if (!b) continue
    minX = Math.min(minX, b.x); minY = Math.min(minY, b.y); maxX = Math.max(maxX, b.x + b.w); maxY = Math.max(maxY, b.y + b.h)
  }
  if (!isFinite(minX)) return null
  return { x: minX, y: minY, w: maxX - minX, h: maxY - minY }
}

export function shapeIsVisible(it, scale) {
  if (it.type === 'line') return Math.hypot(it.x2 - it.x1, it.y2 - it.y1) * scale >= 4
  const b = boundsOfItem(it)
  return !!b && b.w * scale >= 4 && b.h * scale >= 4
}

export function hitItem(it, x, y, tol = 8) {
  if (!it) return false
  if (it.type === 'photo') return x >= it.x && x <= it.x + it.w && y >= it.y && y <= it.y + it.h
  if (it.type === 'stroke') {
    const pts = it.points || []
    const r = tol + (it.width || 4) / 2
    if (pts.length === 1) return Math.hypot(pts[0][0] - x, pts[0][1] - y) <= r
    for (let i = 1; i < pts.length; i++) if (pointSegDist(x, y, pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1]) <= r) return true
    return false
  }
  if (it.type === 'line') return pointSegDist(x, y, it.x1, it.y1, it.x2, it.y2) <= tol + (it.width || 4) / 2
  if (it.type === 'rect') {
    if (x >= it.x - tol && x <= it.x + it.w + tol && y >= it.y - tol && y <= it.y + it.h + tol) {
      if (it.fill) return true
      return Math.abs(x - it.x) <= tol || Math.abs(x - (it.x + it.w)) <= tol || Math.abs(y - it.y) <= tol || Math.abs(y - (it.y + it.h)) <= tol
    }
    return false
  }
  if (it.type === 'ellipse') {
    const nx = (x - it.cx) / Math.max(1, it.rx), ny = (y - it.cy) / Math.max(1, it.ry)
    const d = Math.sqrt(nx * nx + ny * ny)
    const edge = tol / Math.max(8, Math.min(it.rx, it.ry))
    if (it.fill) return d <= 1 + edge
    return Math.abs(d - 1) <= edge
  }
  if (it.type === 'text') {
    const b = boundsOfItem(it)
    return b && x >= b.x && x <= b.x + b.w && y >= b.y && y <= b.y + b.h
  }
  return false
}

export function pointInPoly(x, y, poly) {
  let inside = false
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const xi = poly[i][0], yi = poly[i][1], xj = poly[j][0], yj = poly[j][1]
    if (((yi > y) !== (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) inside = !inside
  }
  return inside
}
function segIntersect(a, b, c, d) {
  const ccw = (p, q, r) => (r[1] - p[1]) * (q[0] - p[0]) > (q[1] - p[1]) * (r[0] - p[0])
  return ccw(a, c, d) !== ccw(b, c, d) && ccw(a, b, c) !== ccw(a, b, d)
}
export function polygonSelect(items, poly) {
  if (!poly || poly.length < 3) return []
  const xs = poly.map(p => p[0]), ys = poly.map(p => p[1])
  const bx1 = Math.min(...xs), bx2 = Math.max(...xs), by1 = Math.min(...ys), by2 = Math.max(...ys)
  const out = []
  for (const it of items) {
    const b = boundsOfItem(it); if (!b) continue
    if (b.x > bx2 || b.x + b.w < bx1 || b.y > by2 || b.y + b.h < by1) continue
    let hit = false
    if (it.type === 'stroke') {
      hit = (it.points || []).some(p => pointInPoly(p[0], p[1], poly))
      if (!hit) { for (let i = 1; i < it.points.length && !hit; i++) for (let j = 0; j < poly.length; j++) if (segIntersect(it.points[i - 1], it.points[i], poly[j], poly[(j + 1) % poly.length])) { hit = true; break } }
    } else {
      const cx = b.x + b.w / 2, cy = b.y + b.h / 2
      hit = pointInPoly(cx, cy, poly) || pointInPoly(b.x, b.y, poly) || pointInPoly(b.x + b.w, b.y, poly) || pointInPoly(b.x, b.y + b.h, poly) || pointInPoly(b.x + b.w, b.y + b.h, poly)
    }
    if (hit) out.push(it.id)
  }
  return out
}

export function translateItem(it, dx, dy) {
  if (it.type === 'stroke') it.points = it.points.map(p => p.length > 2 ? [p[0] + dx, p[1] + dy, ...p.slice(2)] : [p[0] + dx, p[1] + dy])
  else if (it.type === 'line') { it.x1 += dx; it.x2 += dx; it.y1 += dy; it.y2 += dy }
  else if (it.type === 'rect' || it.type === 'text' || it.type === 'photo') { it.x += dx; it.y += dy }
  else if (it.type === 'ellipse') { it.cx += dx; it.cy += dy }
  return it
}
export function scaleItem(it, ox, oy, sx, sy) {
  const fx = v => ox + (v - ox) * sx, fy = v => oy + (v - oy) * sy
  if (it.type === 'stroke') { it.points = it.points.map(p => { const np = [fx(p[0]), fy(p[1])]; if (p.length > 2) np.push(...p.slice(2)); return np }); it.width = (it.width || 4) * Math.abs((sx + sy) / 2) }
  else if (it.type === 'line') { it.x1 = fx(it.x1); it.x2 = fx(it.x2); it.y1 = fy(it.y1); it.y2 = fy(it.y2) }
  else if (it.type === 'rect' || it.type === 'photo') { const x2 = fx(it.x + it.w), y2 = fy(it.y + it.h); const nx = fx(it.x), ny = fy(it.y); it.x = Math.min(nx, x2); it.y = Math.min(ny, y2); it.w = Math.abs(x2 - nx); it.h = Math.abs(y2 - ny) }
  else if (it.type === 'ellipse') { it.cx = fx(it.cx); it.cy = fy(it.cy); it.rx = Math.abs(it.rx * sx); it.ry = Math.abs(it.ry * sy) }
  else if (it.type === 'text') { it.x = fx(it.x); it.y = fy(it.y); it.size = Math.max(12, (it.size || 32) * Math.abs(sy)); if (it.textItem) it.scale = it.scale }
  return it
}

// 局部擦除前加密采样：快速划线时两点间距可能远大于橡皮半径，只判断顶点会漏擦
function densifyPoints(pts, radius) {
  if (!pts || pts.length < 2) return pts || []
  const maxGap = Math.max(0.65, radius * 0.38)
  const out = [pts[0]]
  for (let i = 1; i < pts.length; i++) {
    const a = pts[i - 1], b = pts[i]
    const dx = b[0] - a[0], dy = b[1] - a[1]
    const d = Math.hypot(dx, dy)
    if (d > maxGap) {
      const n = Math.min(120, Math.floor(d / maxGap))
      for (let k = 1; k < n; k++) {
        const t = k / n
        const np = [a[0] + dx * t, a[1] + dy * t]
        if (a.length > 2 || b.length > 2) {
          np.push((a[2] || 0) + ((b[2] || 0) - (a[2] || 0)) * t)
          np.push((a[3] || 0) + ((b[3] || 0) - (a[3] || 0)) * t)
        }
        out.push(np)
      }
    }
    out.push(b)
  }
  return out
}

// 返回新的 items 数组；partial=true 时对笔画做局部擦除（切分为多段），其余图元命中即删
export function eraseItems(items, x, y, radius, partial) {
  const out = []
  for (const it of items) {
    if (it.type === 'photo') { out.push(it); continue }
    if (!partial || it.type !== 'stroke') {
      if (!hitItem(it, x, y, radius)) out.push(it)
      continue
    }
    const raw = it.points || []
    const r2 = radius * radius
    let touched = false; for (const p of raw) if (dist2(p, [x, y]) <= r2) { touched = true; break }
    if (!touched) {
      // 粗采样时顶点未落入圆内，但线段可能穿过橡皮：加密后再判定
      for (let i = 1; i < raw.length; i++) {
        const a = raw[i - 1], b = raw[i]
        if (pointSegDist(x, y, a[0], a[1], b[0], b[1]) <= radius) { touched = true; break }
      }
      if (!touched) { out.push(it); continue }
    }
    const pts = densifyPoints(raw, radius)
    let seg = []
    for (const p of pts) {
      if (dist2(p, [x, y]) <= r2) {
        if (seg.length >= 2) out.push({ ...it, id: newItemId(), points: seg })
        seg = []
      } else seg.push(p)
    }
    if (seg.length >= 2) out.push({ ...it, id: newItemId(), points: seg })
  }
  return out
}

export const DEFAULT_LAYER_ID = 'L0'
export function ensureLayers(page) {
  if (!page) return []
  if (!Array.isArray(page.layers) || !page.layers.length) {
    page.layers = [{ id: DEFAULT_LAYER_ID, name: '主笔迹', visible: true, locked: false }]
  }
  const baseId = page.layers[0].id
  for (const it of page.items || []) {
    if (!it.layerId || !page.layers.some(l => l.id === it.layerId)) it.layerId = baseId
  }
  return page.layers
}
export function layerOf(page, item) {
  const layers = page.layers || []
  return layers.find(l => l.id === item.layerId) || layers[0] || { id: DEFAULT_LAYER_ID, visible: true, locked: false }
}
// 按图层从底到顶输出可见（或全部）图元
export function orderedItems(page, opts = {}) {
  if (!page) return []
  const items = page.items || []
  const layers = Array.isArray(page.layers) && page.layers.length ? page.layers : null
  if (!layers) return items
  const includeHidden = !!opts.includeHidden
  const out = []
  for (const layer of layers) {
    if (!includeHidden && layer.visible === false) continue
    for (const it of items) {
      const lid = it.layerId || layers[0].id
      if (lid === layer.id) out.push(it)
    }
  }
  return out
}

function drawPattern(ctx, w, h, type, yStart = 0) {
  if (type === 'dots') {
    ctx.fillStyle = 'rgba(197,180,255,.16)'
    const off = yStart + 24
    for (let gx = 24; gx < w; gx += 28) for (let gy = off; gy < h; gy += 28) { ctx.beginPath(); ctx.arc(gx, gy, 1.15, 0, Math.PI * 2); ctx.fill() }
  } else if (type === 'grid') {
    ctx.strokeStyle = 'rgba(180,170,255,.075)'; ctx.lineWidth = 1
    for (let gx = 32; gx < w; gx += 32) { ctx.beginPath(); ctx.moveTo(gx, yStart); ctx.lineTo(gx, h); ctx.stroke() }
    for (let gy = yStart + 32; gy < h; gy += 32) { ctx.beginPath(); ctx.moveTo(0, gy); ctx.lineTo(w, gy); ctx.stroke() }
  } else if (type === 'lines' || type === 'cornell') {
    ctx.strokeStyle = 'rgba(180,170,255,.11)'; ctx.lineWidth = 1
    const top = type === 'cornell' && yStart === 0 ? h * 0.16 : yStart
    for (let gy = top + 44; gy < h; gy += 44) { ctx.beginPath(); ctx.moveTo(24, gy); ctx.lineTo(w - 24, gy); ctx.stroke() }
    if (type === 'cornell' && yStart === 0) {
      ctx.strokeStyle = 'rgba(180,170,255,.24)'; ctx.lineWidth = 1.6
      ctx.beginPath(); ctx.moveTo(0, top); ctx.lineTo(w, top); ctx.stroke()
      const vx = w * 0.28
      ctx.beginPath(); ctx.moveTo(vx, top); ctx.lineTo(vx, h); ctx.stroke()
      ctx.fillStyle = 'rgba(180,170,255,.28)'; ctx.font = '600 20px "Microsoft YaHei UI", sans-serif'
      ctx.fillText('线索 / 关键词', 20, top - 16); ctx.fillText('笔记', vx + 20, top - 16); ctx.fillText('总结', 24, h - 18)
    }
  }
}

// 题目批注顶部底图的显示矩形。旧页面没有 imgW/imgX 时保持铺满页宽，新页面按比例缩放并居中，避免长截图/竖图把书写区挤得很小。
export function bgTopRect(page, img) {
  const w = (page && page.w) || 1200, h = (page && page.h) || 560
  const nw = (img && img.naturalWidth) || w, nh = (img && img.naturalHeight) || h
  const ih = Math.max(40, Math.min(h, Number(page && page.imgH) || Math.min(h, w * nh / nw)))
  const hasW = page && Number(page.imgW) > 0
  const iw = hasW ? Math.min(w, Number(page.imgW)) : w
  const ix = page && page.imgX != null ? Math.max(0, Math.min(w - iw, Number(page.imgX))) : (w - iw) / 2
  const iy = page && page.imgY != null ? Math.max(0, Number(page.imgY)) : 0
  return { x: ix, y: iy, w: iw, h: ih }
}

export function drawPaper(ctx, page, opts = {}) {
  const w = page.w || 1200, h = page.h || 560
  ctx.save()
  ctx.fillStyle = '#121827'; ctx.fillRect(0, 0, w, h)
  const img = opts.bgImage
  if (page.bg && img && img.complete && img.naturalWidth) {
    if (page.bgMode === 'top') {
      // 题目批注模式：原题截图固定在顶部，下方扩展可书写的点阵区域
      const rect = bgTopRect(page, img)
      ctx.fillStyle = '#ffffff'; ctx.fillRect(rect.x, rect.y, rect.w, rect.h)
      ctx.drawImage(img, rect.x, rect.y, rect.w, rect.h)
      if (rect.w < w - 1) {
        ctx.strokeStyle = 'rgba(180,170,255,.28)'; ctx.lineWidth = 1.5
        ctx.strokeRect(rect.x, rect.y, rect.w, rect.h)
      }
      const splitY = rect.y + rect.h
      ctx.strokeStyle = 'rgba(180,170,255,.24)'; ctx.lineWidth = 1.5
      ctx.beginPath(); ctx.moveTo(0, splitY); ctx.lineTo(w, splitY); ctx.stroke()
      drawPattern(ctx, w, h, page.bgType || 'dots', splitY + 1)
      ctx.restore(); return
    }
    ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, w, h)
    const s = Math.min(w / img.naturalWidth, h / img.naturalHeight)
    const dw = img.naturalWidth * s, dh = img.naturalHeight * s
    ctx.drawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh)
    ctx.restore(); return
  }
  drawPattern(ctx, w, h, page.bgType || 'dots', 0)
  ctx.restore()
}

function smoothStroke(ctx, pts) {
  if (!pts || !pts.length) return
  ctx.beginPath()
  if (pts.length === 1) { ctx.arc(pts[0][0], pts[0][1], Math.max(0.5, ctx.lineWidth / 2), 0, Math.PI * 2); ctx.fill(); return }
  if (pts.length === 2) { ctx.moveTo(pts[0][0], pts[0][1]); ctx.lineTo(pts[1][0], pts[1][1]); ctx.stroke(); return }
  ctx.moveTo(pts[0][0], pts[0][1])
  for (let i = 1; i < pts.length - 1; i++) {
    const mx = (pts[i][0] + pts[i + 1][0]) / 2, my = (pts[i][1] + pts[i + 1][1]) / 2
    ctx.quadraticCurveTo(pts[i][0], pts[i][1], mx, my)
  }
  const last = pts[pts.length - 1]
  ctx.lineTo(last[0], last[1])
  ctx.stroke()
}

// 压感变宽度：压力信号变化明显时逐段调整线宽（圆头连接，笔锋更自然）
function hasVariablePressure(pts) {
  if (!pts || pts.length < 3) return false
  let min = 2, max = -1
  for (const p of pts) {
    const pr = p.length > 3 ? Number(p[3]) : 0
    if (pr <= 0) continue
    if (pr < min) min = pr
    if (pr > max) max = pr
  }
  return max > 0 && (max - min) > 0.08
}
function smoothPressureStroke(ctx, pts, baseWidth) {
  const widthAt = p => {
    const pr = p.length > 3 ? Number(p[3]) : 0
    const k = pr > 0 ? Math.max(0.18, Math.min(1, pr)) : 0.5
    return Math.max(0.6, baseWidth * (0.5 + k * 0.95))
  }
  if (pts.length === 1) { ctx.beginPath(); ctx.arc(pts[0][0], pts[0][1], widthAt(pts[0]) / 2, 0, Math.PI * 2); ctx.fill(); return }
  ctx.lineCap = 'round'; ctx.lineJoin = 'round'
  for (let i = 1; i < pts.length; i++) {
    const a = pts[i - 1], b = pts[i]
    const mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2
    ctx.beginPath()
    ctx.lineWidth = (widthAt(a) + widthAt(b)) / 2
    if (i === 1) { ctx.moveTo(a[0], a[1]); ctx.lineTo(mx, my) }
    else {
      const pa = pts[i - 2]
      const pmx = (pa[0] + a[0]) / 2, pmy = (pa[1] + a[1]) / 2
      ctx.moveTo(pmx, pmy)
      ctx.quadraticCurveTo(a[0], a[1], mx, my)
    }
    ctx.stroke()
  }
  const last = pts[pts.length - 1], prev = pts[pts.length - 2]
  const pmx = (prev[0] + last[0]) / 2, pmy = (prev[1] + last[1]) / 2
  ctx.beginPath(); ctx.lineWidth = widthAt(last)
  ctx.moveTo(pmx, pmy); ctx.lineTo(last[0], last[1]); ctx.stroke()
}

export function drawItem(ctx, it, photos) {
  if (!it) return
  ctx.save()
  if (it.type === 'photo') {
    const img = photos?.get(it.rel)
    if (img) ctx.drawImage(img, it.x, it.y, it.w, it.h)
    else {
      ctx.strokeStyle = '#ff879d'; ctx.strokeRect(it.x, it.y, it.w, it.h)
      ctx.fillStyle = '#ff879d'; ctx.font = '16px sans-serif'
      ctx.fillText('图片未加载', it.x + 6, it.y + 24, Math.max(1, it.w - 12))
    }
  } else if (it.type === 'stroke') {
    const tool = it.tool || 'pen'
    ctx.lineCap = tool === 'highlighter' ? 'round' : 'round'
    ctx.lineJoin = 'round'
    ctx.strokeStyle = it.color || '#f4f1ff'
    ctx.fillStyle = it.color || '#f4f1ff'
    ctx.lineWidth = it.width || 4
    if (tool === 'highlighter') { ctx.globalAlpha = it.opacity ?? 0.28; ctx.globalCompositeOperation = 'source-over' }
    else if (tool === 'pencil') {
      ctx.globalAlpha = it.opacity ?? 0.82
      smoothStroke(ctx, it.points)
      ctx.globalAlpha = (it.opacity ?? 0.82) * 0.35; ctx.lineWidth = Math.max(0.8, (it.width || 3) * 0.7)
      smoothStroke(ctx, (it.points || []).map(p => [p[0] + 0.9, p[1] - 0.7]))
      ctx.restore(); return
    } else ctx.globalAlpha = it.opacity ?? 1
    if (tool === 'pen' && hasVariablePressure(it.points)) smoothPressureStroke(ctx, it.points, it.width || 5)
    else smoothStroke(ctx, it.points)
  } else if (it.type === 'line') {
    ctx.strokeStyle = it.color || '#f4f1ff'; ctx.fillStyle = it.color || '#f4f1ff'; ctx.lineWidth = it.width || 4; ctx.lineCap = 'round'
    ctx.beginPath(); ctx.moveTo(it.x1, it.y1); ctx.lineTo(it.x2, it.y2); ctx.stroke()
    if (it.arrow) {
      const ang = Math.atan2(it.y2 - it.y1, it.x2 - it.x1), len = Math.max(12, (it.width || 4) * 3.4)
      ctx.beginPath(); ctx.moveTo(it.x2, it.y2)
      ctx.lineTo(it.x2 - len * Math.cos(ang - 0.42), it.y2 - len * Math.sin(ang - 0.42))
      ctx.lineTo(it.x2 - len * Math.cos(ang + 0.42), it.y2 - len * Math.sin(ang + 0.42))
      ctx.closePath(); ctx.fill()
    }
  } else if (it.type === 'rect') {
    ctx.strokeStyle = it.color || '#f4f1ff'; ctx.lineWidth = it.width || 4
    if (it.fill) { ctx.fillStyle = it.fill; ctx.fillRect(it.x, it.y, it.w, it.h) }
    ctx.strokeRect(it.x, it.y, it.w, it.h)
  } else if (it.type === 'ellipse') {
    ctx.strokeStyle = it.color || '#f4f1ff'; ctx.lineWidth = it.width || 4
    ctx.beginPath(); ctx.ellipse(it.cx, it.cy, Math.abs(it.rx), Math.abs(it.ry), 0, 0, Math.PI * 2)
    if (it.fill) { ctx.fillStyle = it.fill; ctx.fill() } else ctx.stroke()
  } else if (it.type === 'text') {
    const size = it.size || 32
    ctx.fillStyle = it.color || '#f4f1ff'
    ctx.font = `${it.bold ? '700 ' : ''}${size}px "KaiTi", "STKaiti", "Segoe Print", "Microsoft YaHei UI", sans-serif`
    ctx.textBaseline = 'alphabetic'
    const lines = String(it.text || '').split('\n')
    lines.forEach((line, i) => ctx.fillText(line, it.x, it.y + i * size * 1.22))
  }
  ctx.restore()
}

export function drawItems(ctx, items, opts = {}) {
  for (const it of items || []) drawItem(ctx, it, opts.photos)
  if (opts.selectedIds && opts.selectedIds.size) {
    const sel = (items || []).filter(it => opts.selectedIds.has(it.id))
    const b = boundsOfItems(sel)
    if (b) drawSelectionBox(ctx, b, opts.scale || 1)
  }
}

export function drawSelectionBox(ctx, b, scale = 1) {
  const pad = 6 / scale
  const x = b.x - pad, y = b.y - pad, w = b.w + pad * 2, h = b.h + pad * 2
  ctx.save()
  ctx.strokeStyle = '#b4a1ff'; ctx.lineWidth = 1.5 / scale; ctx.setLineDash([6 / scale, 4 / scale])
  ctx.strokeRect(x, y, w, h)
  ctx.setLineDash([])
  const hs = 9 / scale
  ctx.fillStyle = '#b4a1ff'
  for (const [hx, hy] of [[x, y], [x + w, y], [x, y + h], [x + w, y + h]]) {
    ctx.fillRect(hx - hs / 2, hy - hs / 2, hs, hs)
  }
  ctx.restore()
}

// 无限画布可在原纸张外书写。预览、适应窗口、导出和 AI 取图共享同一范围。
export function pageBounds(page) {
  const b = page.infinite && boundsOfItems(orderedItems(page))
  if (!b) return { x: 0, y: 0, w: page.w, h: page.h }
  const x = Math.min(0, b.x - 24), y = Math.min(0, b.y - 24)
  return { x, y, w: Math.max(page.w, b.x + b.w + 24) - x, h: Math.max(page.h, b.y + b.h + 24) - y }
}

export function photoPaths(page) {
  return [...new Set(orderedItems(page).filter(it => it.type === 'photo' && it.rel).map(it => it.rel))]
}

function paintPage(ctx, page, opts, b) {
  ctx.fillStyle = '#121827'
  ctx.fillRect(0, 0, ctx.canvas.width, ctx.canvas.height)
  const s = Math.min(ctx.canvas.width / b.w, ctx.canvas.height / b.h)
  ctx.setTransform(s, 0, 0, s, (ctx.canvas.width - b.w * s) / 2 - b.x * s, (ctx.canvas.height - b.h * s) / 2 - b.y * s)
  drawPaper(ctx, page, opts)
  drawItems(ctx, orderedItems(page), { ...opts, scale: s })
}

export function renderPageToCanvas(canvas, page, opts = {}) {
  if (!canvas || !page) return
  const ratio = opts.pixelRatio || Math.min(window.devicePixelRatio || 1, 2)
  const cw = opts.width || canvas.clientWidth || page.w, ch = opts.height || Math.round(cw * page.h / page.w)
  canvas.width = Math.round(cw * ratio); canvas.height = Math.round(ch * ratio)
  const ctx = canvas.getContext('2d')
  ctx.setTransform(1, 0, 0, 1, 0, 0); ctx.clearRect(0, 0, canvas.width, canvas.height)
  paintPage(ctx, page, opts, pageBounds(page))
}

export function pageToPng(page, bgImage, maxWidth = 1600, photos, crop = null) {
  const c = document.createElement('canvas')
  const b = crop || pageBounds(page)
  const scale = Math.min(crop ? 3 : 1.5, maxWidth / b.w, 2 * maxWidth / b.h)
  c.width = Math.max(1, Math.ceil(b.w * scale)); c.height = Math.max(1, Math.ceil(b.h * scale))
  const ctx = c.getContext('2d')
  paintPage(ctx, page, { bgImage, photos }, b)
  return c.toDataURL('image/png')
}

export function loadImage(src) {
  return new Promise((resolve, reject) => {
    if (!src) { resolve(null); return }
    const img = new Image()
    img.onload = () => resolve(img)
    img.onerror = () => reject(new Error('图片加载失败'))
    img.src = src
  })
}
