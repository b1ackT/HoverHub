# 继续开发说明

下次需求入口：docs/planned/README.md 。两份原始设计已保存；本轮按用户继续要求开始第一阶段实现，状态以 docs/AMBIENT_AND_RADAR.md 为准。


工作区发布版本：HoverHub 0.20.0，Windows / .NET 10 / WPF。包含胶囊通知、滚动与共享倒计时、双层进度条、逐模块拖动、悬停/动画修正和邮箱验证码。战雷附加功能已保留；截图源的真实场景校准、公开存档时效与阵营标注限制见对应docs。此次用户要求上传GitHub，不关机。

0.19.1 用户反馈历史模式Ghost无队友，并明确历史8111不提供敌方标记。实机当前样本12蓝地面+1青色地面（上一条口头数13蓝是误数）；蓝飞机在归一化图外被原解析器过滤。地面DrawLive仅画自身是实际绘制bug，已统一地面/空中源载具渲染，蓝三角/源红圆点/未知灰圆点；设施过滤，共享Minimap，绘图区72代替48.4。Core WarThunderMapMarkers解析源颜色和纯函数相对投影；radar.status新增mapMarkers，页面分类计数。没有打开多人试驾映射或敌方推算。
用户给WT-8111-Neo参考已读；样本7红坦克不能概括所有模式，MediumTank不能当敌方类型。参考保存在忽略的artifacts，仅引用链接、不引入其代理/视觉采集；docs/WAR_THUNDER_8111.md记录结论。Core专项和隔离WPF实际像素的三角／红点／设施排除／空地／Minimap一致性检查通过。0.19.1包已生成并切换启动，恢复原expanded与own连接；切换初次map_info valid=false，随后恢复valid=true并返回7个源红色载具、0蓝色，与此前多人历史样本不同；不据此自动判断模式或真人/AI。蓝三角由此前实时蓝色样本及隔离WPF像素验证，不声称最新快照存在蓝色目标。游戏未操作；此前实时蓝色样本与隔离WPF像素检查已确认绘制路径。

0.19收尾：dist/HoverHub-v0.19.0-win-x64.zip已生成（84044536字节），未启动或替换当前0.18 PID11764。最终CoreCopilot/WarThunder专项与隔离WPF检查通过，胶囊可见字幕和原尺寸、模拟不改真实计数、临时凭据存取、WAV生成验证通过；最近截图artifacts/morph/20261101-182856。新版本需要用户方便时切换；真实Key和麦克风尚未实机验收。

0.19 用户按新文档明确要求Copilot实装，覆盖旧“仅分析”。原文已存docs/planned/War_Thunder_Copilot_DeepSeek_Integration.md，实现说明docs/COPILOT.md。复用现有8111；本地事件基线/去重/会话计数/可选死亡或时间间隔重置；优先级/同通道最新/TTL/安静自然活跃/静音与PTT。System.Speech10本地TTS与按住CtrlAltV听写（默认关闭麦克风）；DeepSeek可替换ILLMProvider，默认api.deepseek.com/deepseek-flash非thinking，结构化事实引用+短句白名单，不是自由开放聊天。Key存Windows Credential Manager，云端需明确设置授权，预算/频率/超时/取消/静默回退。字幕原位使用主WT胶囊/微型/详情，不创建语音窗口；只有明确点设置才开可输入桌面窗口。模拟10次击杀按钮独立事件引擎，不改真实统计。

测试可不关当前程序：MorphChecks新增--isolated，与FileLog临时目录配合不拷贝正式布局、不注册全局热键/托盘、不初始化系统媒体、不启动命令服务器；Copilot fake speech/provider/source，不发声音/收麦/调用付费API。CoreCopilotChecks与--copilot --isolated通过，真实TTS只生成WAV；临时独立vault target写读删通过，当前0.18进程PID11764保持。真实麦克风、付费联网、全屏听感仍未验证。CLI只新增copilot.status无Key输入，避免路由日志包含Key；也修复minimap/dogtags/copilot状态命令误发操作通知。

