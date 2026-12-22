import { mockCall, mockAssetUrl } from './mock.js'

const wv = typeof window !== 'undefined' && window.chrome && window.chrome.webview ? window.chrome.webview : null
export const isHost = !!wv
const pending = new Map()
const listeners = new Set()
let seq = 0

if (wv) {
  wv.addEventListener('message', (e) => {
    let data = e.data
    if (typeof data === 'string') { try { data = JSON.parse(data) } catch (err) { return } }
    if (!data || typeof data !== 'object') return
    if (data.id != null && pending.has(data.id)) {
      const p = pending.get(data.id); pending.delete(data.id)
      if (data.error) p.reject(new Error(data.error)); else p.resolve(data.result)
      return
    }
    if (data.event) listeners.forEach(fn => { try { fn(data) } catch (err) { console.error(err) } })
  })
}

export function onHostEvent(fn) { listeners.add(fn); return () => listeners.delete(fn) }

export function call(method, params = {}, timeout = 30000) {
  if (!wv) return mockCall(method, params)
  return new Promise((resolve, reject) => {
    const id = ++seq
    const timer = setTimeout(() => {
      if (pending.has(id)) { pending.delete(id); reject(new Error('操作超时：' + method)) }
    }, timeout)
    pending.set(id, {
      resolve: (v) => { clearTimeout(timer); resolve(v) },
      reject: (e) => { clearTimeout(timer); reject(e) }
    })
    try { wv.postMessage(JSON.stringify({ id, method, params })) }
    catch (err) { pending.delete(id); clearTimeout(timer); reject(err) }
  })
}

export function assetUrl(rel) {
  if (!rel) return ''
  if (/^(data:|https?:|blob:)/i.test(rel)) return rel
  if (!wv) return mockAssetUrl(rel)
  const name = String(rel).replace(/^assets\//, '').split('/').map(encodeURIComponent).join('/')
  return 'https://media.studymoon.local/' + name
}

// 开发/测试时模拟宿主事件
export function emitLocalEvent(evt) { listeners.forEach(fn => fn(evt)) }

export const host = {
  dragWindow() { if (wv) call('dragWindow').catch(() => {}) },
  minimize() { if (wv) call('minimize').catch(() => {}) },
  toggleMaximize() { if (wv) call('toggleMaximize').catch(() => {}) },
  closeWindow() { if (wv) call('closeWindow').catch(() => {}) },
  closeCapture() { if (wv) call('captureClose').catch(() => {}) }
}