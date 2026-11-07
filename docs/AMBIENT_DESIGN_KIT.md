# Ambient Capsule 设计包落地（2026-11-06）

原件保留在 `design/HoverHub_Ambient_Capsule_Design_Kit/HoverHub_Ambient_Capsule/`。这是用户提供的设计参考，采用其原生素材和布局意图，没有运行压缩包中的任何安装脚本，也没有将 demo.html 替换成应用。

## 审查与复用

继续使用现有 WPF、透明 no-activate 主窗口、HudPresentation、HudMorphCoordinator、GSMTC MediaService、组件库和 8111 读取器。原先音乐源名直接渲染自 notice.Source，详情复用通用通知历史模板；此前已分离为 MusicSessionState 和专用音乐卡片，本轮继续完善，未重新写媒体栈。

白块不能仅凭图片确定唯一根因。本轮继续保留透明宿主、圆角可见裁剪和统一 HWND，使用原主题的 Tooltip/ProgressBar 模板，不添加 WebView、实时模糊、动态噪点或窗口外的大面积阴影。

## 修改文件与行为

- `src/HoverHub.App/Assets/Ambient/`：保留包内 SVG 和 tokens.json。`AmbientDesign.cs` 将三枚基础图标转为缓存、冻结的 WPF DrawingImage；动效时间读取嵌入 token。ambient-grain.svg 保留为设计素材，不执行 SVG turbulence 滤镜。
- `App.xaml`、`MainWindow.xaml`：应用低饱和深色 token、Segoe UI Variable 后备字体、10px 控件圆角、细边框与静态轻微顶光；音乐进度槽放到胶囊内部。
- `UnifiedHud.cs`、`CapsuleHover.cs`、`UnifiedHudCommands.cs`、`CapsuleNotifications.cs`：继续同一容器插值，215ms 预览、310ms 详情、235ms 收回、150ms 内容过渡；鼠标进入延迟 220ms、离开宽限 320ms。显式详情保持到关闭，其他通道延迟兑现；进入游戏等安全条件可收回。固定自定义尺寸仍保留。
- `NotificationPulse.cs`、`PulseAppearance.cs`、`PulseRendering.cs`：事件描边只做 480ms 透明度淡出，无沿边绕圈、无分段伪进度。结束停表，用户主动开启的屏幕边缘提示也使用同样短暂柔光。旧圈数等配置兼容保留，相关无效 UI 控件隐藏；颜色、亮度、启用和屏幕边缘开关仍可用。
- `MusicPresentation.cs`、`CapsuleProgress.cs`：164px 媒体详情、40px 封面后备区、28px 操作热区、可访问名称。暂停原位更新操作，不重新交叉淡化整张卡片；切歌继续交叉过渡。无有效时长则不显示进度或时间。compact 音乐进度在文字区内部，不绘制在外框或整个背景上；CPU 等数据的原有进度样式仍可配置。
- `WarThunderDisplay.cs`、`WarThunderDataPanel.cs`：胶囊按排序选择最多三个可读状态，窄尺寸进一步减为一到两项；原始字段和未校准方向/速度只在详情与诊断显示。无效负转速／弹药／非负物理量不当作正常数值，垂直速度、迎角等合法负值不被一概删除。组件库、配置与拖拽重排继续使用。
- `Preferences.cs`、`Appearance.cs`：默认进度配色随设计更新，保存迁移版本；用户显式配置的尺寸、模块、顺序、透明度等保留。
- `tests/HoverHub.MorphChecks/Program.cs`：增加设计包检查，并更新原始字段仅详情和音乐内部进度槽的验收。

## 检查

- `--ambient-kit`：token 对齐、嵌入原生 SVG、无位移描边、480ms 后停表、显式详情保持、新消息延迟兑现。
- `--island`：10 次连续切歌、5 条消息、单 HWND、展开中断与反向、悬停、收回、游戏摘要、不激活、音乐暂停原位更新、切歌与会话退出。
- `--capsule-progress`：滚动阅读后再倒计时、CPU/内存百分比、独立音乐内部进度、无效数据隐藏、颜色及开关。
- `--tile-gallery`：点击添加、原始字段仅详情、拖拽重排、字号持久化、飞机/地面配置隔离、胶囊最多三个安全字段、无效转速过滤。

以上为隔离数据目录内的原生 UI 构造检查，不发送播放器操作或游戏输入。未实测独占全屏兼容、跨不同 DPI 的物理显示器切换、真实游戏帧率及 RWR 告警识别；原有实验截图源和 Ghost 仍默认关闭。
