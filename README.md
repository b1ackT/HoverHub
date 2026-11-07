0.19.1：修复地面自身地图漏画队友；Ghost与Minimap统一蓝色三角队友、返回的源红色圆点、未分类灰点。设施不当载具；历史模式不补画接口没有返回的敌方位置。

2026-11-07 更新：Soft UI × Fluent Minimal 统一胶囊、内容测量驱动的连续形变、独立 GSMTC 媒体适配与播放器切换；修正歌词滚动裁剪和音乐展开时的空白尺寸。8111 组件支持中文解释、原始字段搜索与条件字段保留；维修剩余时间已通过本机实测确认，字段暂缺时显示“暂无数据”，不删除组件或伪造倒计时。

实现依据、窗口 A/B 实验和验证范围见 [渲染与形变交付](docs/RENDER_MORPH_DELIVERY.md)、[媒体会话](docs/MEDIA_SESSION_ADAPTER.md)、[8111 字段含义与维修实测](docs/WAR_THUNDER_FIELD_MEANINGS.md)。本轮检查见 [提交验证记录](docs/UPDATE_20261107.md)。以下保留历史版本说明。

当前版本 0.20.0：主胶囊通知、读完再倒计时、同步通知流光、音乐与性能进度条、独立颜色的横线/背景覆盖、逐模块拖动编辑，以及悬停和动画优化。新增本机邮箱验证码（Gmail/QQ/163）、截图小地图红色候选附加源、ThunderSkill公开存档、地图教学与连杀条件提示。

使用说明：[胶囊交互](docs/CAPSULE_INTERACTION.md)、[进度条](docs/CAPSULE_PROGRESS.md)、[邮箱验证码](docs/MAIL_CODES.md)、[玩家战绩](docs/PLAYER_STATS.md)、[地图教学](docs/MAP_GUIDES.md)、[连杀提示](docs/TEAM_STREAKS.md)。截图源默认关闭，需要手动框选小地图；公开战绩可能是旧存档，连杀预警不是实际载具生成确认。真实邮箱与对局仍需要配置后核验。

0.19：新增可选战雷 Copilot 首版：本地语音、受控 DeepSeek 点评／问答、Windows 凭据保存 Key、可选本地 Push-to-Talk、同胶囊字幕和独立模拟回放。默认关闭。[使用与验证](docs/COPILOT.md)。

当前更新 0.18：新增本地狗牌系统，记录本人新增玩家击毁／击落战报，按昵称筛选、显示重复击杀次数、重启保留和导出完整记录。战雷页可修改本人完整游戏名和开关记录；首次连接只建立基线，不补计旧战报。StatShark目前直连及代理均403，暂未集成战绩查询。

0.17：新增独立Minimap，使用游戏地图底图与同源对象，可和Ghost并存、独立尺寸／拖动定位。Ghost窗口内Ctrl＋滚轮调整地图尺度，向上放大，保留穿透与无焦点。

当前更新 0.16：战雷模块按 air / tank 分别显示飞行／地面仪表。飞机胶囊显示 IAS 与高度，详情含 Mach、过载、爬升、燃油及各发动机字段；可开启飞机地图雷达浮窗。Ghost 尺寸上限800，支持范围滑条和原有拖动定位。仅显示接口地图对象，不伪造机载搜索／锁定数据。

0.15：8111 数据归入“战雷 / War Thunder”模块，胶囊、悬停微型 HUD、完整数据页共享同一采集器；包含原始仪表、地图参数与最近战报。连接与雷达设置也已归入此模块。

0.14.3：雷达坐标采样目标10Hz、元信息独立最高2Hz；移动时最高约60fps平滑绘制，静止停止高频定时器。只插值真实观测，不外推。当前8111离线，实机频率可在下次运行用 radar.status.refresh 核对。

