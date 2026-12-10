# 返航、雷达与击杀反馈更新（2026-12-10）

## 战后燃油告警及进场检测修复

实机读到退出驾驶后 `/mission.json` 仍为 `running`，`state/indicators` 仍为有效，空速与燃油同时归零，地图无自机。新增驾驶证据门控：这组残留值不激活自动飞行监控。明确战局结束、等待、失联和过期数据也停止自动告警，取消等待及正在播放的游戏提示；保留玩家主动查询及普通桌面通知。生命周期退出 Active 后，燃油告警直接返回，不在清队列后继续生成新告警；行为树燃油动作另行检查会话及飞行遥测有效性。

恢复有效驾驶数据会回到 Active。高度突变结合不符合垂速的变化、燃油补充／地图或载具切换，可推测新出击并重置提醒。死亡后无地图自机时，高度变化超过 500 m 还需飞行恢复或燃油补充，持续确认 1 秒后才恢复；同位置有效残骸不恢复。正常爬升、单独高度变化、短暂网络恢复不当成重新出生，不因此退出 RTB。此机制是遥测证据判断，不能精确识别游戏画面、自由视角或所有重生情形。

诊断入口：`hover copilot.session.status`。SessionEvidenceChecks 验证实机残留数据、真实零油滑翔、跑道停机、战局结束、网络恢复、正常爬升及无地图重生；WPF 检查验证结束和加载状态不会重新入队 Fuel critical。

## 陆战补丁

击杀信息移除武器栏，显示战报括号中的本车→敌车；`tankModels/` 前缀仅用于本车型号清理，不能充当敌车来源。确认击杀音频与飞机遥测有效性解耦，修复陆战击杀已入队却被队列丢弃的问题。

声音选择器提供叮、COD MWIII、战地 1 三个选项。后两项为社区样本，来源与处理见 [音效说明](../src/HoverHub.App/Assets/CombatEffects/README.md)。音效默认开关保留用户设置，需勾选击杀短音效；等级自定义文件仍优先。

副驾驶设置新增“陆战副驾驶”：维修开始报告游戏返回的秒数；沿用既有近零倒计时完成判定报告维修完成；乘员数减少时报告剩余人数；待发弹 ≤2 发持续 1 秒提醒一次，阈值可调 0–20。待发弹不是全车总备弹，缺失字段不算作零。死亡、断线、过期、换车重置；维修取消不报完成。

状态报告／异常检查在陆战有效时返回乘员、待发弹和维修时间。数字台词使用现有语音后端，严格录音模式缺少对应音频则仅显示字幕。行为树可选 `ground.valid/vehicle/crew/total_crew/ready_ammo/repair_seconds/repairing`；仍保留飞机遥测的独立有效性，不让坦克触发飞行告警。炮手、驾驶员等未校准状态码不推断伤亡。

补丁验证：GroundCopilotChecks、CombatFeedbackChecks、WarThunderChecks 和隔离 WPF 击杀反馈检查通过。当前实机 8111 返回 F-15C，陆战提醒用模拟仪表及既有维修记录测试，未宣称已实战验证。

## 使用

- 按住 Alt + 鼠标右键打开指令轮盘，指向条目后松开右键执行；中心、圈外、Esc 或提前松开 Alt 取消。分页到头停止，不循环。
- 悬停 RTB／Landing 项打开机场子轮盘，选择本次出击记录的附近机场。最后一页可以手动选择 AUTO、ENTRY、CLIMBING、ENGAGING、RTB、APPROACHING、DEAD。
- RTB 只显示地图航线，进入进近范围并确认后切为 APPROACHING，再显示降落辅助。RTB、APPROACHING、DEAD 不触发 Engaging／Hot／Cold。
- 返航设置可以调整出生附近机场记录范围、起落架提醒距离、通用进近 IAS 和下降率阈值。阈值需要按机型调整。机场高度未知时不提供垂直精确引导。
- 首张轮盘页可查询击杀者战绩，命令页还有自动查询开关。继续使用已有 ThunderSkill／StatShark／官方页面入口；网站验证或无资料会如实返回。
- 击杀声音设置分别控制语音、短音效、音效音量，以及普通／双杀／三杀／四杀／更多多杀／五连杀／十连杀的 WAV。支持试听、导入、恢复内置。
- 自定义 WAV：最大 4 MiB，PCM 或 32 位浮点、单／双声道、8–96 kHz；语音最长 12 秒，音效最长 2 秒。导入副本保存在用户数据目录，不改变原文件。
- 通知页新增形变、下方通知卡、数据流三种布局。后两种在同一个主窗口下延展并保留顶部数据；数据流最多 1–5 条。普通通知进入历史，即时飞行反馈不进入历史。

## 行为与数据边界

附近机场归属是按用户指定的出生位置距离推断，不是 8111 确认的阵营。中途启动可能无法还原真实出生点；无可靠机场时不生成返航航线。选定目标保持锁定。换地图、会话结束、死亡和过期遥测清理对应导航输出。

进近提醒包含起落架未放、IAS 过高、下降率过大及符合条件的飞越跑道复飞建议；不操纵飞机。地面滑跑不判作复飞。手动 DEAD 只改变助手状态，不声称读取到游戏死亡。

RWR 支持黄色／橙色／红色符号候选，只输出方位。不能从该图标可靠识别导弹类别或距离。机载雷达先去网格／扫描长线，再识别目标头部；小闭合框只代表框选视觉候选。两项截图实验继续默认关闭，不新增持续截图任务。

击杀反馈覆盖陆战，读取真实击毁事件与去重记录；多杀按实际确认事件评级。Over G 使用更短、更急的固定录音。179 条固定英文录音均有精确文本匹配；中文和动态数值沿用现有回退策略。全部台词见 [COPILOT_PHRASES.md](COPILOT_PHRASES.md)。

## 验证及限制

- VoiceChecks：状态机、门控、轮盘、机场锁定、进近／复飞、未知和过期数据、击杀等级、自定义音频及全部 179 条录音覆盖。
- MorphChecks（isolated + combat-feedback）：真实 WPF 窗口布局、通知卡／多条数据流、陆战击杀与重复事件、声音配置导入和路由。隔离用户数据，不播放测试音频。
- RadarProjectionChecks：用户提供的雷达截图、正常目标、网格／扫描线排除、小框候选、黄色 RWR 以及既有地图投影检查。
- 行为树微基准约 0.03 ms/tick（无动作）；这不是游戏 CPU／GPU／FPS 测量。实际游戏、不同 DPI／显示器与声音听感仍需人工验证，未宣称已完成实战验收。

## 主要改动

Core：ReturnNavigation、BattlefieldStateMachine、VoiceCommandWheel、RadarSymbolDetector、RwrProjection、CombatAudio、CopilotVoice。

App：ReturnNavigationModule、ReturnRouteDrawing、RunwayApproachModule、CopilotCommandWheel、VoiceCommandWheelWindow、CombatAudioModule、NoticeLayouts、UnifiedHud、HudMeasuredContent、WarThunderPlayerStats，以及现有遥测／语音／地图模块接线。

测试和资源：VoiceChecks、MorphChecks、RadarProjectionChecks、原始雷达截图测试素材、新增短音效和固定语音、导出台词和预设。未更新暂停的 DS 交接资料。
