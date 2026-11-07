# 8111 字段汉化与数值解释

日期：2026-11-06。此表是显示层字典，不改变接口数据、采集频率或业务判断，不自动切换截图方案。中文名称、原始英文、原值、单位和解释可在组件库／详情的悬停提示查看；自定义标签保留。

## GitHub 对照来源

- [CreeperUX/WT-8111-Neo，中英 API 参考](https://github.com/CreeperUX/WT-8111-Neo/blob/main/WT_8111_API_REFERENCE.zh-CN.md)：对照 ground indicators、state、map_info 的字段及样例。它明确说 crew_distance 具体语义仍需验证；LWS/IRCM 曾观测 -1 为不可用。该项目文档不是 Gaijin 官方完整枚举规范。
- [lucasvmx/WarThunder-localhost-documentation](https://github.com/lucasvmx/WarThunder-localhost-documentation)，尤其 [Indicators](https://github.com/lucasvmx/WarThunder-localhost-documentation/blob/master/Indicators/Indicators.md)：航空字段和返回样例；不少字段的 description 是空白，不能据此认定单位。
- [SpaceCapo/warthunder-byoh/data/fields.json](https://github.com/SpaceCapo/warthunder-byoh/blob/main/data/fields.json)：可检索航空 api_key、endpoint、unit；很多 indicators 单位也是空的，因此不能把所有仪表数值都当成物理量。
- [PowerBroker2/WarThunder/telemetry.py](https://github.com/PowerBroker2/WarThunder/blob/master/WarThunder/telemetry.py)：航空解析的实际例子。该实现同时要求 indicators/state 有效，不能直接搬到地面载具，因为陆战 state:false 并不意味着 indicators 不可用。

## 本机实际样例

当前抓到 `army=tank`、`type=tankModels/us_m1a1_hc_usmc`、`valid=true`。以下只是该次采样，不代表所有载具或时刻。

| 英文字段 | 中文 | 样例 | 可以怎样解释 |
|---|---|---:|---|
| rpm | 发动机转速 | 700 | 700 转/分 |
| first_stage_ammo | 待发弹药数量 | 15 | 待发／首级弹药架 15 发，不是总备弹 |
| crew_current / crew_total | 现存／编制乘员 | 4 / 4 | 当前返回 4 人，总数 4 人 |
| gear / gear_neutral | 档位编码／空挡基准 | 4 / 4 | 编码相等，疑似空挡；不能写成前进四挡 |
| speed | 速度仪表原值 | 0 | 静止采样不能校准单位；不直接添加 km/h 或 m/s |
| stabilizer | 火炮稳定器状态 | 1 | 疑似启用；其他枚举仍待实机切换对照 |
| has_speed_warning | 速度告警标志 | 0 | 疑似无告警；不是速度 |
| driving_direction_mode | 驾驶方向模式 | 0 | 状态码 0，不擅自等同前进或自动模式 |
| cruise_control | 巡航控制状态／级别 | 0 | 编码，不是目标速度 |
| lws | 激光告警系统状态 | -1 | 对照项目曾观测 -1 为不可用；其他状态不能推导方位、距离 |
| ircm | 红外对抗系统状态 | 1 | 疑似启用；不是热诱弹数量 |
| roll_indicators_is_available | 横滚指示是否可用 | 0 | 疑似不可用，不是横滚 0 度 |
| crew_distance | 乘员相关参数（待核对） | 1 | 量纲与枚举未确认，不能直接说 1 米、100% 健康或换人完成 |
| gunner_state / driver_state | 炮手／驾驶员状态码 | 0 / 0 | 不把 0 擅自解释成死亡或正常 |

档位只把“gear 与 gear_neutral 相等”标为疑似空挡。非零偏移不自动换算 F1/R1，需用不同载具的前进、空挡、倒车逐项核对。

## 航空与地图字段

- state 的 `IAS, km/h`、`TAS, km/h` 是指示／真空速；`H, m` 是高度；`M` 是马赫数；`AoA, deg` 是迎角；`AoS, deg` 是侧滑角；`Ny` 是垂直过载；`Vy, m/s` 是垂直速度。
- `Mfuel, kg`／`Mfuel0, kg` 分别显示剩余／初始燃油质量；`gear, %` 是起落架位置，与地面 indicators 的 gear 档位编码完全不同。
- `power 1, hp`、`RPM 2`、`water temp 1, C` 等按发动机序号解释。单位直接采用字段标注；0.5% 不再乘以 100，负的垂直速度、角度和舵面输入可以是有效数据。
- indicators 的 fuel、speed、姿态仪和高度表指针保留仪表原值，不能一律当成 kg、km/h、度或完整海拔。
- map_generation 是地图批次编号；hud_type 的已观测映射是 1 地面、0 空中；grid_zero 不是玩家位置。地图平面坐标范围不能提供完整地形高程。

## 实现和检查

`src/HoverHub.Core/WarThunderFieldCatalog.cs` 保存中文、单位、解释、依据与显示规则；`WarThunderDisplay.cs` 对组件库及已添加原始字段接入字典；`WarThunderDataPanel.cs` 更新字段详情；`TileGalleryEditor.cs` 支持同时搜索中文、英文 key 并显示解释。

未识别字段保留原文和原值；空值显示“—”，非法非有限数值显示不可用。负的弹药、乘员等计数不当成真实负数量。当前界面只解释实际返回的字段，不把别的载具字段补成零。

针对性测试覆盖字段来源隔离、英文／中文查找、单位与负值、未知字段保留、状态码不伪装乘员健康，以及原始组件添加和自定义标签保留。此轮不要求重新验收整个 HUD 或游戏功能。

## 条件字段保留修正

组件库与仪表字段详情不再只列当前一帧。保存曾发现过的字段名称，并与当前返回字段、用户已添加的原始组件合并；暂缺值显示“暂无数据”，不删除组件、不用旧值冒充当前值。未知英文同样保留，字段重新出现后自动恢复。历史名称缓存设有数量边界，但当前返回字段和用户已配置字段始终单独合并，不因缓存到达边界被隐藏。

条件字段不能凭静止试驾或一次普通行驶就判定不存在，也不能把乘员状态码假装成维修倒计时。维修时间的后续实测结论见下一节。

2026-11-06 后续确认：升级前多份 layout.json 备份确实配置过 `indicator:repair_time`，当前配置中缺失。因此不能把“当前未返回”当成“用户原本没有该组件”。已恢复原组件，并把维修剩余时间作为始终可添加的条件字段入口。2026-11-07 启动新版后确认该组件仍保留胶囊与详情显示设置。

## 维修字段实测确认（后续修正）

2026-11-06 用户确认正在维修时，本机载具（内部型号 ussr_t_72b3_arena_m） 的 `/indicators` 新增 `is_repairing:1` 和 `repair_time`。连续采样看到 repair_time 约从 28.2 递减到 0.8，其中直接采样约 7 秒内由 11.5 降到 4.3，符合剩余秒数；维修完成后两个字段消失，而 valid 仍为 true。因此本次样本确认 repair_time 是维修剩余秒数，名称更新为“维修剩余时间”，is_repairing=1 为“正在维修”。此前“单位待核对”的结论已由此样本更新；不再把它当成不存在的字段。

缺失时保留组件并显示暂无数据，不假装仍在倒计时，也不将所有载具的缺失统一解释为 repair_time=0。未观察到 is_repairing=0 的实际返回，其他枚举仍保留原值。最小实测样本保存在 `tests/fixtures/war-thunder-repair.json`，不包含玩家战报。

条件判断以“正在维修”为准；不能把正常驾驶时缺失当成仅正式对局才支持。此次没有对试驾维修做独立对照，不声称试驾一定不提供。维修估算可能因进程或额外受损调整，始终使用接口当次返回，不假定整段必须严格匀速下降。