当前 0.14：新增 8111 实时自身数据及用户已核对的当前试驾目标源、Ghost／相对近距、中文本人击杀过滤与去重。见 [实测与使用](docs/WAR_THUNDER_8111.md)。[Copilot分析](docs/planned/War_Thunder_Copilot_Feasibility.md) 仅文档，没有语音或模型接入。

当前 0.13：紧凑预设包含宽度、高度和字号；胶囊悬停打开微型 HUD，点击进入完整面板。边缘提示与独立通知卡共存，都不改变数据胶囊布局。详见 [交互说明](docs/CAPSULE_INTERACTION.md)。

以下为历史版本说明。

当前 0.12：数据与通知同时保留；窄胶囊一行、宽胶囊最多两行，字号随空间适配，歌词独立滚动。摘要隐私不再隐藏主动详情。系统通知详情提供 Windows 原通知／回复入口；胶囊内直接发送尚未实现（监听接口不提供第三方回复动作）。

# HoverHub

Windows 游戏中使用的后台控制中心。新工程独立实现，Desktop Hunter 源码位于 `desktop-hover-reference`，仅作参考。

## 当前可运行内容（0.11）

- 石墨灰、冷蓝强调的无边框面板，使用 `WS_EX_NOACTIVATE` 和 `MA_NOACTIVATE`；全部自有窗口支持 20–100% 不透明度，默认 100%。
- 微型入口（88×32 DIP）、胶囊（200×40 DIP）、展开面板（宽 340 DIP）三种形态。
- 音乐、视频、动态、偏好按模块展开；180 ms 尺寸过渡和一次性边缘流光，可关闭动效。
- 边缘流光可自定义 RGB 颜色、亮度、线宽、长度、时长和圈数，偏好页提供测试按钮与默认恢复；说明见 [自定义流光](docs/PULSE_CUSTOMIZATION.md)。
- 原生区域裁剪配合 WPF 分层透明窗口实现圆角与全窗口透明度，不使用背景模糊。
- 显示、隐藏、紧凑模式、拖动、位置保存；Ctrl+Alt+H 显隐，Ctrl+Alt+J 收起。
- 布局编辑：拖边缘或角点自定义长宽，拖中间移动，支持保存、取消和默认恢复；三种形态分别保存尺寸。
- 当前用户、当前桌面会话的 Named Pipe 命令通道及独立 CLI。
- 系统媒体会话列表，针对具体会话播放、暂停、上一曲、下一曲。
- 网易云歌词开关（默认关闭）：读取客户端本地播放队列中的歌曲 ID，直接获取网易云原文与翻译；加入本机 3.1.42 特定构建的只读原生进度适配，独立开关，无有效进度时显示全文。详见 [网易云歌词](docs/NETEASE_LYRICS.md)。
- HUD 实时上下行网速、FlClash 策略组／节点／上次延迟；文字溢出滚动、胶囊自适应长度分别设开关。详见 [网络 HUD](docs/HUD_NETWORK.md)。
- 按需打开 WebView2 悬浮网页，提供 Bilibili、直播、抖音、Pixiv 和 X 入口，网页媒体控制、当前 Pixiv／X 图片下载队列和记录。详见 [网页与下载](docs/WEB_MEDIA.md)。
- 本地视频显示、播放暂停、前后跳转、独立音量；使用 Windows 系统解码器。
- 整机 CPU、系统物理内存、网速和 FlClash 节点分别可选；胶囊支持滚动歌词、媒体标题、HUD 或组合，音乐页可选择优先播放器。
- 文件占用诊断：查询 PID、程序路径和访问冲突，选择使用者后请求正常关闭或确认强制结束，随后刷新。0.7.1 恢复 Explorer 删除占用提示的 Hook 联动开关，详见 [文件释放修复](docs/FILE_RELEASE_FIX.md)。
- 前台窗口事件计数、工具意外激活计数与主动桌面输入计数。
- 特定应用 PID／同可执行文件多进程 CPU、工作集、私有提交及最近 120 个采样趋势；HUD 可按宽度、项目顺序自动取舍，并加入所选应用数据。
- 基础／重要／忽略三级信息，共享 HUD 聚合摘要、优先级与最新值切换、可调滞留、来源规则、音乐换曲和本机历史；系统通知正文默认关闭，显式开启后可进入历史。
- 流光按完整圈数／趟数和每圈秒数运行，新增双侧向下／向上及全屏边缘附属开关；全部自有界面圆角比例可调。见 [0.8 使用与验证](docs/INFORMATION_AND_ANALYSIS.md)。
- 命令结果记录、错误日志、单实例启动和布局保存。
- Windows 新通知接入信息分层：支持权限检查、独立开关、真实通知测试；默认只读身份／时间及应用来源，正文需显式开启。隐藏后保留托盘图标，左键恢复，右键打开偏好或退出。详见 [系统通知与托盘](docs/SYSTEM_NOTIFICATIONS.md)。

