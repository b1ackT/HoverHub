0.13 更新：以 [胶囊与独立通知](CAPSULE_INTERACTION.md) 为准。通知已分离主胶囊，加入悬停微型 HUD；以下为历史记录。

# 统一 HUD 与可中断形变（0.10.1）

## 改动结果

常规消息、音乐换曲、本地视频音量与状态事件，均由 MainWindow 原有 ShellBorder 呈现。移除了 InformationOverlayWindow 与 AmbientEdgeWindow；不再用通知窗口轮流模拟形变。网页、文件诊断与主动启动的模拟雷达仍是各自的功能窗口，不承载常规通知。

待机沿用原有微型入口／胶囊／歌词／HUD 数据；新事件在同一个原生 HWND 内变形。主面板已经展开时，通知作为同一外壳顶部的内容出现，保留下方控制；超过可用高度时压缩控制区滚动视口。详情直接在 HUD 中延展，并支持返回、固定和标为已读。

## 状态、优先级与计时

- InformationCenter 继续维护来源规则、忽略策略、200 条历史和未读；摘要替换不会删除消息记录，滞留结束不把消息自动标为已读。
- HudPresentation 只维护音乐、消息、音量和状态通道的最新值，没有动画 FIFO。重要消息优先级 100，音量 70，普通消息 60，音乐 50，状态 40，操作结果 10。每个通道只有一项；过期项移除，低优先级只有仍有效时才可恢复显示。
- 连续切歌覆盖音乐通道并重置其滞留，默认遵循现有音乐来源规则的 6 秒。中途的歌曲仍可在历史中找到，但不会排队弹出。音乐／音量／状态仅最新一项保留瞬时未读，超时清除其瞬时标记；消息未读需明确处理。
- 逻辑呈现区分 Idle、Music、Message、Volume、Expanded、AmbientGlow；目标状态与当前视觉值独立。主动详情和固定详情不会因原通知计时结束而突然消失。
- 原 `information.settings --visible 1..5` 参数保留兼容校验，实际始终一个主容器，返回状态 `visible=1`、`queued=0`；多条内容在详情和历史中聚合查看。

## 动画实现

HudMorphCoordinator 统一接管原窗口的 Width、Height、Left、Top、Opacity、自定义 VisualCorner 及背景／描边颜色。新目标到达时先读取当前动画有效值，再替换时钟；完成回调以 generation 校验，旧回调不能提交过时尺寸。原状态刷新中“相同尺寸也无动画重算”的路径已移除，避免后台采样把动画提前切到终点。

| 动作 | 默认时序 |
| --- | --- |
| 待机 → 通知、通知内部尺寸调整 | 220ms，极轻的单次 BackEase 尺寸响应 |
| 通知 → 待机 | 内容先淡出 65ms，外壳再收缩 210ms，总计约 275ms |
| 消息内容切换 | 140ms，纵向轻移与交叉淡入淡出 |
| 曲目内容／封面切换 | 160ms，横向轻移与交叉淡入淡出 |
| 首次进入时内容 | 比外壳晚约 55ms 渐入 |
| 反向退避 | 130ms，快速 Ease-out，立即替换普通形变 |

圆角和透明度使用单调 Ease-out，不跟随尺寸的轻微回弹；收缩使用 Ease-in-out。位置与尺寸使用一致进度维持中心锚点，边缘模式维持侧边停靠；屏幕工作区不足时会做边界约束。尺寸、圆角、颜色、透明度和内容切换均可中断，不先复位或等待旧动画完成。

内部元素不做整体 ScaleTransform。文字字号与封面尺寸保持固定，由外壳裁剪揭示内容。内容中断时捕获当前混合结果作为出场层，再过渡到最新内容，最多两个图层；不会创建一串待播放的卡片。模块切换、待机／完整控制面板切换同样保留旧画面过渡。

音乐封面从播放器提供的 [SMTC Thumbnail](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmediaproperties) 读取，不额外抓取图片网站。请求校验会话、标题和歌手，最多 2MiB、3 秒超时；切歌取消旧请求，封面解码为小图并保留最近 8 项。播放器不给缩略图或读取失败时保留音乐图标，迟到的旧封面不能覆盖新曲目。媒体元数据变化期间合并刷新，只保留一次尾随读取，避免旧读取结果抢先呈现。

## 边缘模式和兼容

