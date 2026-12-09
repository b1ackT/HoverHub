"""Export the actual bilingual registry, including inactive IDs and query templates."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
bank = json.loads((root / "presets/copilot-v03/voice-bank.json").read_text(encoding="utf-8-sig"))
aliases = {
    "Status report": "综合状态", "Fuel check": "燃油与估计续航", "Engine check": "发动机读数",
    "Airspeed check": "IAS／TAS", "Altitude check": "海拔高度", "Heading check": "机头航向",
    "Position report": "地图归一化 X／Y", "Warning check": "当前阈值提醒及未确认项",
    "Airfield check / Approach briefing": "目标入口距离、跑道航向偏差、机场归属与标高限制",
    "Flight time": "有效飞行遥测累计时间", "Kill count": "本次连接确认战果",
    "Sortie report / Debrief": "有效遥测时间、确认战果、高度／IAS 范围、连续有效片段燃油消耗；出击边界与接地质量未确认",
    "Landing checklist": "起落架百分比、襟翼百分比、IAS；请自行核对当前机型限制",
    "Preflight checklist": "燃油质量、襟翼百分比；机型专属限制未配置",
    "Say again": "重复上一条仍有效的播报；过期或实时数据失效则使用 data.insufficient",
}
def cell(s):
    return s.replace("|", "\\|").replace("\n", " ")

lines = ["# Copilot 全部播报台词清单", "", "由实际 Voice Bank 导出，2026-12-09。包含全部变体、禁用项及动态报告模板。", "",
         "“可用”表示可在行为树／本地指令中选用，不等于每条都会默认自动触发。英文固定录音使用独立英式男声 George；中文和动态数值默认回退 Windows 语音。严格录音模式不合成缺少录音的文本，只显示字幕。", "",
         "## 固定台词（逐条列出）", "", "| ID | 中文（全部变体） | 英文（全部变体） | 状态／原因 | 优先级／冷却 |", "|---|---|---|---|---|"]
for p in bank:
    status = "可用" if p["available"] else "禁用：" + p["unavailableReason"]
    lines.append("| " + " | ".join([p["id"], "<br>".join(cell(x) for x in p["chinese"]), "<br>".join(cell(x) for x in p["english"]), cell(status), f"{p['priority']} / {p['cooldownSeconds']:g}s"]) + " |")
lines += ["", "## 动态报告（数值从同一有效快照填入）", "", "以下不是固定录音，花括号表示实时读数；未知字段读作 unavailable／未知。", "",
          "| 指令 | 中文内容模板／项目 |", "|---|---|"]
for command, template in aliases.items():
    lines.append(f"| {command} | {cell(template)} |")
lines += ["", "### 主要英文完整模板", "",
          "- Status report: `Altitude {altitude} m; Indicated airspeed {ias} km/h; Heading {heading} °; Estimated phase {phase}`",
          "- Fuel check: `Fuel mass {fuel} kg; Fraction of initially reported fuel {percent} %; Estimated endurance {minutes} min`",
          "- Engine check: `Engine one RPM {rpm} RPM; Oil temperature {oil} °C; Water temperature {water} °C`",
          "- Airspeed check: `Indicated airspeed {ias} km/h; True airspeed {tas} km/h`",
          "- Altitude check: `Altitude {altitude} m`",
          "- Heading check: `Heading {heading} °`",
          "- Position report: `Map X {x}; Map Y {y}`",
          "- Warning check（燃油提醒）: `Fuel is below the configured warning threshold.` 或 `No configured fuel warning is active.` 随后附当前飞行提醒摘要。",
          "- Warning check（结尾）: `Unconfigured limits, missile classification and touchdown quality remain unverified.`",
          "- 当前无阈值异常: `No configured aircraft threshold alert is active; unavailable items are not confirmed safe.`",
          "- 提醒关闭: `Automatic aircraft alerts are disabled.`",
          "- Airfield check / Approach briefing: `Target threshold distance {distance} m; Runway heading error {heading_error} °. Airfield ownership is unverified. Unknown elevation means no vertical guidance.`",
          "- 缺少导航几何: `No verified navigation geometry is available.`",
          "- Flight time: `Accumulated valid flight telemetry {seconds} s`",
          "- Kill count: `Confirmed kills since connection {count}`",
          "- Sortie report / Debrief: `Local report: Valid flight telemetry time {seconds} s; Confirmed kills since connection {count}; Recorded altitude range {min}–{max} m; Recorded IAS range {min}–{max} km/h; Fuel used across continuous valid segments {fuel_used} kg. Sortie boundary and touchdown quality are not confirmed.`",
          "- Landing checklist: `Landing information checklist. Gear {gear} %; Flaps {flaps} %; Indicated airspeed {ias} km/h. Verify the correct limits for your aircraft.`",
          "- Preflight checklist: `Preflight information checklist. Fuel {fuel} kg; Flaps {flaps} %. Aircraft-specific limits are not configured.`",
          "", "### 完整性／状态附加句", "",
          "- 无快照：`I don't have a telemetry snapshot yet.`／“还没有可用的遥测快照。”",
          "- 遥测失效：`Live instruments are unavailable. I won't read old data as current.`／“实时仪表不可用，不会将过期读数作为当前数据播报。”",
          "- 机场归属未验证：`Airfield ownership is unverified; please confirm the selected destination.`／“机场归属未核实，请确认所选目标。”",
          "- 导航数据缺失：`Navigation data is unavailable; the request remains selected.`／“导航数据不可用，已保留请求状态。”",
          "- 语音测试：使用上表 `session.ready` 台词，字幕标记为语音测试；有固定录音时使用音频包。",
          "- 原有语音测试／云端总结等非固定文本保持原功能；云端回答由实际回复生成，无法穷举为固定台词。它们也遵守统一队列和录音／回退模式。",
          "", "## 旧版问答／手动模拟的保留模板", "",
          "- 旧版本地总结：`最近60秒记录了{recent}次击毁。本次连接已确认记录{count}次击毁。`",
          "- 旧版连杀查询（已确认）：`当前已确认连杀数为{streak}。`",
          "- 旧版连杀查询（未确认）：`连杀起点未确认；可以手动重置起点。`",
          "- 旧版事实前缀（云端回复使用时）：`本次连接已确认记录{count}次击毁。`、`最近60秒记录了{recent}次击毁。`、`当前已确认连杀数为{streak}。`，后接通过校验的模型回复。",
          "- 手动十次战果模拟按钮：`模拟播报。漂亮，拿下一个！本次连接已记录10次击毁。`（模拟提示，不能当真实战果）。",
          "- 用户自定义行为树 Speak 文本和经授权的云端自由回复可以变化，不属于可穷举的固定音频台词库。",
          "", "## 使用边界", "",
          "- Engaging 是机动与已核对加力指令的情境推断，不代表已发现或锁定敌人。不会操作飞机、油门或武器。",
          "- “Let's hunt some wild dogs.” 是用户指定的游戏情境变体，与普通 Engaging 台词随机切换；可通过录音试听按钮单独听这句。",
          "- 燃油百分比相对 Mfuel0，不代表油箱容量。温度、速度和失速风险按当前机型的用户阈值判断；没有配置就不伪造。",
          "- 没有可靠数据的接地质量、导弹分类与出击边界继续保留禁用。",
          "", f"共 {len(bank)} 个 ID；{sum(p['available'] for p in bank)} 个可用 ID；可用英文变体 {sum(len(p['english']) for p in bank if p['available'])} 条。", ""]
(root / "docs/COPILOT_PHRASES.md").write_text("\n".join(lines), encoding="utf-8")
print(lines[-2])