未接入：分段视频下载、Ugoira 转换、通知回复、聊天发送适配、窗口收纳和通用窗口 Shell Hook；Explorer 删除占用 WinEvent 联动已实现。DSH／DeepSeek 接入仅有 [可行性评估](docs/DSH_FEASIBILITY.md)，未安装或实际接入。平台登录后的下载仍需用户验收。

## 0.11 模块化胶囊

偏好页“胶囊模块”可逐项添加、移除、排序数据，而非选择内容预设；每项单独设置字号倍率、占列数和名称显示。胶囊加宽会放大字号，足够宽后自动分列，也可指定列数；支持自动内容高度和固定高度滚动。

原有 CPU、内存、网络、节点、应用占用、歌词数据继续复用，旧选择只迁移一次。操作说明与相关检查见 [模块化胶囊](docs/CAPSULE_MODULES.md)。

## 统一 HUD 与连续形变（沿用 0.10）

常规通知、切歌提示、本地视频音量与状态事件复用原主 HUD，不再创建独立信息胶囊或边缘信息窗口。支持可中断的尺寸／圆角／位置／颜色／透明度过渡、曲目与封面交叉淡入淡出、聚合消息和原位详情。历史保留全部记录，呈现只保留每通道最新值，避免旧歌曲排队。

验证与使用见 [统一 HUD 说明](docs/UNIFIED_HUD.md)。低性能模式及减少动画均受支持；播放器不给封面时保留图标，Windows 主音量监听器尚未接入。

## 环境交互与模拟雷达（沿用 0.9）

偏好页可开启边缘余辉、来源聚合、专注延迟、靠近摘要／停留详情、全局免打扰；Ctrl+Alt+K 主动查看。默认不开启靠近触发，锁鼠游戏建议使用快捷入口。未读状态独立于提示滞留，支持按来源标记已读并重启恢复。

新增 24 秒 War Thunder Ghost Radar 模拟回放、Ghost TTL、近距迟滞、击杀去重与可选音效，以及本机 8111 字段诊断。**真实敌方雷达和击杀未接入**，不能用模拟预览作为实战功能。详见 [环境与雷达接入说明](docs/AMBIENT_AND_RADAR.md)。

## 构建与启动

需要 Windows 10 2004 或更新系统及 .NET 10 SDK；网页模块另需 Edge WebView2 Runtime。当前环境为 Windows 11 26200，真实游戏实测尚待完成。

```powershell
.\Start-HoverHub.ps1
```

启动脚本会构建全部项目。面板不请求前台激活；隐藏后用 Ctrl+Alt+H 或 CLI 恢复。如果快捷键被其他应用占用，面板会提示。

```powershell
.\hover.ps1 system.status
.\hover.ps1 system.capabilities
.\hover.ps1 media.status
.\hover.ps1 media.pause --session <media.status返回的ID>
.\hover.ps1 video.open --path 'D:\Videos\sample.mp4'
.\hover.ps1 video.seek --seconds 10
.\hover.ps1 video.volume --value 25
.\hover.ps1 overlay.hide
.\hover.ps1 overlay.show
.\hover.ps1 ui.mode --value micro
.\hover.ps1 ui.mode --value capsule
.\hover.ps1 ui.module --value video
.\hover.ps1 ui.motion --value off
.\hover.ps1 ui.metrics --value on
.\hover.ps1 app.exit
```

