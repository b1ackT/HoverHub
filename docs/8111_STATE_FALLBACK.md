# 8111 state 独立降级修复

2026-12-09 本机只读采样发现：`state` 返回 `valid: true`，有明确单位的空速、高度、垂直速度、过载、燃油及发动机字段；`indicators` 同时仅返回 `valid: false`。这能证实两个接口的有效性不同，不能据此断定游戏已更改协议。

旧实现将 `WarThunderFlight.Read`、飞机组件选择、Copilot 状态判断及实时动作检查共同依赖于有效 indicators／机型／Player 地图标记，导致有效 state 被连带屏蔽。

修复内容：

- state 根据自身 valid 和明确飞机字段独立读取；不将已有明确地面载具重新判成飞机。
- HUD 自动选择飞机数据布局，并显示「飞行 state 可用 · 机型未知」。
- Copilot 的空速、高度、燃油、发动机及通用 G 提醒不再依赖地图位置或机型 ID。
- 缺少机型时不套用任何六机型专属速度限制；缺少地图／航向／座舱姿态时保持 Unknown，不生成导航或姿态数据。
- 原始字段区先列 state，保留历史 indicators 字段名称并明确接口来源；无效接口不沿用历史数值。
- 保留已有时效检查、状态确认、告警去重与实时动作白名单。

## JSON 采样

使用 PowerShell 7 运行 `tools/Capture-WarThunder8111.ps1`，会在 `artifacts/8111-capture/<时间>/` 保存五个公开本机接口的原始响应，以及逐接口状态和时间。无需安装抓包软件，不访问游戏进程，也不采集 hudmsg／gamechat。

## 验证

已通过捕获的 state JSON 回放、state/indicators 独立性、缺失字段、无地图／机型、过期／无效状态清理、地面载具隔离、通用告警及现有行为树检查；WPF 定向集成检查确认组件显示、原始字段区、Copilot Blackboard 与失效清理。未虚构机型、地图坐标、航向或相机姿态。
