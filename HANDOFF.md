# 继续开发说明

当前版本：HoverHub 0.8.0，Windows / .NET 10 / WPF。

0.8.0 已完成应用占用分析、HUD 宽度取舍／顺序配置、整体圆角比例、完整圈数／趟数流光与全屏边缘开关、分层信息／SVG 小胶囊／音乐换曲／多条排队／滞留／本机历史。详情 docs/INFORMATION_AND_ANALYSIS.md。新命令为 process.*、ui.hud.fit/item/order、ui.corners、information.*，PulseStyle 原 record 保持兼容，新增时序／屏幕／样式偏好存于 Preferences。

InformationCenter（Core）维护 200 条；重要消息展示时才开始计时，隐藏时不提升新队列，重启历史不重播。正文默认不读，information.content 显式开启；独立 information.store 控制本机信息历史。Source SystemNotificationService 新增 details 事件，旧计数接口仍保留；Core NotificationTracker 新增 ObserveNew。信息小胶囊和全屏光效都注册焦点跟踪，屏幕光效 HWND 含 WS_EX_TRANSPARENT／NOACTIVATE。每个屏幕按自己的完整时钟结束，主胶囊结束不提前关闭其他屏幕。

19 项核心检查、真实 WPF 屏幕可见像素／穿透样式／方向／有限周期、信息与真实负载进程冒烟、历史及规则／圆角／HUD 顺序／圈数重启恢复、Windows 通知实链路和旧布局视频回归已通过。最终自包含包为 dist/ 下 0.8.0。DSH 仅查阅官方公开资料并完成 docs/DSH_FEASIBILITY.md，没有安装、读取用户 DSH 凭据、调用模型或自动上传。建议优先本机 DSH 桥接指定会话，普通 DeepSeek 网页需独立浏览器适配；工期为估计。

0.7.1 优先修复文件释放：占用程序下拉选择、正常关闭、确认后强制结束、目标文件占用再验证、PID+FILETIME 双重身份校验、关键进程与自身保护、结束后刷新。恢复原项目 WinEvent + Shell 选择 + UI Automation 的 Explorer 删除占用联动；附属诊断窗口跟随原提示显隐／移动／关闭，不替代系统重试或执行删除。当前用户配置已开启联动，新安装默认关闭。真实独立测试进程结束／锁释放、Hook 开关、附属窗口生命周期测试见 docs/FILE_RELEASE_FIX.md；真实 Explorer 删除端到端仍待用户验收。

原后续需求记录见 docs/NEXT_INFORMATION_FEATURES.md，已由 0.8.0 完成，保留作需求对照；DSH 已澄清为 DeepSeek Harness，仍仅分析。

0.7.0 新增全部自有窗口不透明度、无边框 HUD／网页／本地视频、网页纯内容模式。网页改为 WebView2CompositionControl 以支持内容透明与浮动工具，普通 HTML5 播放已复测；DRM 视频不支持，可能比原生浏览器帧率低。系统 HUD 已改成 GetSystemTimes 整机 CPU 和 GlobalMemoryStatusEx 物理内存，可分别开关；胶囊可选歌词、媒体标题、HUD 或组合；音乐页可选具体会话优先，重启按应用恢复，暂停退出后回退正在播放的媒体。

Desktop 部分仅移植文件占用诊断：参考用户项目 E:\project\desktop-hover-reference（GitHub b1ackT/Desktop-hover，bc3f320），Restart Manager + 删除访问探测，不移植结束进程、删除或 Explorer 自动监听。动态页打开可激活的桌面诊断窗口，跟随全局不透明度，支持路径、拖入、刷新、停止和复制。真实子进程锁定／释放测试通过，详情 docs/UI_MEDIA_DIAGNOSTICS.md。

本轮已真实连通 FlClash localhost:9090，读出策略组和节点、历史延迟，单次测速成功；网易云正在播放时进度与 250 ms 时钟均持续前进。17 项核心检查、实际 WPF 原创歌词滚动、透明度／保存／恢复、诊断窗口和原有托盘检查通过。后续仍需真实游戏、DRM 替代路径、多屏和不同歌曲换歌／拖动验收。后文 0.6 及更早条目为历史记录，以本段与 0.7 文档为准。

已实现不激活悬浮窗、微型/胶囊/展开三种形态、媒体控制、本地视频、CLI、布局保存与编辑。