用户中途优先要求检查多人Ghost是否只有AI：实读当前自定义AfricaPilotage/SkyscraperCity快照，8红坦克/6红飞机/4蓝载具/自身，无AI/playerID/name字段；不能断言只有AI。当前v0.18自身模式且坦克DrawLive只画自己，不是地图一定没对象。没有把多人当试驾打开目标映射。继续Copilot工作，不关正在使用的助手。

0.18 狗牌系统：记录本人完整昵称作攻击者的新增中文“击毁了／击落了”damage战报，目标必须含昵称和载具，不把试驾纯载具目标当玩家。独立于试驾敌方映射，air/tank都可积累。启动／换图首批只建立基线、不补播历史；重复poll去重、source session和文本哈希key。war-thunder-dogtags.jsonl仅本机append日志，重启保留全部磁盘记录，内存近10000条、界面最多100条、昵称筛选／重复次数／导出全部JSONL；失败明确显示，不发到云端。战雷狗牌页可开关、编辑本人完整游戏名，dogtags.status。
StatShark用户要求暂放，之后建议直连；主站及公开名字查询入口禁用代理仍403，用户也确认浏览器blocked。没有集成统计客户端或把模拟战绩当实际；此项待外部访问恢复。Copilot仍不实装。
Dogtag专项Core/WPF通过：完整昵称／零宽字符、空地击杀、死亡／靶车排除、append去重、重载、残缺末行恢复、基线／换图、筛选、开关、停止保留。25项Core检查通过；Minimap专项已通过。准备打包0.18并上传GitHub，保留0.17底图／Ctrl滚轮功能。真实物理滚轮操作与新玩家击杀留待用户操作验证，未替用户操纵游戏。

0.18部署收尾：已启动dist自包含程序，选中战雷并开启own、Ghost和独立Minimap，狗牌已建立基线、历史0；当前8111 indicators air可用，但map_info.json实际返回valid=false，因此小地图显示等待有效地图，未声称此轮已实机加载底图。Minimap底图、缓存和生命周期由隔离模拟检查验证。准备提交发布v0.18.0。

0.17 新增独立 MinimapWindow / MinimapSurface，不替换 RadarWindow；warThunder 同源快照，map.img 每地图首次加载，最多4MiB／2.5秒，本地图缓存，换图清图并取消旧加载，失败5秒退避／网格降级，北向、玩家方向、未分类灰点。不新建第二套遥测采样。开关／尺寸180–800／拖动定位独立持久化，整体透明度圆角复用，默认右下、Ghost左下；停止清实时数据、隐藏与退出同步。minimap.configure value=on/off size，minimap.status。
Ghost Ctrl+滚轮：OverlayWheelHook 仅可见时注册 WH_MOUSE_LL，仅Ctrl且物理鼠标坐标在Ghost窗口范围时消费滚轮，经Dispatcher调整归一化地图半径(.02–1)，向上放大，窗口像素尺寸不变，保存走原防抖。普通／窗口外放行；隐藏／关闭卸钩。模拟也响应范围缩放。MorphChecks --minimap通过独立并存、图片缓存／换图、拖动保存、NOACTIVATE／穿透、真实钩子安装、处理函数区域过滤／缩放／边界、隐藏卸钩；没有发送物理输入到游戏。WarThunderChecks包含图像长度上限；仅相关检查，无全量重复。

0.16 空地分型：air 从 state 明确单位键读取 IAS/TAS、高度、Mach、Ny、垂直速度、AoA、燃油、起落架／襟翼／减速板；详情保留各发动机字段，胶囊 IAS/H，两行与微型 HUD 补 Mach/G。tank 继续转速／待发／乘员；无效 state 显示—，不用指针 altitude_hour 或原始 speed 冒充真实单位。快照新增有界 StateValues，WarThunderFlight 解析独立检查有效性／数值有限性。飞机悬浮地图雷达显示自身和未分类灰色地图对象，不是搜索／锁定传感器雷达，不把颜色当飞机敌我或地面试驾映射；当前试驾 adapter 增加 army=tank 限制。

