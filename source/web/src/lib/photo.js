import { call } from './bridge.js'

export async function photoCanvas(blob) {
  if (!blob?.size || blob.size > 64 * 1024 * 1024) throw new Error('照片为空或超过 64 MB')
  // 原文件由资料库另存。识别和提问使用校正相机方向并限制尺寸的副本。
  let bitmap
  try {
    bitmap = await createImageBitmap(blob, { imageOrientation: 'from-image' })
  } catch { throw new Error('无法读取照片，请换用有效的 JPG、PNG、WebP 或 BMP 文件') }
  try {
    const scale = Math.min(1, 3200 / Math.max(bitmap.width, bitmap.height))
    const canvas = document.createElement('canvas')
    canvas.width = Math.max(1, Math.round(bitmap.width * scale))
    canvas.height = Math.max(1, Math.round(bitmap.height * scale))
    const ctx = canvas.getContext('2d', { alpha: false })
    ctx.fillStyle = '#fff'
    ctx.fillRect(0, 0, canvas.width, canvas.height)
    ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
    return canvas
  } finally { bitmap.close() }
}

export async function savePhoto(file) {
  if (!/\.(?:png|jpe?g|bmp|webp)$/i.test(file.name || '') && !/^image\/(?:png|jpeg|bmp|webp)$/i.test(file.type || '')) {
    throw new Error('仅支持 JPG、PNG、WebP 或 BMP 照片')
  }
  const canvas = await photoCanvas(file)
  const png = canvas.toDataURL('image/png')
  const dataUrl = png.length <= 3800000 ? png : canvas.toDataURL('image/jpeg', 0.94)
  const res = await call('saveDataUrl', { dataUrl, ext: dataUrl === png ? '.png' : '.jpg' }, 60000)
  if (!res?.rel) throw new Error(res?.error || '未能保存照片')
  return res.rel
}

export async function askAboutQuestion(text, rel, source, stillCurrent = () => true) {
  let image = ''
  if (rel) {
    const data = await call('readAssetBase64', { rel }, 30000)
    if (!data?.dataUrl) throw new Error(data?.error || '图片无法读取，请重新插入或移除图片')
    image = data.dataUrl
  }
  if (!stillCurrent()) return
  window.dispatchEvent(new CustomEvent('studymoon-ask', { detail: { text, image, rel, source } }))
}
