# 击杀者战绩查询

## 当前实现

战雷页新增“击杀者战绩 · ThunderSkill / 官方搜索”。8111新增中文击毁／击落战报中，只有被击毁方完整名字精确等于用户已确认游戏名，才识别对手；首批仅建基线，重复战报不重复触发，换图／修改本人名取消旧查询。本人独立坠毁没有攻击者，不继续关联上一个对手。

默认不自动查询外站；点击“一键查最近击杀者战绩”，或开启明确说明会发送昵称的自动查询。也可主动按昵称查询。查询只发送账号昵称，不发送截图、完整战报、聊天、API Key或账号凭据。支持系统代理／直连。普通死亡事件不弹窗口、不打开网页、不抢游戏焦点；“按昵称查询”才主动打开桌面输入窗。

数据来源为ThunderSkill公开JSON导出，GET `/en/stat/{escapedNickname}/export/json`。该入口由原站自己的[导出页面](https://thunderskill.com/en/stat/DongZilla/export)公开链接。界面默认历史RB，可选AB/SB；只读取选定模式的 `winrate`、`kd`、`mission`。`kpd`为站点效率值，不能当K/D，因此不作为K/D显示。

中队显示前缀如 `=TAG= Name`、`[TAG] Name`、`-TAG- Name` 去除后，原始完整攻击者名称与查询账号名同时明确显示。Unicode和 @psn/@live 等平台后缀保留，返回 `stats.nick` 必须精确一致，否则拒绝显示，避免模糊匹配查到另一个玩家。

显示原站 `last_stat` 更新时间，不把它解释为UTC，也不把查询时间当档案更新时间。档案超过30天会显示旧存档提示。缺失数字显示—，不臆造为0；站点隐藏／403、限流、错误JSON、未知模式、超时等显示不可用，并提供用户主动打开的ThunderSkill网页及官方玩家搜索。不会自动调用站点Update或其他POST。

胶囊集成由主窗口使用 `PlayerStatsCapsuleCaption`（短存档摘要）和 `PlayerStatsCapsuleToolTip`（昵称、载具、完整指标和原站时间）接入现有数据区。默认显示60秒；新死亡、换图、重连使旧对手和旧请求失效。请求8秒超时／256KiB上限，成功缓存15分钟，缓存最多128项。

## 实测与限制

2026-11-02本机使用系统代理和禁用代理两种方式，请求ThunderSkill资料HTML均403，但官方公开JSON导出均200。针对一名真实已出现的击杀者，JSON返回精确昵称及RB数值；其原站时间为2024-10-01，确实是旧存档，不代表当前状态。StatShark此前仍403，因此首选替代源不依赖它。

[ThunderSkill官方FAQ](https://www.thunderskill.com/en/stat)说明数据按用户请求更新且更新受24小时间隔限制，隐藏资料会阻止公开JSON，部分海军／直升机等数据不可靠。这些限制不会通过绕过认证或反机器人保护处理。

## 验证

`dotnet run --project tests/HoverHub.PlayerStatsChecks -c Release`

验证准确死亡匹配、零宽字符、中队前缀、启动基线、去重、换图、坠毁清旧对手、昵称不一致拒绝、AB/RB/SB独立、null/负数/越界数值、时间字段、固定公开GET入口、缓存、403／大响应与取消。

加 `--live` 仅请求公开战绩导出，不读游戏、不动助手、不调用付费API。该实测已通过。


隔离UI检查：`dotnet run --project tests/HoverHub.PlayerStatsUiChecks -c Release` 使用临时设置、模拟死亡和HTTP假响应验证查询按钮、真实字段呈现、旧存档提示、胶囊属性、无弹窗和换图清除；不启动第二个命令服务器、不动运行中的助手、不访问游戏或外网。
