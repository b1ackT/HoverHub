# 外部媒体会话适配与绑定（2026-11-06）

本轮沿用 WPF 和 Ambient Capsule，不新增音频引擎或媒体解码库。参考 [MediaPlayerUI.NET](https://github.com/mysteryx93/MediaPlayerUI.NET) 的可替换媒体 Host、MVVM 和数据绑定组织方式，复用现有 WPF Button、Image、ProgressBar、UserControl 及 HudMorphCoordinator。该项目的 MPV／NAudio 播放 Host 不是读取系统外部会话所必需，本轮没有引入。未复制其源代码。

## 分层

- `IMediaSessionAdapter.cs`：独立会话接口、不可变 MediaState 快照；不引用 WPF 视图，不向 UI 暴露 WinRT session 对象。
- `GsmtcMediaSessionAdapter.cs`：承接原 MediaService 的 GSMTC 实现。稳定 ID 绑定实际 session；读取元数据、播放状态、时间轴、缩略图及实际控制能力。关闭会话不再呈现，元数据读取失败但会话仍有效时保留可控的降级状态。
- `MediaSessionViewModel.cs`：INotifyPropertyChanged 和 ICommand。标题／歌手／封面／进度／控件能力通过绑定更新，控制在接受后等待源端状态，不乐观伪造播放状态。
- `MusicCardView.xaml`：复用的 Compact／Preview／Expanded 原生控件。控制中心卡片、HUD 预览和详情共享同一 ViewModel；紧凑胶囊的媒体／歌手模块和播放操作也绑定相同会话。歌词模块及自定义数据布局继续保留。
- `MusicPresentation.cs`：协调会话 VM 和现有主 HUD 生命周期。更新属性不重建控制中心整列表；消失的会话取消封面任务、禁用命令并释放 VM。通知历史、游戏信息和本地视频各自独立。

## 能力与一致性

播放中只在 CanPause 或 CanToggle 可用时启用主操作；非播放时按 CanPlay／CanToggle 判断。上一曲和下一曲按各自能力动态变化。既通过 ICommand.CanExecute 禁用按钮，也在适配层发送前再次读取实际能力，防止 UI 快照过期；显式会话 ID 消失时返回失败，不改向其他播放器。

GSMTC 能力定义见 [微软 PlaybackControls 文档](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionplaybackcontrols)。本 UI 的进度为只读显示，不将不支持的拖动进度或系统会话音量伪装成可用操作。

封面任务按会话和歌曲代次隔离，切歌／退出取消旧请求；超时、无封面或无效图像使用原生矢量后备图。96px 解码在后台完成后冻结，旧请求即使忽略取消也不能覆盖新歌。适配层读图结束再次核对会话与标题／歌手／专辑。控制请求限时 3 秒，晚到结果不污染下一首歌曲。

无效时长、负位置、非有限值或明显失效时间轴隐藏进度与时间。暂停时间不递增，真实状态事件驱动元数据和能力更新，1Hz 按可见需求刷新时间轴，5 秒轮询保留为源端漏事件时的补充。会话优先级沿用已验证策略：用户偏好中正在播放者 → 当前正在播放者 → 其他正在播放者 → 暂停会话回退；支持手动选择。

## 验证

`dotnet run --project tests/HoverHub.MediaChecks`：独立 FakeAdapter；覆盖播放中但仅支持 Play、Toggle-only、能力变化原位更新、命令显式 session、暂停进度、无效元数据与进度、多个源、封面晚到／缓存、旧命令结果隔离、三级布局和源退出禁用。没有向真实播放器发送测试操作。

`MorphChecks --isolated --island`：实际主 HUD 集成，连续切歌／消息、中断与反向、暂停不重建卡片、详情、退出及 no-activate。

构造测试不能保证每个播放器都完整发布 GSMTC 信息；浏览器／网易云等播放器缺少元数据、封面或能力时按实际报告降级。
