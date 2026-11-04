param([switch]$FrameworkDependent, [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Use-HoverDotNet.ps1')
$projectRoot = $PSScriptRoot
$packageName = if ($FrameworkDependent) { 'HoverHub-v0.20.0-framework-dependent' } else { 'HoverHub-v0.20.0-win-x64' }
$outputPath = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) $packageName
$selfContained = -not $FrameworkDependent
dotnet build (Join-Path $projectRoot 'HoverHub.sln') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
dotnet publish (Join-Path $projectRoot 'src\HoverHub.App\HoverHub.App.csproj') -c Release -r win-x64 --self-contained $selfContained -o $outputPath --nologo
if ($LASTEXITCODE -ne 0) { throw 'App publish failed.' }
dotnet publish (Join-Path $projectRoot 'src\HoverHub.Cli\HoverHub.Cli.csproj') -c Release -r win-x64 --self-contained $selfContained -o $outputPath --nologo
if ($LASTEXITCODE -ne 0) { throw 'CLI publish failed.' }
@'
HoverHub 0.20.0 胶囊通知、进度条与逐模块拖动编辑

0.20：主胶囊与通知卡、边缘提示共同显示消息；长文字读完再倒计时，通知流光同步剩余进度。进度条支持横线、背景覆盖或同时显示，独立颜色。逐模块拖动宽度/字号，修复悬停缩窄、Minimap退出不隐藏，减少动画重复排版。新增Gmail/QQ/163本地邮箱验证码读取，授权码由用户在设置填写。

包含战雷截图小地图红色候选附加源（默认关闭，需手动校准；并非隐藏敌人识别）、ThunderSkill公开存档战绩、手动绑定地图教学和连杀条件提示。连杀提示是启发式条件判断，不代表实际飞机或核弹生成；正式局阵营需要可靠标注。详见源码docs目录。真实对局与真实邮箱需要用户配置后验证。

0.19.1：修复地面自身模式漏画队友。Ghost／Minimap共享蓝三角、源红色圆点与未分类灰点；出生点／据点等设施不计作单位。历史模式不补画接口未返回的敌人。

0.19：新增可选战雷Copilot：本地语音、受控DeepSeek点评与问答、Windows凭据保存Key、可选本地PTT、同胶囊字幕与模拟回放。默认关闭，战雷页展开设置。旧版不会自动退出；需要使用新版时自行切换。

0.18：狗牌系统记录本人新增玩家击毁／击落，本地持久保留、筛选与JSONL导出。战雷页可设置完整游戏名。StatShark访问403，暂未集成。

0.17：独立Minimap地图底图／对象，独立尺寸和位置；Ghost窗口内Ctrl＋滚轮缩放地图尺度，保留鼠标穿透。

0.16：空地分型飞行仪表，飞机地图雷达浮窗开关，Ghost整体尺寸160–800和地图范围2%–100%缩放；原位置自定义保留。

0.15：主面板“战雷 / War Thunder”数据模块，胶囊摘要→悬停微型HUD→完整仪表页。连接／雷达／音效归入同页，原始仪表、地图参数与战报可展开。

0.14.3 刷新：坐标采样目标10Hz，状态／击杀独立最高2Hz；移动最高约60fps平滑绘制，静止停止高频动画。低性能4Hz、不插值；不外推隐藏位置。状态命令可查询实际采样率。

0.14：8111 实时自身遥测＋当前已核对试驾目标／Ghost／相对近距；中文本人击毁过滤、去重和原有音效配置，连杀起点不明标 ?。试驾映射不自动启动、不视为正式局许可。Copilot 仅可行性文档，未接语音或云模型。

当前版：一行预设 280×40／13号，两行预设 320×56／12号，关闭自动宽度。悬停胶囊 180ms 展开微型 HUD，移开收回，点击打开完整面板。屏幕边缘提示与独立信息卡同时保留，均不改变数据胶囊尺寸和位置。
以下部分为历史功能说明，若有冲突以本段与源码 docs/CAPSULE_INTERACTION.md 为准。

偏好页“环境交互”默认关闭；启用后提供聚合未读、边缘余辉、专注延迟、可选靠近／停留、全局免打扰。Ctrl+Alt+K 主动查看。锁鼠游戏建议关闭靠近触发。
“战雷 Ghost Radar”仅有 24 秒模拟场景、可选音效和 8111 字段诊断，未接入真实敌方雷达或击杀。
本机探查 8111 暂不可用；实际游戏与多屏兼容仍待验收。

运行 HoverHub.App.exe。默认 win-x64 包已包含运行时。
文件夹名带 framework-dependent 的精简包需要 .NET 10 Desktop Runtime x64。
Ctrl+Alt+H 显示/隐藏；Ctrl+Alt+J 收起/展开。
拖动标题栏移动。面板退出按钮关闭程序。
默认胶囊入口，点击右侧箭头展开。偏好页可以切换微型入口、动效和性能摘要。
偏好页“边缘流光”可开关自动提示，点击“测试流光”立即预览。
展开“自定义颜色与效果”可调整 RGB 颜色、亮度、线宽、时长、流光长度和绕行圈数，自动保存。
默认流光已加粗、加长并加上柔光描边，播放 2.4 秒后停止。
“测试流光”只预览效果；“发送系统通知测试”会发送一条真实的静音 Windows 通知。
偏好页“连接系统通知”可绑定 Windows 新通知与流光；首次可能需要系统授权。
仅新通知触发，启动前旧通知不会重播。默认读取 ID、时间和应用来源，正文读取默认关闭，可在信息分层设置中显式开启。
数据始终保留在上方，通知在下方独立区域提示／展开；常规消息、音乐、音量与状态复用通知区域，忽略来源不提醒。音乐每个播放器选择只更新最新曲目，封面交叉淡入淡出。
信息按优先级与每通道最新值呈现，一个主 HUD，不排队播放过时歌曲；所有消息仍保留历史。尺寸、圆角、位置、颜色与内容过渡可中断；详情在原位延展。低性能模式和关闭动效均可用。
摘要隐私只遮住被动预览，主动详情显示已授权读取的标题与正文；系统通知详情有“Windows 原通知／回复”入口，打开通知中心，在应用原卡片回复。尚未实现胶囊内直接发送，未提供回复的原通知无法回复。
本机信息历史默认保存最近 200 条到 information-history.json；开启正文后正文也可能保存于此，不上传。
流光默认按 1–20 个完整圈数／趟数运行，每圈 0.5–8 秒；提供双侧顶端向下、底端向上和屏幕边缘附属开关。
屏幕光效窗口鼠标穿透、不激活，有限时长后关闭；不保证覆盖游戏独占全屏。
隐藏后保留 H 托盘图标，左键恢复，右键可显示/隐藏、打开偏好或退出。
隐藏时收到通知不弹回窗口，恢复后显示待处理流光。退出会移除托盘图标。
偏好页的“编辑微型 / 编辑胶囊 / 编辑展开”进入布局编辑。
拖中间移动，拖边缘或角点调整长宽；✓ 保存，× 取消，↺ 恢复默认尺寸。
三种形态分别保存尺寸，位置共用；编辑时隐藏会取消未保存的修改。
偏好页“网易云歌词”开关默认关闭；开启后读取网易云本地播放队列，按歌曲 ID 从网易云取得原文和翻译。
客户端提供有效播放进度时可显示同步句；未提供时显示全文，并明确提示。
网易云 3.1.42.205594 已加入特定 DLL 构建的只读原生进度适配，可单独关闭；其他构建无进度时退回全文。没有第三方歌词源。
偏好页可分别显示整机 CPU、系统物理内存、网速和 FlClash 节点。
偏好页“胶囊模块”可逐项添加、移除、排序 CPU、内存、上下行、节点、延迟、应用占用、媒体、歌词、时间和未读；每项可设字号倍率、占列数及名称显示。旧内容预设已由模块列表取代；音乐页仍可选优先播放器。
模块设置提供“一行 · 18号”(40 高度)、“两行 · 16号”(64 高度) 和“自动行数”预设；高度与配套字号一起保存，仍可手动微调。
自动模式窄胶囊一行，达到 480 DIP 后最多两行；字号受可用高度限制，只显示按顺序能容纳的模块，歌词在独立模块内滚动。可限制每行容量和选择固定高度。
圆角比例 0–100% 从直角到原有圆角，可作用于自有窗口和控件。
动态页“特定应用 CPU / 内存分析”可选择 PID、单实例或同可执行文件合计，显示 CPU、工作集、私有提交和 120 个采样趋势。
应用数据可加入 HUD；目标退出／PID 身份变化后停止采样。共享工作集可能重复计算，受限进程可能读取不完整。
全部自有窗口支持 20–100% 不透明度，默认 100%，支持一键恢复，重启保存。
HUD、网页视频与图片使用无边框外观，网页纯内容模式右上角“⋯ 工具”恢复工具栏，边缘可缩放。
动态页提供文件占用诊断桌面窗口（会取得焦点），可输入、选择、拖入文件／目录，查询使用者与访问状态。
查询后可选择占用程序，先请求正常关闭，或确认后强制结束，再刷新文件状态；未保存内容可能丢失。
结束前校验文件占用关系、PID 与启动时间；不结束自身或 Windows 关键进程，不自动提权。
动态页“Explorer 删除占用联动”开关恢复 Hook 机制，附着于系统文件正在使用提示旁；释放后仍使用系统原来的重试。
工具本身不执行删除；目录最多 10000 文件，目录句柄／权限等可能造成结果不完整。
FlClash 需用户开启仅本机 External Controller；HUD 自动读取连接配置，不更改代理设置。
显示所选策略组的节点和上次测速，提供刷新与单次测速；规则模式下不同网站可能使用不同策略组。
视频页提供 Bilibili、直播、抖音、Pixiv、X 悬浮网页入口，需要 Microsoft Edge WebView2 Runtime。
网页窗口按需创建，关闭后释放。合成渲染支持透明度与浮动工具，可能降低视频帧率，不支持受保护 DRM 视频。
键盘搜索、登录需手动开启输入模式，该模式会取得前台焦点。
支持网页媒体播放暂停和前后跳转；内嵌跨域播放器和部分站点可能只能使用网页内控制。
具体 Pixiv 作品页、X 帖子页可保存当前图片到用户“下载\HoverHub”，带串行队列与最近记录。
账号登录由用户完成，网页资料独立保存在本地。分段视频下载和 Ugoira 转换尚未实现。
展开后音乐、视频、动态、偏好分别显示。退出位于偏好页。

命令行使用 hover.exe：
  hover.exe system.status
  hover.exe video.open --path "D:\Videos\sample.mp4"
  hover.exe overlay.show
  hover.exe ui.mode --value micro
  hover.exe ui.module --value video
  hover.exe app.exit

当前包含不激活面板、系统媒体控制、本地视频、网页、图片下载、网络 HUD、命令接口与诊断。
平台登录后的图片下载尚需用户实测。聊天、窗口收纳、通用回复和退出后的后台监听尚未实现。
完整说明见源码 README.md；本包不代表已通过游戏兼容测试。
DeepSeek Harness／DeepSeek 网页仅完成可行性与难度分析，没有实际接入或自动上传。
'@ | Set-Content -LiteralPath (Join-Path $outputPath '使用说明.txt') -Encoding utf8
$archivePath = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ($packageName + '.zip')
Compress-Archive -Path (Join-Path $outputPath '*') -DestinationPath $archivePath -Force
Write-Output $archivePath
