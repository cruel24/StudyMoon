// 极简 PDF 生成器：把每页画板的 JPEG 位图封装为单页 A4（自适应横竖）PDF，无第三方依赖
function strBytes(s) {
  const out = new Uint8Array(s.length)
  for (let i = 0; i < s.length; i++) out[i] = s.charCodeAt(i) & 0xff
  return out
}
function dataUrlToBytes(dataUrl) {
  if (!dataUrl || typeof dataUrl !== 'string') throw new Error('图片数据为空')
  const comma = dataUrl.indexOf(',')
  const b64 = comma >= 0 ? dataUrl.slice(comma + 1) : dataUrl
  if (!/^[A-Za-z0-9+/=\s]*$/.test(b64)) throw new Error('图片 base64 数据格式不正确')
  const bin = atob(b64)
  const out = new Uint8Array(bin.length)
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i)
  return out
}
function concatChunks(chunks) {
  let total = 0
  for (const c of chunks) total += c.length
  const out = new Uint8Array(total)
  let off = 0
  for (const c of chunks) { out.set(c, off); off += c.length }
  return out
}
function pad10(n) { return String(n).padStart(10, '0') }

/**
 * @param {Array<{dataUrl:string,width:number,height:number}>} images JPEG dataURL 页面列表
 * @returns {string} base64 编码的 PDF
 */
export function jpegPagesToPdfBase64(images) {
  const chunks = []
  let length = 0
  const offsets = [0] // 1-based object offsets
  const push = (u8) => { chunks.push(u8); length += u8.length }
  const pushStr = (s) => push(strBytes(s))

  pushStr('%PDF-1.4\n')
  push(new Uint8Array([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]))
  const beginObj = (num) => { offsets[num] = length; pushStr(`${num} 0 obj\n`) }
  const endObj = () => pushStr('\nendobj\n')

  const n = images.length
  const kids = images.map((_, i) => `${3 + i * 3} 0 R`).join(' ')

  beginObj(1)
  pushStr('<< /Type /Catalog /Pages 2 0 R >>')
  endObj()

  beginObj(2)
  pushStr(`<< /Type /Pages /Kids [${kids}] /Count ${n} >>`)
  endObj()

  const A4 = { w: 595.28, h: 841.89 }
  images.forEach((img, i) => {
    const pageNum = 3 + i * 3, contentNum = pageNum + 1, imgNum = pageNum + 2
    const iw = Math.max(1, Math.round(img.width)), ih = Math.max(1, Math.round(img.height))
    const landscape = iw >= ih
    const pw = landscape ? A4.h : A4.w, ph = landscape ? A4.w : A4.h
    const s = Math.min(pw / iw, ph / ih)
    const dw = iw * s, dh = ih * s, ox = (pw - dw) / 2, oy = (ph - dh) / 2
    const content = `q ${dw.toFixed(2)} 0 0 ${dh.toFixed(2)} ${ox.toFixed(2)} ${oy.toFixed(2)} cm /Im0 Do Q`

    beginObj(pageNum)
    pushStr(`<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${pw.toFixed(2)} ${ph.toFixed(2)}] /Resources << /XObject << /Im0 ${imgNum} 0 R >> >> /Contents ${contentNum} 0 R >>`)
    endObj()

    beginObj(contentNum)
    pushStr(`<< /Length ${content.length} >>\nstream\n${content}\nendstream`)
    endObj()

    const jpeg = img.bytes || dataUrlToBytes(img.dataUrl)
    beginObj(imgNum)
    pushStr(`<< /Type /XObject /Subtype /Image /Width ${iw} /Height ${ih} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${jpeg.length} >>\nstream\n`)
    push(jpeg)
    pushStr('\nendstream')
    endObj()
  })

  const xrefPos = length
  const totalObjs = 2 + n * 3
  let xref = `xref\n0 ${totalObjs + 1}\n0000000000 65535 f \n`
  for (let i = 1; i <= totalObjs; i++) xref += `${pad10(offsets[i] || 0)} 00000 n \n`
  xref += `trailer\n<< /Size ${totalObjs + 1} /Root 1 0 R >>\nstartxref\n${xrefPos}\n%%EOF`
  pushStr(xref)

  const bytes = concatChunks(chunks)
  let bin = ''
  const step = 0x8000
  for (let i = 0; i < bytes.length; i += step) bin += String.fromCharCode.apply(null, bytes.subarray(i, i + step))
  return btoa(bin)
}

export function normalizePngBase64(dataUrl) {
  return dataUrl.slice(dataUrl.indexOf(',') + 1)
}