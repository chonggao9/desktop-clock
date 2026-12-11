# DesktopClock

轻量级 Windows 原生桌面时钟与效率悬浮组件（C# / WPF，基于系统内置 .NET Framework 4.8.1 编译，零额外运行时依赖）。

## 主要特性

- **NTP 毫秒级校时**：原生 UDP 123 客户端，支持阿里云 / Windows / pool.ntp.org 多源校时，本地偏差超过 1 秒自动标黄提示
- **多时区与天气胶囊**：支持自定义主时钟城市、多城市时区切换，以及基于 Open-Meteo 的指定城市实时天气与明日预报
- **效率工具**：内置倒计时 / 番茄钟（统计当日专注次数与时长）、日常与日期倒数目标、农历显示
- **三合一便签区**：
  - **待办**：支持 `HH:mm` 行内定时提醒（气泡通知 + 提示音 + 闪烁）、误删 5 秒撤销
  - **草稿**：多行自由记事，自动持久化
  - **微软便签**：安全只读同步本地 Microsoft Sticky Notes（`plum.sqlite`）
- **极客体验**：多屏感知贴边自动隐藏、CPU/内存/网速监控条、鼠标穿透锁定、3 套主题配色（科技蓝 / 暗黑极简 / 浅色纸质）、3 档视图模式（简洁 / 标准 / 完整）

## 快捷键

- `Ctrl + Alt + L`：切换鼠标穿透锁定
- `Ctrl + Alt + N`：极速记事（自动展开并聚焦便签区，`Esc` 保存并恢复锁定状态）
- `Ctrl + 滚轮`：调节窗口透明度

## 本地编译

使用 Windows 自带 MSBuild（C# 5 兼容语法）：

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "DesktopClock.csproj" /p:Configuration=Release /v:minimal
```

编译产物位于 `bin\Release\DesktopClock.exe`，配置文件保存于 `%LocalAppData%\DesktopClock\config.json`。
