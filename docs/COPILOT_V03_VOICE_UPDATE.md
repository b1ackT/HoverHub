# Copilot 提醒、持续状态、Engaging 与固定音频交付

日期：2026-12-09。基于原 WPF / 8111 / Blackboard / 行为树 / 语音调度器扩展，没有替换主题或重建 UI 框架。

## 本次完成范围

1. 原请求中的飞行提醒已接入：超设定速度、低空速／大迎角、合并失速风险估计、正负过载、油温／原始 water temp、持续快速掉速，以及恢复提示。逐机型设置、缺字段、断线、迟滞、冷却和过期取消见 [AIRCRAFT_ALERTS.md](AIRCRAFT_ALERTS.md)。
2. 马赫播报加入 **1.0、1.1、1.2、1.3**。每档持续确认 0.5 秒、回落 0.03 后允许重入，同档至少间隔 60 秒。初始化已在某档之上不会补报；一次跨越多档只报最新档；待播／正在播的旧马赫内容会被新档取代。
3. 行为树增加持续爬升（默认 60 秒）、持续下降（45 秒）、稳定巡航（180 秒）模板。Duration 的秒数可直接编辑，条件中断、遥测失效或分支取消后清零。调试信息显示已累计／目标秒数。新增 `flight.phase_seconds`、`flight.climb_seconds`，均使用单调时钟计算。
4. 新增 **Engaging** 独立预设和一键插入模板；Cockpit Companion 也包含该分支。保留全部原预设与用户现有草稿，不自动覆盖正在编辑的树。
5. 固定台词音频包使用独立英式男声 **George（Kokoro bm_george）**。音频是离线合成一次后保存的 WAV；游戏中只播放文件，不加载模型、Python 或 ONNX，不调用云端合成。它不是原版 JARVIS 演员录音或克隆。
6. 全部台词逐条列于 [COPILOT_PHRASES.md](COPILOT_PHRASES.md)：55 个 ID、36 个可用 ID、38 条可用英文变体，以及中英文全部固定文本、禁用原因和动态查询模板。

## Engaging 的准确含义

它是独立的交战**情境推断**，不覆盖 Climb / Cruise 等飞行阶段，也不代表发现、锁定了敌人。

- 大幅机动：`|Ny − 1|` 超过当前机型设置值（默认 2.5），或 `Wx/Wy/Wz` 合角速度超过设置值（默认 15°/s）。使用约 25% 的退出迟滞。
- 加力指令：从 `/state` 已返回发动机中取最高油门百分比，只有用户对**这架飞机**勾选已核对加力阈值后，才能将超阈值视为加力指令估计；默认阈值 101%。
- 油门大于 100% 本身只标记增推／WEP 请求，不自动当成所有载具的加力。没有机型核对时 `aircraft.afterburner_requested` 为 Unknown。
- 两项同时成立持续 2 秒后进入 Engaging，短暂回落持续 1 秒后退出；断线／换机／缺少判定数据时立即清除，不沿用旧状态。
- 预设行为树再确认 1 秒，然后通过同一 HUD 显示 Engaging 并提交语音；冷却默认 60 秒。用户可编辑该节点，核心数据有效性与事实检查仍保留。
- Engaging 期间暂停普通情境闲聊。退出后撤销尚未播放／已过时的 Engaging 语音。

新增变量包括 `flight.maneuvering`、`flight.angular_rate`、`aircraft.max_throttle`、`aircraft.boost_requested`、`aircraft.afterburner_requested`、`combat.engaging`、`combat.engaging_seconds` 和判定原因，编辑器直接从注册表读取。

Engaging 英文变体：

- “Engaging. I'm with you. Let's keep our energy.”
- **“Let's hunt some wild dogs.”**

后一句是用户指定的游戏情境台词。两条避免连续重复；音色试听按钮可单独播放后一句。行为树主动使用该台词时要求 Engaging 事实成立，诊断试听不假称当前已经交战。

## 声音设置

战雷 → 副驾驶 → Copilot V0.3 → **播报声音 · 固定录音／备用音色**：