CLI 返回 JSON：0 成功、1 命令失败、2 连接或参数错误。`media.*` 未指定 session 时使用 Windows 当前媒体会话，指定 ID 时不会降级成操作另一个会话。

点击胶囊摘要或右侧箭头展开，拖动左侧线条图标移动。展开后拖动左上标题移动，右上箭头收起；退出入口在偏好页。`Ctrl+Alt+J` 保留用户选择的微型／胶囊入口。

流光由新系统通知和部分操作结果触发，`ui.pulse` 预览一次提示；默认持续 2.4 秒后停止。HUD 文字仅在溢出、显示且允许动效时滚动。

本地视频加载命令的成功表示加载请求已提交。能否播放要查看面板或 `system.status` 的 `video.ready`；不支持的格式会显示解码错误。网页播放依赖 Edge WebView2 Runtime，关闭网页时不保留浏览器窗口。

## 验证

```powershell
dotnet build HoverHub.sln -c Release
dotnet run --project tests/HoverHub.Checks -c Release
python tests/make_video_fixture.py artifacts/test-video.avi
.\tests\Smoke-HoverHub.ps1 -VideoPath .\artifacts\test-video.avi
```

协议检查覆盖真实管道往返、异常客户端恢复、无效长度、截断消息、命令校验、取消及有界记录。

桌面冒烟测试需要先退出运行中的 HoverHub；它会启动独立测试实例，检查原生窗口属性、命令、可选视频解码及单实例行为，最后关闭实例。完整结果与限制见 [实现状态](docs/IMPLEMENTATION_STATUS.md)。

0.2 界面实现与已知边界见 [界面改版记录](docs/UI_REDESIGN.md)。

运行 `.\Package-HoverHub.ps1` 可生成自带运行时的 Windows x64 开发预览 ZIP，包内运行 `HoverHub.App.exe`，CLI 为 `hover.exe`。可选 `-FrameworkDependent` 生成需要 .NET 10 Desktop Runtime x64 的精简包。

布局编辑入口在偏好页，使用说明见 [布局编辑](docs/LAYOUT_EDITING.md)。开发脚本优先使用项目上级目录 `.dotnet` 中的便携 SDK，其次使用系统 dotnet。

焦点实测：让记事本或游戏处于前台，点击面板按钮、收起展开、拖动、播放视频；使用 CLI 查看 `focus.overlayActivations`。该计数记录事件而非仅比较操作前后。它不证明游戏输入隔离，也不证明所有游戏兼容。

没有调用 `SetForegroundWindow` 恢复焦点的逻辑，也不模拟全局键鼠。当前普通快捷键仍可能被部分游戏同时识别，FPS 锁鼠与独占全屏需要单独实测。

网页默认不激活；用户明确开启“输入模式”后可输入或登录，会切换焦点，另计为主动激活。文件诊断为可输入的桌面窗口，显式打开后允许激活。关闭输入模式后请手动切回游戏。真实游戏鼠标／焦点兼容尚未验收。

## 本地数据

`%LOCALAPPDATA%\HoverHub\layout.json` 保存布局和偏好，`diagnostics.log` 保存诊断错误并轮换。网页资料位于 `WebView`，图片下载记录位于 `downloads.json`，图片保存到用户下载目录下的 HoverHub。操作记录保留最近 100 条于内存。焦点日志不记录其他窗口标题；没有自建远程服务或遥测，歌词和网页会访问相应平台。

## 工程结构

```text
src/HoverHub.Core       命令、结果、记录、传输协议
src/HoverHub.App        不激活面板、Win32、媒体、视频
src/HoverHub.Cli        CLI 客户端
tests/HoverHub.Checks   无外部测试框架的协议与集成检查
```
