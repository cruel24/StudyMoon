// KaTeX trust 白名单：不整体放开 trust，按命令/协议收敛；未列出的 trust 上下文一律 false
// - \href / \url：仅 http/https/mailto/相对路径/锚点，拒绝 javascript:/data:/vbscript:/file:/blob:
// - \htmlClass：仅安全标识符词元；\htmlId / \htmlStyle / \htmlData 不放开
// - \includegraphics：仅 data:image/* 或同源相对路径
const DANGER_SCHEME_RE = /^(javascript|data|vbscript|file|blob):/i
const TRUST_URL_RE = /^(https?:|mailto:|#|\/|\.?[A-Za-z0-9_.-])/i
const TRUST_TOKEN_RE = /^[A-Za-z][A-Za-z0-9_-]*$/
// 图片仅放行 raster 位图（png/jpeg/gif/webp/bmp/x-icon/avif）或同源相对路径；
// svg+xml 等非 raster data: 不放行，外链与 file:// 拒绝
const TRUST_IMG_RE = /^(data:image\/(png|jpe?g|gif|webp|bmp|x-icon|avif);|\/[^/])/i

function safeUrl(url) {
  const u = String(url || '')
  if (DANGER_SCHEME_RE.test(u)) return false
  return TRUST_URL_RE.test(u)
}

export function katexTrustPolicy(ctx) {
  if (!ctx || !ctx.command) return false
  switch (ctx.command) {
    case '\\href':
    case '\\url':
      return safeUrl(ctx.url || '')
    case '\\htmlClass':
      return TRUST_TOKEN_RE.test(ctx.class || '')
    case '\\includegraphics':
      return TRUST_IMG_RE.test(ctx.url || '')
    case '\\htmlId':
    case '\\htmlStyle':
    case '\\htmlData':
      return false
    default:
      return false
  }
}

export const trustPolicy = katexTrustPolicy