0.6.0：网易云特定 cloudmusic.dll 构建的只读原生进度适配与独立开关；本机实际读出歌曲 ID／暂停进度／时长。HUD 加入物理网卡速率、FlClash 仅本机控制接口适配、策略组选择／历史延迟／单次测速、溢出滚动与胶囊自适应长度按钮。本机网卡重复过滤已修正为 1 个；用户选择自行开启 FlClash External Controller，截至验证仍关闭，真实节点／延迟未联调。

新增按需 WebView2 独立悬浮网页窗口，视频模块有 B站、直播、抖音、Pixiv、X；明确输入模式才激活，默认不激活，隐藏退出输入模式。网页媒体控制通过真实 HTML5 本机媒体冒烟测试。Pixiv／X 登录入口已渲染；当前作品／帖子图片下载队列及记录已实现，但登录后的下载需用户实测。分段视频和 Ugoira 转换未实现。详见 docs/HUD_NETWORK.md、docs/WEB_MEDIA.md。Microsoft.Web.WebView2 包版本 1.0.4314.35，需要本机 WebView2 Runtime。

0.5.0 接入 Windows 系统新通知 → 自定义流光。只读取通知 ID 和创建时间，不读取或保存正文；启动基线忽略旧通知，删除和重复快照不会触发。提供监听开关、权限状态、真实静音系统通知测试。本机 Windows 11 实测 Allowed，未打包事件订阅不可用时采用 2 秒轮询，真实通知到流光的端到端检查通过。
新增 H 托盘图标：隐藏保留、左键恢复、右键显示/隐藏、偏好、退出。隐藏新通知不会弹回面板，恢复后补播流光；已修复显示首帧过早播放导致漏播的问题。测试会建立 HoverHub 自己的开始菜单快捷方式和 AppUserModelId，用于真实系统测试通知。详见 docs/SYSTEM_NOTIFICATIONS.md。

0.4.1 新增边缘流光自定义和测试按钮：颜色（预设或 RGB）、亮度、线宽、时长、流光长度、圈数、独立自动提示开关，设置自动保存。默认 3 DIP、2.4 秒、25% 长度、两圈，增加柔光描边。“测试流光”不发送系统通知，0.5.0 的独立系统通知测试会发送真实通知。详见 docs/PULSE_CUSTOMIZATION.md。

新增“网易云歌词”开关，默认关闭。只跟随 cloudmusic.exe 系统媒体会话，从本地 webdata/file/playingList 唯一匹配歌曲 ID，再直接请求 music.163.com 的歌词接口，支持原文和翻译。未接入第三方歌词库。
本机网易云 3.1.42 未通过 SMTC 提供有效时间轴，0.6.0 已加入匹配构建的原生只读时间轴，不匹配构建退回全文；真实连续播放／换歌跟随尚待人工验收。详见 docs/NETEASE_LYRICS.md。

布局编辑入口在偏好页，拖中间移动、拖边缘缩放，支持保存、取消和默认恢复。三种形态分别保存尺寸，共用位置；默认展开高度自动按内容调整，自定义后固定。详见 docs/LAYOUT_EDITING.md。

本机 .NET 10 便携 SDK 位于 E:\project\.dotnet，启动、CLI、桌面测试和打包脚本会优先使用。未改系统 PATH。

运行：`./Start-HoverHub.ps1`。
构建：`dotnet build HoverHub.sln -c Release`。
协议检查：`dotnet run --project tests/HoverHub.Checks -c Release`。
打包：`./Package-HoverHub.ps1`，默认自带运行时。可选 `-FrameworkDependent`。

Release 编译、16 项核心检查、系统通知端到端测试和既有桌面冒烟已通过。tests/HoverHub.UiChecks 验证实际 WPF 控件和托盘菜单回调。系统通知测试命令为 ./tests/Smoke-SystemNotifications.ps1，需通知访问已获授权；测试会发送两条 HoverHub 静音系统通知，验证可见流光、隐藏托盘、恢复补播、未读确认和关闭停止。
已检查应用自身渲染。桌面自动化工具未列出悬浮窗口，实际鼠标拖拽、游戏交互和多屏混合 DPI 仍待人工验收；编辑位置按主显示器工作区校正。

完整设计见 PROJECT_DESIGN.md，现状与限制见 README.md、docs/UI_REDESIGN.md。
源码包不含编译缓存、二进制产物、测试媒体或旧项目参考副本。GitHub 上传未执行。