战雷“连接与雷达设置”加自身／飞机地图雷达浮窗开关（默认关闭，RadarOwnOverlay 保存）；Ghost Size 160–800 DIP，220基准整体比例渲染，文字图形一起缩放；地图范围 .02–1 的滑条，越小越放大。复用原位置保存与穿透窗口。Core 专项、MorphChecks --war-thunder-panel 包含空地切换／state无效清理／飞机悬浮雷达／800尺寸和范围设置通过；截图 artifacts/morph。未开启 Copilot。

0.15.1 Ghost Radar 位置自定义：战雷模块原雷达设置中加入 X/Y、应用、拖动定位、完成／右键完成、恢复默认；拖动编辑显示无焦点预览，保存后恢复 WS_EX_TRANSPARENT 鼠标穿透。既有 radar.configure left/top 支持负坐标，RadarPositionCustom 区分默认哨兵与真实负坐标；虚拟桌面范围限位，坐标持久化。复用同一个 RadarWindow，实时和模拟共享位置。仅 MorphChecks --radar-position 专项通过：定位可交互／NOACTIVATE、完成穿透、保存加载、坏输入、越界、负坐标命令和重置；未重复全量验收，未实际模拟物理拖动或验证多屏混合DPI。

0.15 用户要求将8111数据放到胶囊的warthunder模块。新增第五个“战雷”页（canonical module=warthunder），既有连接／雷达／音效控件从偏好页移到此模块，不重复采集。数据页包含载具、RPM、待发、乘员、当前连接本人击毁、原始速度（单位待确认）、地图位置／方向向量（含义待校准）、地图对象／任务、实测Hz／延迟；可展开原始仪表、地图参数、最近20条接口战报（展示10条，不全是本人），以及端点能力。快照增加可选IndicatorValues/MapValues保留有界原值，不新增HTTP端点或聊天读取。

当前选中warthunder时，收起胶囊显示WT关键数值，悬停微型HUD显示同源数据，点击完整页；其余模块恢复原有用户组件，未修改已选组件列表。胶囊快捷按钮仅在它本身被点击时切换战雷采集，不误拦截音乐通知按钮。数据页自身模式不额外弹独立仪表叠层，当前试驾雷达仍可手动启用。停止／无效时清数值，不把未启用击杀显示成0；选择保存重启保留，未自动启动Copilot。

MorphChecks --war-thunder-panel 验证页切换、数值／原始仪表／地图参数、战报去重、胶囊／悬停三层、无效／停止、恢复其他组件、模块保存；WarThunderChecks验证原始字段保留及既有数据路径。仅相关检查，无全量重复验收。截图在artifacts/morph。

0.15 收尾已启动，切到warthunder完整页并连接own数据；实际8111有效，T90M仪表和原始字段已返回。数据页自身模式独立叠层visible=false；没有自动开启试驾目标或Copilot。

0.14.3 用户反馈刷新慢。坐标采样目标从2Hz改10Hz（低性能4Hz），其余5个状态／击杀端点独立最高2Hz；WarThunderClient.PollRealtimeAsync 单飞缓存元信息，慢接口不阻塞热坐标。ResetSession epoch拒绝旧缓存；原PollAsync完整探查保留。RadarMotion仅在已观测坐标之间插值，可中断，无外推；自身地图中心也插值，Ghost与暂停使用最后真实位置。移动／水波／Ghost期间最高约60fps（16ms timer），稳定后停止高频绘制，减少动效／低性能直接提交。radar.status.refresh输出目标和滚动实测坐标Hz、最近读取ms、绘制帧数。

专项Core检查通过：模拟元信息600ms延迟下热坐标约30ms；插值／打断／终态／不外推／冻结／关闭动效／清理；原8111解析去重回归。MorphChecks --radar-motion 本机实际120ms绘制6帧，静止停定时器，关闭动效不插值，通过。当前8111离线且未查到aces，--live实际测频因源不可用未完成，不宣称已测实机10Hz/60fps；只跑相关检查，没有重复全量验收。Copilot仍不实装。