原有未读余辉、专注延迟、自由／受限光标判定、靠近摘要、停留详情和退避状态机继续使用。呈现由同一主 HUD 负责：主 HUD 移到边缘并收为细光标，再由当前形态扩展到摘要和详情，返回时按同一路径退避。主面板已展开时保留控制面板，避免自动通知把设置窗口挪走。

余辉状态给同一 HWND 开启鼠标穿透；摘要、详情恢复按钮交互，持续保持 NOACTIVATE。整屏边缘流光仍是用户可选的纯装饰层，不负责显示消息内容。隐藏工具会恢复内部待机几何，继续保留托盘；通知几何与自动移动不会覆盖用户保存的布局位置。

减少动画使用原有“动效”开关以及 Windows 客户区动画偏好。另增“HUD 低性能模式”：停止此模块的形变、快照与交叉混合，继续使用同一个容器。普通静止状态没有持续高帧率重绘；动画由 WPF 时钟运行，不增加模糊、大片阴影或新的渲染依赖。

## 使用与验证

默认启用共享式呈现，无需再开启一个“融合”开关。偏好页可关闭动效或开启 HUD 低性能模式；环境模式仍按原有开关选择。

```powershell
.\hover.ps1 hud.presentation.status
.\hover.ps1 hud.preview --type music --title '原创歌曲' --body '原创歌手' --seconds 6
.\hover.ps1 hud.preview --type message --title '消息摘要' --body '消息内容' --seconds 6
.\hover.ps1 hud.detail --value on
.\hover.ps1 hud.detail --value off
.\hover.ps1 hud.performance --value on
```

`hud.preview` 只发布本机预览，不控制真实播放器。可加 `--cover` 指定不超过 2MiB 的本地图片。真实换曲来自现有 SMTC 观察器；本地视频音量已经接入统一通道，**尚未新增 Windows 主音量监听器**。系统性能数据继续使用原有待机 HUD，其他状态提供者可调用同一信息入口。

自动检查：

```powershell
dotnet run --project tests/HoverHub.Checks -c Release
dotnet run --project tests/HoverHub.MorphChecks -c Release
dotnet run --project tests/HoverHub.UiChecks -c Release
.\tests\Smoke-Information.ps1
.\tests\Smoke-SystemNotifications.ps1
```

MorphChecks 在真实 WPF 窗口中执行 10 首带原创封面的合成曲目连切、5 条连续消息、尺寸中断／反向、圆角中间值、详情返回、收缩中再展开、边缘详情与退避、两种减少动画模式；检查同一 HWND、无新增通知窗口、图层上限、最新封面未被淘汰、静止时钟结束与前台激活计数。另回归原有歌词、HUD、流光、诊断、透明度和托盘，Windows 静音测试通知使用真实通知监听链路。

合成曲目验证不等于网易云真实连续切换 10 首已验收；各播放器封面可用性仍以它实际提供的元数据为准。真实游戏焦点、独占全屏和混合 DPI 兼容仍需游戏实测。战雷仍仅模拟及字段诊断，DSH 仍未实际接入。

打包支持 `Package-HoverHub.ps1 -OutputDirectory <目录>`，默认仍为工作区 dist。当前 E 盘空间紧张，0.10 自包含运行包生成于 `%LOCALAPPDATA%\HoverHub\packages`，未删除旧版本。

窗口测试通过内部隔离目录运行，不写日常布局与信息历史；原生产路径行为不变。展开的轻微回弹只用于宽高都不缩小的情况，所有缩小和极窄边缘退避都用单调曲线，避免负宽度越界。


## 0.10.1 尺寸终态修复

复现了通知目标高度 164、实际 HWND/WPF 高度仍 44 的半展开现象。动画结束时逐项移除 Width/Height 时钟会受到原生 WM_SIZE 旧尺寸反馈影响；现于时钟清除后一次同步实际双轴尺寸，并在布局完成后更新 WPF 与原生裁剪。该同步不移动、不改变 Z 序、不激活窗口，完成回调保留 generation 校验。

本次只运行相关检查 `dotnet run --project tests/HoverHub.MorphChecks -c Release -- --clipping`，没有进行全量验收。检查直接比较目标尺寸、WPF 实际尺寸、原生尺寸及两种裁剪；停止每秒状态刷新后测试边缘展开／重定向／退避、160×40、680×40、200×200、1000×120、自适应宽度连续变化及无动画终态，避免一秒刷新掩盖问题。
