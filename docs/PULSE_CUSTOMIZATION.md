# 自定义边缘流光（0.4.1）

0.8.0 更新：默认以完整圈数／趟数和每圈秒数控制，圈数 1–20、每圈 0.5–8 秒；新增双侧下行／上行及屏幕边缘附属开关。旧 duration 命令保留总时长解释。下面为初版记录，当前行为见 [0.8 流光说明](INFORMATION_AND_ANALYSIS.md)。

偏好页“边缘流光”提供自动提示开关、“测试流光”和“恢复默认”。展开“自定义颜色与效果”可选择预设颜色，或用 RGB 滑杆自定义颜色，并调整亮度、线宽、时长、流光长度及圈数。全部控件使用鼠标，不需要激活文字输入框。

| 参数 | 范围 | 默认值 |
| --- | --- | --- |
| 颜色 | RGB 任意颜色 | #7AA7FF |
| 亮度 | 10–100% | 100% |
| 线宽 | 1–8 DIP | 3 DIP |
| 持续时间 | 0.5–8 秒，总时长 | 2.4 秒 |
| 流光长度 | 边缘周长的 5–60% | 25% |
| 圈数 | 1–5 | 2 |

新增较宽、较低亮度的描边和整圈底线，让流光更明显。没有使用窗口透明、背景模糊或永久循环动画。普通事件在已有流光播放期间合并，不反复延长时长；测试按钮可立即重新开始一次预览。动画结束或窗口隐藏后停止。

独立开关只影响自动提示，关闭后仍可点击测试。总动效关闭或 Windows 关闭客户端动画时停止全部流光，测试按钮不可用并显示原因。“测试流光”不改变这些开关，也不发送系统通知。0.5.0 已接入 Windows 新通知源，详见 SYSTEM_NOTIFICATIONS.md；另有独立“发送系统通知测试”按钮，用于验证真实链路。

滑杆变化停止 300 ms 后自动保存；立即点击测试、换颜色、切换开关或退出时提交待保存的数值。配置保存在 layout.json 的 NotificationPulse，旧配置没有该字段时采用新默认值。

CLI 示例：

```powershell
.\hover.ps1 ui.pulse.style --color '#35E6D0' --brightness 100 --width 4 --duration 3000 --trail 30 --laps 2
.\hover.ps1 ui.pulse
.\hover.ps1 ui.pulse.style --enabled off
.\hover.ps1 ui.pulse.reset
```

`ui.pulse.style` 支持只提交部分字段；无效请求整体拒绝。隐藏面板或动效关闭时 `ui.pulse` 返回明确失败，不会返回“已测试”却没有实际效果。`system.status` 的 appearance.pulseStyle 和 pulseActive 可用于检查。

验证包含核心参数范围／JSON 默认值、真实命令通道中的设置保存重启与自动终止，以及直接触发实际 WPF 滑杆和按钮的 UI 检查。UI 检查不等于人工鼠标或游戏内验收。

```powershell
. .\Use-HoverDotNet.ps1
dotnet run --project tests/HoverHub.UiChecks -c Release
```

该检查需要先退出 HoverHub，会备份并恢复布局文件，生成的 PNG 位于 artifacts/pulse-ui。
