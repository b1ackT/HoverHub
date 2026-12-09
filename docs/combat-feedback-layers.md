# 击杀反馈分层设置（2026-12-10）

入口：战雷面板 → Copilot V0.3 → 即时提示与击杀反馈。

- 中心标记默认 0.25 秒，范围 0.1–5 秒。
- 旁侧信息默认 1.6 秒，范围 0.4–10 秒。
- 两层可独立隐藏、选择图标；中心标记可调大小。
- 内置斜十字、正十字、菱形、圆点、星形和无图标。
- 两层均可导入本机 PNG，最大 2 MiB / 2048×2048；保留原图片透明度，导入后复制到本地用户数据目录。
- 击杀特效共用一个无背景、非激活、鼠标穿透窗口；主 HUD 即时提示的停留时长独立设置，不进入普通通知历史。

命令例子：
```
hover hud.combat.configure --markerSeconds 0.25 --infoSeconds 1.6 --marker x --infoIcon star
hover hud.combat.configure --showMarker off --showInfo on
hover hud.combat.configure --markerImage C:\icons\hit.png
hover hud.combat.preview --rating double
hover hud.combat.status
```

验证：Core 配置边界检查，WPF 独立时长（双向）、新事件中断旧计时、PNG 导入及无效图像拒绝、透明像素、鼠标穿透和非激活检查通过。未进行实战人工验收。
