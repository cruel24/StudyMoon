# 安全策略

## 支持的版本

仅最新发布版本接收安全更新。

## 报告漏洞

请**不要**在公开 Issue 中披露漏洞细节。请通过 GitHub 仓库的私密漏洞报告（Security → Report a vulnerability / Security Advisories）提交，并尽量附上复现步骤与影响范围。我们会在 7 天内确认收到，并在修复发布后公开致谢。

## 安全设计摘要

- **密钥存储**：AI 服务商 API Key 使用 Windows DPAPI（CurrentUser 作用域）加密后再写入 SQLite，读取时在内存中解密；旧明文会自动迁移。
- **WebView2 加固**：发布版禁用 DevTools、浏览器快捷键、自动填充、手势缩放与 Host Objects；拒绝所有权限请求与下载；主框架仅允许 `https://app.studymoon.local`，子框架仅允许应用与媒体虚拟主机；外链仅允许 `https://` 并交给系统浏览器打开；`WebMessageReceived` 只接受应用页面来源的消息。
- **内容安全策略**：发布构建注入严格 CSP：`default-src 'self'`、`script-src 'self'`、`object-src 'none'`、`frame-src 'none'`、`base-uri 'none'`、`form-action 'none'` 等。
- **本地网关**：每次启动生成随机 32 字节令牌，仅宿主携带；校验 Origin，未授权请求返回 403，并附加 `X-Content-Type-Options: nosniff` 等响应头。
- **网络请求**：远程接口强制 HTTPS（仅回环地址允许 HTTP）、禁止 URL 内嵌用户名密码、禁止自动重定向、启用 TLS 1.2、限制响应体大小。
- **文件写入**：资源图片扩展名白名单与 64 MB 上限，防止路径穿越；备份恢复的 ZIP 解压拒绝 `../` 与绝对路径、文件数超过 40000、单文件超过 1 GB 或总解压超过 4 GB。
- **学习场景识别**：只在本机读取前台窗口进程名 / 标题与浏览器地址栏 URL，不读取网页正文、输入内容、浏览历史、Cookie 或密码，不监听键盘，也不上传识别结果；可在设置中随时关闭。

## 已知限制

- 发布的可执行文件未使用受信任证书做 Authenticode 签名；对外分发前建议自行签名，并用发布页的 `SHA256SUMS.txt` 校验完整性。
- 笔记正文、错题与画板数据未整体加密，依赖 Windows 账户、磁盘权限与本地备份保护；高敏感内容建议启用 BitLocker 等系统级磁盘加密。
- DPAPI 密文绑定当前 Windows 用户，换电脑或换用户恢复备份后需要重新填写 API Key。