# 机型性能数据导入

入口：主 HUD → 偏好 → Copilot →「自动飞行提醒 · 逐机型阈值」→「导入机型数据 JSON」。

「导出机型数据／示例」可导出当前导入库；尚未导入时导出六种内置机型。仓库示例为 `presets/aircraft-performance.json`。

## 匹配和提醒

- 以 8111 的 `aircraft.type` 匹配 `id`、`name` 或 `aliases`，仅忽略大小写、空白、连字符和下划线，不进行模糊匹配，不把 F-15E 的数据套给 F-15C。
- 已手动保存的逐机型提醒设置优先，包括手动留空关闭某项。其次使用导入库，最后使用内置库；未知机型不填造速度限制。
- IAS 默认在 `iasLimitKmh - iasWarningMarginKmh` 提醒，Mach 默认在 `machLimit - machWarningMargin` 提醒。提前量默认 50 km/h 和 0.05 Mach，是可编辑的提醒策略，不是 Wiki 数据。
- 最大速度及其高度仅用于性能参考，不作为超速阈值，不据此虚构完整速度—高度曲线。现有告警确认时间、去重、迟滞及过期数据处理继续生效。
- 读取当前机型后可查看性能来源，并修改提醒线；手动保存后该机型不再随导入库改变提醒设置。

## 文件格式

```json
{
  "schemaVersion": 1,
  "speedUnit": "km/h",
  "altitudeUnit": "m",
  "aircraft": [
    {
      "id": "f_15e",
      "name": "F-15E",
      "aliases": [],
      "source": "https://wiki.warthunder.com/unit/f_15e",
      "mode": "RB-reference",
      "maxSpeedKmh": 2718,
      "atAltitudeM": 10668,
      "iasLimitKmh": 1629,
      "machLimit": 2.55,
      "iasWarningMarginKmh": 50,
      "machWarningMargin": 0.05
    }
  ]
}
```

缺失数据写 `null`，不能填 0。最大速度与对应高度须成对填写或同时为 `null`。`source` 可填写来源网址或手工记录说明，不会访问或执行文件中的网址。当前仅接收 RB 完全体参考数据；不支持从 PDF、截图、Wiki 网页自动抓取。

单文件上限 1 MiB、256 架、每架 20 个别名。拒绝错误单位、未知字段、非法数值、重复 ID／别名和与不同内置机型冲突的名称。全部校验成功并保存后一次性切换，失败保留旧库。一次导入替换上次导入库；内置库仍保留，使用相同 ID 可覆盖对应内置条目。数据保存在现有 `layout.json`，重启后恢复。

内置资料来自 2026-12-09 查询的 War Thunder Wiki，各条目保留独立来源链接；游戏更新后可通过 JSON 覆盖。包含 F-15EX、F-15E、Su-30SM2、J-10C、EF-2000、Rafale C F3。

## 本次验证

定向检查覆盖六机型数据往返、单位与版本、异常和非有限数字、别名冲突、不同机型隔离、手动设置优先（包括留空）、导入覆盖与现有超速监控联动。另编译 WPF 主程序。未声称在真实游戏中验证各飞机物理极限。
