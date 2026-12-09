# V0.1 交付与验证

## 文件清单

| 文件 | 作用 |
|---|---|
| src/HoverHub.Core/CopilotBlackboard.cs | 注册表、类型／有效性／来源、快照、独立状态维度 |
| src/HoverHub.Core/BehaviorTreeDefinition.cs | 统一节点与 schema、结构及参数验证 |
| src/HoverHub.Core/BehaviorTreeRuntime.cs | 运行时、异步动作仲裁、取消、调试轨迹、默认树 |
| src/HoverHub.Core/ICopilotExtension.cs | 后续模块 Register/Observe 扩展接口 |
| src/HoverHub.App/BehaviorCopilotModule.cs | 遥测适配、后台 Tick、8 个真实动作、持久化与模拟隔离 |
| src/HoverHub.App/BehaviorEditorWindow.cs | 可操作节点编辑器、属性、Blackboard、日志、模拟 |
| src/HoverHub.App/SurfaceTransparency.cs | 背景画笔透明策略，保留前景 |
| src/HoverHub.Core/AircraftLandingGuidance.cs、App/RunwayApproachModule.cs | 全屏、方向引导框及有限插值 |
| App/MainWindow.xaml(.cs)、WarThunderLive.cs | 设置入口、初始化／清理、共享快照接入 |
| App/WindowVisuals.cs、UnifiedHud.cs、WebMediaWindow.cs、FileDiagnostics.cs、MailCodesModule.cs、WarThunderCopilot.cs | 移除整窗透明语义、TTS 资源协调 |
| App/MinimapModule.cs、MinimapWindow.cs、RadarModule.cs、RadarWindow.cs、AirRadarModule.cs、TacticalMap3DSurface.cs、CapsuleProgress.cs | 底图、网格、进度背景 alpha；前景不随整窗淡出 |
| presets/copilot/default-v1.json | 可导入／编辑的默认预设 |
| tests/HoverHub.BehaviorChecks、tests/HoverHub.MorphChecks/Program.cs | 核心及隔离 UI 集成检查 |
| HoverHub.sln | 注册新增检查项目 |

以上为本次任务的主要改动；工作区还保留此前未提交的维修、输入与降落引导改动，没有重置或丢弃。

## 检查结果

以下针对性检查通过：

```powershell
. ./Use-HoverDotNet.ps1
dotnet run --project tests/HoverHub.BehaviorChecks
dotnet run --project tests/HoverHub.RunwayChecks
dotnet run --project tests/HoverHub.MorphChecks -- --isolated --behavior
dotnet run --project tests/HoverHub.MorphChecks -- --isolated --runway
dotnet run --project tests/HoverHub.MorphChecks -- --isolated --content-sizing
```

- 核心：类型、未知值、状态确认、过期回退、结构／Subtree 验证、原子替换、优先级中断、任务清理、持续服务保留、Parallel 策略、Once/Delay/Cooldown、资源抢占及默认树验证。
- 编辑器：创建／复制／删除、撤销重做、验证、JSON 持久化、模拟动作、修改阈值与运行版本隔离、过期数据暂停。遥测检查使用同一适配入口注入隔离样本，不冒充真实飞机实测。
- 窗口：背景 25% 与 0% 时文字和整窗仍为 100%；全屏扩大与恢复、引导框生成、透明像素、不激活／鼠标穿透、换图及断线清理。
- 内容形变：短长消息、图片、滚动边界、缓存、透明新语义及模拟 DPI 边界回归。

隔离检查不发送真实玩家操作、不播放真实音效／TTS，不开启云端服务。界面图片在本机 artifacts/morph 中，未作为运行时素材。

## 已知限制与下一步

1. 飞行阶段仍是保守规则推测；接地、起飞、落地无独立游戏确认时保留 Unknown 或注明推测。燃油百分比是相对初始 Mfuel0。
2. 全屏框是本机相对方向示意，缺镜头姿态／FOV，不是精确镜头叠加。独占全屏下 WPF 置顶层能否显示取决于游戏显示模式，未保证绕过独占呈现。
3. 本地 TTS 依赖系统语音组件；本轮测试用隔离服务验证流程，没有强制播放声音。真实飞行、设备音效与完整游戏焦点／帧率仍需实际验收。
4. 编辑器是原生 WPF 基础节点编辑器，提供缩放、平移、两端口连线、属性和 JSON；不是 Unreal Blueprint 的完整复刻。结构上限为单树 512 节点、受限嵌套深度。
5. 暂停停止决策与可取消动作；已显示的持续窗口保留其自己的关闭开关。默认不开启行为树，进程重启不会自动恢复运行中的任务。
6. 不加载第三方节点 DLL，不实现录制／回放／LLM 新功能。下一阶段优先接入录制回放和状态判定样本，用可重复轨迹验证阶段阈值及提示频率，再补载具配置与插件扩展。
7. 没有在此报告编造 CPU/GPU 或游戏 FPS 数字。后台默认 5 Hz，标记插值是约 30 Hz 的有限动画，编辑器监视仅在窗口打开时刷新。
