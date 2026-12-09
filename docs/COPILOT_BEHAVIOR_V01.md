# Copilot V0.1：本地行为树

入口：战雷页“Copilot V0.1 · 行为树编辑器”。默认关闭，点击“运行／应用”才开始决策；“暂停”停止决策并取消可取消任务。现有语音／DeepSeek Copilot 保留，此模块不自动开启云端请求或操纵飞机。

## 使用

1. 连接原有 8111 实时源，打开编辑器。Blackboard 页显示值、类型、单位、来源、更新时间和有效性。
2. 默认树包含遥测失效提醒、降落模式机场引导、起飞／默认 HUD 和低燃油提醒。战雷页模式选择 normal / landing；降落模式须先手选机场／跑道。
3. 左侧拖拽或双击创建节点；拖动节点标题移动；点击父节点 ○ 再点击子节点 ● 连线。右侧编辑参数、调整子节点顺序或断开连接。复制／删除按钮、Delete 与 Ctrl+C 可用。
4. 中键平移，Ctrl+滚轮缩放；“适配视图”查看全树。属性修改后点“应用节点参数”。保存和加载、撤销重做、自动布局及 JSON 导出均可用。子树从顶部选择，可独立编辑。
5. “保存”仅保存草稿，不改变运行树。“运行／应用”先验证，再复制并原子替换运行版本。错误树不能运行或覆盖原运行版本。
6. 离线模拟页填写 JSON，勾选模拟后点击应用，再运行。模拟动作只写日志，不播放语音／音效，不改变真实 HUD、模式或导航。切回真实遥测会暂停，需重新运行。

灰色代表当前未执行；绿色 Success、红色 Failure、黄色 Running。节点显示执行时间，悬停可看判断结果和失败原因；离开执行路径的节点保留上次结果，但变灰。底部日志有动作与状态转换记录。

## 架构与数据

复用 WarThunderClient → ApplyWarThunderSnapshot → FeedBehaviorTelemetry。后台决策循环从不可变输入引用创建一个强类型 Blackboard 快照；每次 Tick 的全部节点共用该快照。决策线程不等待 UI、语音或音效完成。没有第二套 HTTP 采集器。

生命周期 Offline / Loading / Active / Ended、飞行阶段 Unknown / Ground / Takeoff / Climb / Cruise / Descent / Approach / Landing、数据状态 Valid / Partial / Stale / Disconnected 分别记录。阶段支持 2 秒确认、爬升／下降滞回、转换原因及各维度进入时间。遥测超过 1500 ms、时间异常或字段不足会降级，不将缺失值写成零。

飞行阶段是规则推测。例如只有已校准跑道附近的高度、低速和低垂速共同支持时才推测 Ground；无法确认时保留 Unknown。fuel_percent 由 Mfuel/Mfuel0 计算，表示相对初始报告燃油，并非已知的油箱最大容量。缺少其中任何有效字段时为 Unknown。

BlackboardRegistry 注册逻辑变量元数据，Snapshot 校验 Boolean / Number / Text 类型。编辑器从注册表读取变量，不硬编码变量列表。原始字段的更新时间来自遥测采样时间，状态机与用户模式另有来源。

## 执行语义

- 默认 5 Hz，文档 tickHz 可改为 1–20。使用单调时钟处理 Delay 和 Cooldown。
- Root / Selector / Sequence 每次重新评估条件；优先级 Selector 可中断低优先级 Running 分支。
- Parallel 的 All：任一失败即失败、全部成功才成功；Any：任一成功即成功、全部失败才失败；终止时取消未完成的可取消子动作，终止结果保留到分支重新激活。Monitor：每 Tick 评估所有分支，持续 Running，用于独立监视服务。
- Once 在本次运行版本中成功一次后锁存；重新应用树会重置。Cooldown 成功后冷却；冷却中 Failure。Delay 等待后执行子节点，离开分支取消等待。
- Running 动作使用 Task/CancellationToken。离开分支清理可取消任务；Service 不因普通分支切换停止。暂停取消尚未结束的任务，但已经显示的持续 HUD／机场窗口由其自身开关管理。
- 实时动作在遥测失效时暂停；缺失／无效值的普通比较返回 Failure，IsValid/IsInvalid 可显式检查。动作还有执行前检查，异常变成 Failure，不伪造成功。
- 动作按资源与优先级仲裁，默认去重／冷却 3 秒，可用 priority / cooldown 调整。动作成功后在同一激活期间不每 Tick 重放。TTS 与现有语音任务避免重叠。

已注册 ShowNotification、PlaySound、Speak、ShowHUDModule、HideHUDModule、SetCopilotMode、ShowAirportGuidance、WriteLog。ShowHUDModule 选择并显示已有模块，不自动展开大面板；HideHUDModule 切离指定模块并收回胶囊。不存在的文件、静音、TTS 不可用、机场未选择等返回失败原因。

## 参数与文件

Condition 使用 variable / operator / value / max。operator 支持 Equal、NotEqual、GreaterThan、LessThan、Range、IsTrue、IsFalse、IsValid、IsInvalid。比较值须与变量类型一致。

Action 使用 action，以及 text / path / module / mode；可选 priority（0–100）、cooldown（秒）。Delay/Cooldown 使用 seconds。Parallel 使用 policy=All/Any/Monitor。Subtree 使用 tree 引用顶层 subtrees 中的名称。

SchemaVersion=1，节点包含 id/type/name/parameters/position/children；Position 仅是编辑器布局，运行状态不序列化。已提供 `presets/copilot/default-v1.json`。用户文件保存为 `%LOCALAPPDATA%/HoverHub/copilot-behavior-v1.json`，临时文件写完后原子替换，不包含邮箱或密钥。

验证包含 Root 数量、连接、环、孤立节点、父级重复、类型、变量、动作、参数与 Subtree 递归引用，以及节点数量／嵌套上限。未知 schema 不静默迁移。

ICopilotExtension 提供 Register / Observe，未来录制、回放、机场学习、载具配置、Utility AI、LLM 可通过注册变量和动作接入。当前不自动加载外部 DLL，也未启用这些后续模块；自定义节点类型的插件执行机制不属于 V0.1。

## 全屏引导与透明度

动态降落引导内新增“铺满当前屏幕”和“显示战机方向引导框”。框来自固定世界进近点转换后的本机相对方向，尺寸按距离作符号化编码；没有镜头姿态／FOV，不能宣称是精确的镜头三维跑道投影。窗口保持不激活、鼠标穿透，可收回原小窗；仍需真实有效位置和航向，缺失时清除引导。

透明设置改为背景／表面／描边的画笔 alpha。Window.Opacity 固定为 1，文字、图标和媒体前景保持清晰；范围允许 0–100%。地图底图、网格和进度背景分别处理，雷达原透明设置改为网格不透明度。网页自身绘制的页面背景不等于 WPF 背景，不保证由此滑块变透明。
