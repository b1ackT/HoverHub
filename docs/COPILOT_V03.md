# HoverHub Copilot V0.3 实施与验证

更新日期：2026-12-09（香港时间）。基于现有 WPF、8111 服务、Blackboard、行为树和 CopilotSpeech 扩展。保留旧云端文本问答、HUD、狗牌、地图和导航功能。F-15 模型同时保留。

## 使用入口

战雷 → 副驾驶 → **Copilot V0.3 · 本地指令／语音／飞行记录**。先使用原有“开启本地僚机”开关。

- 新分组可选中文／英文，设置静默突破策略、核心燃油阈值，执行本地文本指令和打开记录。
- 麦克风沿用原语音设置明确开启的选项，游戏前台按住 Ctrl+Alt+V，松开识别。新流程仅使用已安装的 Windows 本地固定语法识别；不会把未匹配指令自动送往云端。
- 所选语言缺少识别或 TTS 引擎时提示不可用，可使用文本指令。未默认开启麦克风。
- **行为树编辑器**中选择四种预设之一，修改、验证后点“运行／应用”。编辑草稿不会修改正在执行的树。关闭本地僚机会同时暂停行为树。
- 飞行记录默认关闭，启用后写入 `%LOCALAPPDATA%\HoverHub\flights`。编辑器“载入飞行记录 → 回放下一帧 → 运行／应用”可逐帧离线测试，动作只写日志。实时飞行记录独立于行为树开关运行。
- 预设支持分别保存、导出和恢复默认。保存的预设位于 `copilot-presets`；仓库 `presets/copilot-v03` 提供四种默认 JSON 及台词库清单。

## 已接通的本地指令

| 类别 | 英文 | 中文示例 |
|---|---|---|
| 综合与仪表 | Status report / Fuel check / Engine check | 状态报告／检查燃油／检查发动机 |
| 飞行参数 | Airspeed check / Altitude check / Heading check | 空速检查／高度检查／航向检查 |
| 位置和异常 | Position report / Warning check / Airfield check | 位置报告／异常检查／机场信息 |
| 记录 | Flight time / Kill count / Sortie report / Debrief | 飞行时间／战果统计／出击报告／飞行复盘 |
| 辅助状态 | RTB / Landing / Cancel navigation | 返航／降落／取消导航 |
| 无线电 | Radio silence / Resume radio | 无线电静默／恢复通信 |
| 播报 | Say again / Landing checklist / Preflight checklist / Approach briefing | 再说一遍／降落检查单／起飞前检查单／进近简报 |

状态切换识别置信度最低 0.85，查询最低 0.65；文本指令明确视为用户输入。精确的固定别名归一化匹配，不进行模糊意图猜测。主动查询不受自动提醒冷却限制，但服从关键警告优先级。静默仍允许主动回复，是否突破静默的关键告警可单独设置。

CLI：`hover.exe copilot.voice.command --text "Fuel check"`；状态：`copilot.voice.state`、`copilot.behavior.status`。这些仅修改 HoverHub 内部辅助状态或查询共享数据。

## 实际架构与修改文件

| 文件 | 实现 |
|---|---|
| `Core/CopilotBlackboard.cs` | 扩展统一注册表；类型、单位、更新时间、有效性、Raw/Derived/Estimated/Learned/State/User 来源、推断标记、可选置信度；未知值保留 null |
| `Core/CopilotVoice.cs` | 固定中英文别名 Router、独立 Assistance/Radio 状态及进入时间、Voice Bank、确定性报告、带序号与 TTL 的事件日志 |
| `Core/CopilotEvents.cs` | 保留既有确认战果过滤；队列加锁、优先级、TTL、单调冷却、静默、去重、等待完成／取消和过期丢弃 |
| `Core/CopilotFlightRecorder.cs` | 有界异步 Channel、遥测快照与趋势摘要、事件和播报／行为记录、JSONL 离线回放；不保存聊天、姓名或云端问题 |
| `Core/BehaviorTreeDefinition.cs`、`BehaviorTreeRuntime.cs` | Compare、IsValid、StateEquals/Changed、AND/OR/NOT、HasEvent、IsAvailable、Duration、Timeout、事件装饰节点；保留旧节点、原子替换及动作白名单 |
| `Core/CopilotPresets.cs` | Flight Assistant、Cockpit Companion、Minimal Monitor、Map Explorer 四种预设 |
| `App/CopilotVoiceModule.cs` | 真实 UI、命令入口、Blackboard 报告、核心燃油监控、状态／地图／确认战果事件、记录联动 |
| `App/BehaviorCopilotModule.cs` | 复用原 5Hz 工作循环与输入快照，增加字段及动作；语音动作提交同一队列，模拟动作不产生实际副作用 |
| `App/WarThunderCopilot.cs`、`CopilotSpeech.cs` | 唯一实际语音输出入口；旧云端回复、固定指令和行为树共用队列；PTT 等待 TTS 停止再开启本地识别；关键不可中断播报不被普通 PTT 抢占 |
| `App/BehaviorEditorWindow.cs` | 搜索、台词 ID、拖拽连线、四种预设、字段来源监视、记录回放；保留复制删除、顺序、缩放平移、撤销重做、JSON、子树、状态高亮和失败原因 |
| `App/Preferences.cs` | 语言、静默策略、记录开关、可配置核心燃油阈值 |
| `Core/WarThunderTelemetry.cs` | 原样保留 blink 属性文本，不解释为侦察或敌人身份 |