0.14.2 本次实机验证暴露短暂 indicators 无效时直接撤销试驾，漏计用户已击毁的一辆。改为同一地图／载具短暂缺失时冻结，不造 Ghost；恢复继续，暂停中 HUD 事件有界暂存，恢复后过滤去重。首次异常重置客户端 HUD 游标以兼容服务端重置，使用本连接 seen channel/id/time 集合保留启动基线，避免历史重播；连杀起点重新标不确定。明确地图／载具／任务／位置突变或全端点持续断连三秒才撤销。加入 WPF 暂停→收到击毁→恢复、基线重读不计旧记录回归。

诊断恢复参数 radar.live --value on --profile test-drive --baselineDamageId N 只用于已知本次连接基线之后的已确认记录；默认依旧不补播启动前旧消息。本次原基线 damage=0，用户已击毁对应当前 damage id=1，可恢复此条计数；恢复不播放旧音效。Copilot 保持仅分析。

0.14.2 实机收尾已启动并保持当前试驾：7 个地图标记，用户刚才击毁的豹 A1A1 通过已知基线 damage=0 恢复为 1 次，连续五轮读取保持 1，无重复计数。接口仍返回全部7个标记，因此没有伪造目标消失或 Ghost。此前 0.14 的离线收尾是历史状态，不再是当前状态。

0.14.1 用户重新进入相同 T90M 试驾；初始 indicators 暂 invalid，随后恢复。已观察红色从 #fa0c00 变为 #fa3200，修复试驾白名单包含这两种已观察值，不扩成任意颜色判敌；加入对应回归。Copilot 仍仅分析文档。

0.14 已真实接通 8111。用户明确确认当前为试驾、小地图也显示这些红色坦克，并确认击毁战报中的完整昵称；昵称只配本机 layout，不写源码。WarThunderClient 固定 loopback 六端点、有界／超时／取消／游标；默认 own 遥测不认敌方。test-drive profile 临时校准 #fa0c00 ground_model，复用 GhostRadar 水波／Ghost／相对近距；跟踪存全局归一化地图坐标，RadarFrame 新增 origin/radius，玩家移动只改变渲染和距离，显示不下不误当目标消失。换图／换载具／状态丢失／任务结束／明显位置跳变撤销试驾。模式不自动识别正式局，不跨场景宣称校准。

当前样本 state=false、indicators=true tank/T90M，初始自身＋7个红色对象；hudmsg 后捕获中文击毁记录，sender为空、文本含零宽字符。用户确认完整昵称后按昵称＋中文语法解析 damage，channel/id/time 去重；首轮只建立基线，不回放旧事件，起点不明连杀标 ?，可手动 reset；沿用配置音效。实时击杀不要用 enemy=false 或子串用户名推断。见 docs/WAR_THUNDER_8111.md。

新增 WarThunderChecks（模拟坏响应、关联、世界坐标 Ghost、near、格式与昵称／去重＋真实 API 和捕获样本），MorphChecks --war-thunder（真实自身、试驾目标、源切换、撤销、NOACTIVATE／穿透、隐藏／停止）及25核心检查通过。正式对局、实际音效听感、真实目标消失视觉仍待用户观察。0.14 原始试驾事件仅在忽略的 artifacts 内，不上传。

新增用户后续要求的 Copilot 只分析：docs/planned/War_Thunder_Copilot_Feasibility.md，覆盖地图／语音／战局／夸赞／闲聊、事件优先级、资源、费用与阶段；只枚举了本机已安装 SAPI 音色、核对 map.img 元数据和公开文档，没有实现 TTS／ASR／模型调用或云上传。不要因“继续8111”擅自启动 Copilot 实装。

0.14 收尾：自包含包已生成并启动。部署后 8111 端点全部超时、aces 进程未查到，试驾映射自动撤销，随后执行 radar.stop 收起实时叠层，保留主程序和本机确认昵称配置。下次进试驾从设置或 radar.live --value on --profile test-drive 重新启用；不要把离线收尾说成实时目标仍在显示。