- **优先固定录音**（默认）：有完全匹配的固定台词就播放 WAV；动态数字、中文、云端对话或未录制文本回退到系统 TTS。系统备用音色可选择，默认优先本语言男声、语速 −1。
- **只用录音**：缺少完全匹配音频时仅显示字幕，不合成。适合彻底关闭实时 TTS，但高度、燃油等动态完整报告将不再语音读数。
- **全部系统 TTS**：使用原路径，保留音色、语速和音量设置。

固定录音必须同时匹配 ID、语言和**完整文本**；经过附加数值或修改的文本不会误播另一句录音。战果固定音频为“确认并已记录”，连接计数保留 HUD 展示，主动 Kill count 可查询动态数值。音频播放仍服从优先级、静默、TTL、抢占、取消与麦克风互斥。

CLI：`copilot.audio.status` 显示录音包数量、后端（`recording/bm_george` 或 `windows-tts`）和错误；`copilot.voice.test` 使用匹配的固定测试台词。

本机发布验证已完成：38 条音频加载成功；切换 `recordings-only` 后试听完成，实际后端为 `recording/bm_george`，状态 `voice_ready`，播放错误为空。随后恢复默认 `recordings-first`。发布窗口从包内 `hostfxr.dll`／`coreclr.dll` 启动，未依赖外部 .NET；发布目录不包含 ONNX 模型。

## 启用顺序

1. 原本的 Copilot 总开关开启，自动提醒／飞行情境播报可分别切换。
2. 在“自动飞行提醒 · 逐机型阈值”读取当前机型，填写速度／温度／迎角提醒线；未设置的项目明确不可用。
3. 对加力油门含义核对后保存，才允许 Engaging 加力条件成立。
4. 行为树编辑器选择 **Engaging** 或 **Cockpit Companion**，点击“运行／应用”；持续状态和 Engaging 也可从左侧按钮插入当前树。编辑草稿不会影响正在运行版本。
5. 声音面板可试听 George，并选择回退策略。

没有可靠来源的**确认导弹来袭、平稳／重着陆评价、完整本人出击边界**仍明确保留不可用。当前 RWR 方位候选不升级为导弹分类；海拔／单次垂速不冒充接地载荷。

## 改动与验证

核心：`AircraftAlertMonitor.cs`、`AircraftEngagementMonitor.cs`、`CopilotBlackboard.cs`、`CopilotPresets.cs`、`BehaviorTreeRuntime.cs`、`RecordedVoicePack.cs`、`CopilotVoice.cs`、`CopilotEvents.cs`。

应用：`CopilotAircraftAlerts.cs`、`CopilotRecordedVoice.cs`、`CopilotSpeech.cs`、`WarThunderCopilot.cs`、`BehaviorCopilotModule.cs`、`BehaviorEditorWindow.cs`、`Preferences.cs`、应用资源发布项及 VoicePacks 音频资源。

工具：`build_voice_pack.py` 仅用于离线制作（推理限制为两个 CPU 线程）；`export_voice_catalog.py` 从实际注册表导出完整清单。模型只保留在忽略的 `artifacts/voice-build`，不随程序发布。

针对性检查：

- `VoiceChecks`：飞行阈值、持续确认／迟滞、地面抑制、无效数据、马赫各档和快速跨档；Engaging 的 WEP 区分、G／角速度、进入／退出、换机与缺字段；Duration 中断重计；五种预设；录音文本／语言／路径／哈希校验。
- `MorphChecks --isolated --voice`：真实 WPF 适配器的提醒和 Engaging 状态、事实门槛、统一语音路径；持续爬升／Engaging 模板插入、整体撤销、结构校验；旧固定指令和临时语音抢占。
- `MorphChecks --isolated --copilot` 与 `BehaviorChecks`：原僚机、战果聚合、字幕、云端授权／事实约束及原行为树回归。
- 实际录音包：逐条匹配全部可用英文变体并检查 WAV 文件，随后通过发布程序的真实播放后端验证。

许可与音色来源：[Kokoro 模型卡](https://huggingface.co/hexgrad/Kokoro-82M)、[音色列表](https://huggingface.co/hexgrad/Kokoro-82M/blob/main/VOICES.md)、[kokoro-onnx](https://github.com/thewh1teagle/kokoro-onnx)。Apache 模型许可和制作说明保存在音频包中。