路径均相对于 `src/HoverHub.*`。测试见 `tests/HoverHub.VoiceChecks` 和原有 `MorphChecks`、`BehaviorChecks`、`CopilotChecks`、`WarThunderChecks`。

## 数据与执行边界

一次决策使用一个不可变 Blackboard 快照。仍只有原有 8111 轮询，未增加网络采集循环；行为树频率默认 5Hz，可编辑。记录是有界异步写入，磁盘文件最多保留 20 个、单文件约 8 MiB，记录丢弃和 IO 错误可在诊断状态查看。实际 TTS 与本地 ASR 均在后台执行，编辑器关闭后停止可视化计时器。

只有已注册动作可执行，不提供脚本、命令、游戏输入或内存接口。实时依赖的语音在出队及播放期间检查数据；过期或失效时丢弃／取消。所有播报通过一个实际 TTS 入口，关键告警可抢占低优先级播报，旧云端对话保留原有授权与预算检查。

事件序号对每个事件节点单独消费，5 秒后过期。事件装饰节点可跨 Tick 等待其异步子动作；新事件可替换旧的执行。`HasEvent` 是一次性叶条件，异步事件分支宜使用相应 `On…` 装饰节点。Duration 要求条件连续成立，Timeout 中止未完成子动作；时间使用单调时钟。持续服务不因普通分支切换停止。

## 本次验证

全部通过：

1. `VoiceChecks`：全部固定别名、低置信度拒绝、独立状态和幂等、Unknown／来源、断线真实降级、台词变体、静默、关键优先级、TTL、冷却、取消、事件不重复、Duration、StateChanged、四种预设、无效树保留旧版本、异步记录与离线回放。
2. `MorphChecks --isolated --voice`：真实 WPF 命令路径、RTB/Landing/取消/静默/恢复、有效与失效遥测报告、单一语音出口、关键告警抢占、行为树入队和取消、编辑器预设与搜索。
3. `MorphChecks --isolated --behavior`：原编辑器、字段适配、阈值修改、模拟、运行版本隔离、过期数据暂停。
4. `MorphChecks --isolated --copilot`：原僚机聚合、静音取消、云端授权和事实校验；未调用付费服务或真实麦克风。
5. `BehaviorChecks`、`CopilotChecks`：既有运行时与队列回归。
6. `WarThunderChecks`：原始解析、维修提醒、坐标采集通道及插值回归。
7. Release 编译与可运行包发布。

性能微基准：默认 Flight Assistant 树、无执行动作、预热 100 Tick 后测量 5000 Tick，约 **0.0151 ms/Tick、5296 B/Tick**；按 5Hz 约 26.5KB/s 的运行时分配。这不是整机 CPU/GPU、真实 TTS、游戏 FPS 或战斗实测，不能据此给出游戏性能结论。

人工验证可先用文本：断线 Status report → 返航 → 降落 → 取消导航 → 静默 → Fuel check → 恢复通信。安装对应 Windows 本地语音包后再验证 PTT 和音量；真实游戏中确认所选机场和跑道。未为测试操纵游戏或持续截图。

## 已知限制与保留禁用项

- 8111 没有已验证的本人“出击开始／结束”和接地质量来源，OnSortieStart/End 保留结构但不自动触发。完整出击计时仍不能声称准确；报告明确使用有效飞行遥测累计和本次连接确认战果。未观察到战报基线时战果为 Unknown，不冒充 0。
- 机场归属未核实，不播报“我们的机场”；RTB/Landing 仅显示所选可用几何信息。机场标高未知不生成垂直引导，不宣称自由视角相机准确投影。导航数据缺失保留请求状态并返回不可用。
- 核心异常监控已扩展为燃油及逐机型飞行提醒，配置和数据边界见 [AIRCRAFT_ALERTS.md](AIRCRAFT_ALERTS.md)。温度／速度限制需要逐机型设置，不宣布未监控项目正常。高度是海拔，不冒充离地高度。
- Mfuel0 为初始报告燃油基准，不代表油箱最大容量。消耗率使用至少 15 秒窗口，只在同一地图／载具、持续有效数据下估算；中断／更换／加油后重新积累。核心燃油阈值与用户行为树提醒属于独立设置。
- V0.2 台词已保留为独立清单；缺少可靠事实的接地质量、己方机场、具体连杀评价等 ID 禁用，编辑器不会允许其成为有效运行版本。未配置的机型、事件和任务语义不会靠台词补造。
- 地图历史学习与可靠本人出击边界没有在本次凭空新增来源。Map Explorer 目前可响应地图变化并保存已启用记录中的样本标记；后续可通过变量／动作注册接口接入已验证地图记忆和机型档案。
- 离线历史记录目前逐帧回放，不含自动倍速时间轴；模拟和回放都只执行日志副作用。语言、别名及默认台词库由版本维护，编辑器选择台词 ID，不提供任意外部脚本。

建议下一阶段先核对真实会话里的本人出击边界与机型数据，再启用相应台词和完整出击统计；不要以猜测填补数据来源。