0.13 用户再次更正（覆盖下面旧版单窗口通知要求）：数据胶囊、边缘通知、独立信息卡互不占用布局。将 UnifiedHudHost 从主视觉树移至复用的 DetachedHudWindow，同时保留独立的 6×44 边缘提示。复用原 HudPresentation、InformationCenter、AmbientInteraction、BuildHudCard、内容混合与 HudMorphCoordinator；后者扩展为通用 Window + 圆角 DP，仍使用当前视觉重定向和 HWND 双轴同步。通知不会改变主窗口宽高／位置／透明度，详情、回复原通知入口也仅在独立信息卡。隐藏／已读／退出同步隐藏或关闭两种提示，不新增焦点激活。

胶囊悬停 180ms 临时形变为 340×148 微型 HUD，展示媒体和用户已选模块；移开 350ms 收回，点击微型 HUD 打开原完整面板。MiniHud 是暂态布尔值，不另存 DisplayMode，不写入胶囊尺寸；保存位置跳过悬停态。原 micro 模式保留兼容，不作为这里的微型 HUD。点击摘要先开微型 HUD；箭头和显式 overlay.expand 仍可直接完整展开。命令 hud.mini on/off。

预设收紧为 one=280×40／13号，two=320×56／12号，固定预设关闭自动宽度；自动行数入口仍保留。标签缩短为 CPU／内存／上下箭头等。通知字体独立于数据预设，避免设置字体导致消息膨胀。本次 --interaction 覆盖真实控件 MouseEnter/Leave、三级展开、暂态恢复、独立双通知、主胶囊几何不变、NOACTIVATE、连续更新复用、原生几何、退避中断、关闭动效、隐藏／已读生命周期；25 项核心检查也通过；--height-presets 覆盖新尺寸／字体和保存。0.12 --companion 的同窗口共存断言属于旧需求，不再作为新行为标准。见新文档 docs/CAPSULE_INTERACTION.md。

0.12.2 将字体纳入行高预设：one=40 高／1 行／18 号；two=64 高／2 行／16 号，两者关闭按宽度放大，仍由实际行高约束字号并保留单项倍率。auto 恢复 40 基础高度／自动行数／12 基础字号／自动放大。按钮显示配套字号，切换一次共同保存，高度或字号都仍可手调。仅运行 --height-presets：覆盖配套渲染字号、旧字号覆盖、保存加载、手动调整、自动模式恢复，通过。

0.12.1 胶囊模块设置加入“一行高度”(40 DIP)、“两行高度”(64 DIP)、“自动行数”。新增 CapsuleRows=0/1/2，显式预设强制行数且固定高度，自动恢复原宽度判断；保留手动高度编辑。命令 hud.height.preset --value one/two/auto。仅运行 MorphChecks --height-presets，检查真实按钮、宽胶囊强制一行、窄胶囊强制两行、实际高度、保存加载和恢复自动，通过。

0.12 用户更正：数据与通知必须共存。BaseHudContent 始终显示、居中锚点不变；UnifiedHudHost 放在数据下方，余辉为可点击未读小提示，详情仍复用该区域，不新增窗口。宽度达到 480 DIP 后最多两行且均衡填充；窄时一行，按模块顺序显示容纳项，其余保留设置；字号受真实高度约束，不再滚动整条数据，只有歌词模块自动滚动（低性能／减少动效设置仍生效）。每行 columns 现为容量上限。

摘要隐私只遮被动预览，主动详情可以查看已授权正文，滚动阅读；通知标题限 1024、正文限 16384，历史最多 200 条。监听器依旧只读 Visual：没有第三方动作参数或回复分发通道。系统详情新增“Windows 原通知／回复”，仅显式点击时发送 Windows 11 Win+N（Win10 Win+A）打开原生通知中心；用户在原卡片回复，并非胶囊内发送，也不能保证通知提供回复框。不做 UIA 自动填入／发送或假回复。针对性检查只验证按钮存在，未执行真实发信或验收原生快捷键链路。

本次 MorphChecks --companion 通过：一／两行及可见容量、真实第二行、固定高度字体约束、歌词单独滚动、通知与数据锚点共存、开启摘要隐私后长正文详情、原通知入口、动画中更新、清空恢复、展开设置时通知区域仍在窗口内。修复 information.clear 未即时更新 ambient 导致残留高度。最新截图见 artifacts/morph；同步更新 --widgets 中的排版／字号断言并通过；--clipping 原生裁剪回归也通过。

