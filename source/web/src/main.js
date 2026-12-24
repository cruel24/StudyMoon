import { createApp } from 'vue'
import './styles/theme.css'
import 'katex/dist/katex.min.css'
import App from './App.vue'
import QuickAsk from './components/QuickAsk.vue'
import CaptureWindow from './components/CaptureWindow.vue'
import MathText from './components/MathText.vue'

const params = new URLSearchParams(window.location.search)
const isCapture = params.get('capture') === '1'

try {
  const ui = JSON.parse(localStorage.getItem('studymoon_v9_ui') || '{}')
  const theme = isCapture ? 'dark' : (ui.theme || 'dark')
  document.documentElement.dataset.theme = theme
  document.documentElement.classList.toggle('reduce-motion', !!ui.reducedMotion)
} catch (e) {
  document.documentElement.dataset.theme = 'dark'
}

const app = params.get('ask') === '1' ? createApp(QuickAsk, { standalone: true }) : createApp(isCapture ? CaptureWindow : App)
// V10.9-M：全局注册统一公式/上下标渲染组件，任何新界面直接写 <MathText :text="..." /> 即可
app.component('MathText', MathText)
app.mount('#app')