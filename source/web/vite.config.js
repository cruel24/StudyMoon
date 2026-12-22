import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const rootDir = path.dirname(fileURLToPath(import.meta.url))

// V10.9-M：只在发布构建注入严格 CSP；开发服务器保留 HMR 能力。
const releaseCsp = [
  "default-src 'self'",
  "script-src 'self'",
  "style-src 'self' 'unsafe-inline'",
  "img-src 'self' data: blob: https://media.studymoon.local",
  "font-src 'self' data:",
  "media-src 'self' blob: https://media.studymoon.local",
  "connect-src 'self'",
  "worker-src 'self' blob:",
  "object-src 'none'",
  "base-uri 'none'",
  "form-action 'none'",
  "frame-src 'none'"
].join('; ')

const releaseCspPlugin = {
  name: 'studymoon-release-csp',
  apply: 'build',
  transformIndexHtml(html) {
    return html.replace('</title>', '</title>\n    <meta http-equiv="Content-Security-Policy" content="' + releaseCsp + '">')
  }
}

export default defineConfig({
  base: '/app/',
  plugins: [vue(), releaseCspPlugin],
  resolve: {
    alias: { '@': path.resolve(rootDir, 'src') }
  },
  server: { port: 5183, strictPort: false, host: '127.0.0.1' },
  preview: { port: 5184, strictPort: false, host: '127.0.0.1' },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    assetsDir: 'assets',
    target: 'es2020',
    cssCodeSplit: false,
    chunkSizeWarningLimit: 2500,
    sourcemap: false
  }
})