0.11 将待机胶囊改为模块实例列表（CapsuleWidgets），UI 逐项添加／移除／排序，独立 FontScale／Span／ShowLabel。宽度驱动字体，达到 480 DIP 自动分列，支持 1–6 指定列数、内容自动高度／固定高度。旧内容预设隐藏，仅首次按旧选择迁移，空列表不会自动补回。复用 systemPerformance、network、flClash、processSampler、SMTC 和歌词；通知排版的字号／封面／间距也适配大宽度。见 docs/CAPSULE_MODULES.md。

本次仅运行 MorphChecks --widgets 和 --clipping，已通过模块编辑／字体／分列／保存及原生尺寸回归，没有跑全量验收。新增 hud.widgets.open/status/configure 与 hud.widget.add/remove/move/configure。0.11 包回到工作区 dist（E 盘已有可用空间），旧 C 盘包保留。

用户验证偏好：修改什么只检查相关内容，重大更新才进行完整验收，不要每轮跑全量。

0.10.1 修复通知半展开后等约一秒才补齐：已复现目标高度 164 而实际窗口仍为 44。Width/Height 动画移除时的 WM_SIZE 反馈可能保留旧高度，现于终态一次同步 HWND 双轴尺寸（NOACTIVATE/NOMOVE/NOZORDER），再在布局完成后校正裁剪，generation 防止旧完成回调覆盖新动画。仅运行 MorphChecks --clipping 的相关检查：小／大／高胶囊、边缘展开／退避、自适应宽度中断、减少动画终态；停用一秒状态采样后仍需在动画结束时完整显示。

0.10 按本轮用户要求将常规通知／音乐／音量／状态与环境余辉融合进 MainWindow.ShellBorder；删除独立 InformationOverlayWindow 与 AmbientEdgeWindow。HudPresentation 管理每通道最新项及优先级，InformationCenter 保留历史和未读；HudMorphCoordinator 从当前视觉值重定向，最多两个内容混合图层，无 FIFO。旧状态刷新同尺寸无动画重算会打断形变的问题已修复。播放器 SMTC 封面只读、小图缓存、取消与身份检查；本地视频音量接入，Windows 主音量未新增监听。

新增 hud.presentation.status / hud.preview / hud.detail / hud.performance。information.settings 的旧 visible 参数保留兼容，实际一个主 HUD、queued=0。25 项核心检查，MorphChecks 十首合成曲目／五条消息／反向／圆角／详情／边缘／焦点，以及原 UiChecks、信息与实际 Windows 通知链路通过。完整机制与验收边界见 docs/UNIFIED_HUD.md。

E 盘空间紧张，Package-HoverHub.ps1 新增 -OutputDirectory，可将 0.10 包生成到本机 LocalAppData\HoverHub\packages；默认仍是 dist。没有删除旧版本。0.9 及以下记录是历史基线。

0.9 第一阶段已接入环境模式（默认关闭）、独立 Unread、来源聚合、可选靠近／停留、锁鼠保守降级、专注时机、主动详情／固定保护、免打扰、边缘余辉与重启恢复。独立 GhostRadar Core 和 24 秒模拟 MiniHUD 具备可重放状态机、Ghost、近距迟滞、击杀去重／音效、断线冻结。真实雷达／击杀未接入。见 docs/AMBIENT_AND_RADAR.md。

2026-11-01 本机只读探查 map_info.json、map_obj.json、state、hudmsg 均不可连接；没有真实字段样本，不能假设目标可见性。当前条款以 legal.gaijin.net/termsofservice 为准，旧 gamerules-wt 页面已失效。应继续核实实际模式和授权，不能把 8111 可读当作许可。

23 项核心检查、新旧 WPF 窗口回归及 tests/Smoke-AmbientRadar.ps1 通过。环境模式关闭不启动采样定时器。新命令 ambient.* / radar.*。用户未要求再次上传 GitHub，本轮改动目前仅在工作区。下面 0.8 及更早条目为历史基线。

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
