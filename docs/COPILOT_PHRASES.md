# Copilot 全部播报台词清单

由实际 Voice Bank 导出，2026-12-10。包含全部变体、禁用项及动态报告模板。

“可用”表示可在行为树／本地指令中选用，不等于每条都会默认自动触发。英文固定录音使用独立英式男声 George；中文和动态数值默认回退 Windows 语音。严格录音模式不合成缺少录音的文本，只显示字幕。

## 固定台词（逐条列出）

| ID | 中文（全部变体） | 英文（全部变体） | 状态／原因 | 优先级／冷却 |
|---|---|---|---|---|
| session.ready | 待命。 | Standing by. | 可用 | 30 / 60s |
| fuel.low | 油量偏低。<br>注意油量。 | Fuel low.<br>Check fuel. | 可用 | 80 / 180s |
| fuel.critical | 油量告急。 | Fuel critical. | 可用 | 100 / 60s |
| warning.recovered | 油量提醒解除。 | Fuel alert cleared. | 可用 | 30 / 60s |
| navigation.rtb | 收到，返航辅助。 | Roger. Returning to base. | 可用 | 70 / 0s |
| navigation.landing | 降落辅助，待命。 | Landing assist. Standing by. | 可用 | 70 / 0s |
| navigation.cancel | 导航已取消。 | Navigation cancelled. | 可用 | 70 / 0s |
| telemetry.lost | 遥测中断。 | Telemetry lost. | 可用 | 80 / 10s |
| telemetry.restored | 遥测恢复。 | Telemetry restored. | 可用 | 30 / 10s |
| data.insufficient | 无法确认。 | Unable to confirm. | 可用 | 70 / 0s |
| radio.silent | 收到，无线电静默。 | Roger. Radio silence. | 可用 | 70 / 0s |
| radio.active | 通信恢复。 | Back on comms. | 可用 | 70 / 0s |
| flight.climb | 我们正在爬升，我会留意仪表。 | We're climbing. I'll keep an eye on the instruments. | 可用 | 10 / 120s |
| flight.cruise | 目前处于平稳飞行阶段，我会继续留意仪表。 | We're in steady flight. I'll stay on the instruments. | 可用 | 10 / 180s |
| combat.confirmed | 漂亮！击毁！<br>目标拿下！<br>命中！击毁确认！ | Splash one!<br>Target down!<br>Good hit! Splash! | 可用 | 40 / 0s |
| sortie.ready | 准备好了，机长。 | Ready when you are, Captain. | 禁用：缺少可靠的本次出击开始确认 | 30 / 60s |
| flight.airborne | 升空了，状态不错。 | And we're airborne. Looking good. | 禁用：尚未验证接地到离地事件 | 30 / 60s |
| flight.quiet | 上面还挺安静的，不是吗？ | Quiet up here, isn't it? | 禁用：没有经确认的空域情境 | 10 / 180s |
| flight.mach1 | 马赫数一。 | Mach one. | 可用 | 30 / 60s |
| flight.mach1_1 | 马赫数一点一。 | Mach one point one. | 可用 | 30 / 60s |
| flight.mach1_2 | 马赫数一点二。 | Mach one point two. | 可用 | 30 / 60s |
| flight.mach1_3 | 马赫数一点三。 | Mach one point three. | 可用 | 30 / 60s |
| flight.long_climb | 我们已经持续爬升一段时间了，我会留意能量和燃油。 | We've been climbing for a while. I'll keep an eye on our energy and fuel. | 可用 | 30 / 180s |
| flight.long_descent | 我们已经持续下降一段时间了，留意空速和高度。 | We've been descending for a while. Keep an eye on our airspeed and altitude. | 可用 | 30 / 180s |
| flight.steady_cruise | 我们已经稳定飞行一段时间了，需要时可以叫我汇报。<br>座舱终于安静了一会儿。希望能多保持一阵。<br>你负责飞，我负责盯住这些数字。 | We've settled into steady flight. I'm here if you need a report.<br>A quiet cockpit. Let's keep it that way.<br>You fly. I'll keep the numbers in line. | 可用 | 10 / 300s |
| combat.engaging | 进入交战情境，保持警觉。<br>来猎几条野狗吧。 | Engaging. Stay sharp.<br>Let's hunt some wild dogs. | 可用 | 60 / 60s |
| combat.going_cold | 转冷。<br>规避。<br>转向脱离。 | Going cold.<br>Evading.<br>Turning. | 可用 | 60 / 20s |
| combat.going_hot | 转热。<br>接敌。<br>向前压进。<br>拿下他们。 | Going hot.<br>Engaging.<br>Pushing.<br>Let's get them. | 可用 | 60 / 20s |
| nav.winchester | 温切斯特，返航。 | Winchester. RTB. | 可用 | 70 / 0s |
| approach.gear | 检查起落架。 | Check gear. | 可用 | 80 / 20s |
| approach.speed | 进近速度偏高。 | Approach speed high. | 可用 | 80 / 15s |
| approach.sink | 下降率过高！ | Sink rate! | 可用 | 90 / 15s |
| approach.go_around | 复飞！ | Go around! | 可用 | 90 / 45s |
| stats.lookup | 正在查询玩家战绩。 | Checking player records. | 可用 | 70 / 0s |
| stats.auto_on | 自动查询已开启。 | Automatic lookup on. | 可用 | 70 / 0s |
| stats.auto_off | 自动查询已关闭。 | Automatic lookup off. | 可用 | 70 / 0s |
| engine.abnormal | 发动机读数有些不对劲。 | Something's off with the engine readings. | 禁用：缺少已验证机型限制值 | 80 / 30s |
| flight.speed_drop | 掉速过快，注意能量。 | Losing speed. Check energy. | 可用 | 80 / 30s |
| flight.high_g | 过载！ | Over G! | 可用 | 80 / 30s |
| flight.overspeed | 速度超限。 | Overspeed. | 可用 | 80 / 30s |
| flight.low_speed | 空速过低。 | Low airspeed. | 可用 | 80 / 30s |
| flight.high_aoa | 迎角过大。 | High angle of attack. | 可用 | 80 / 30s |
| flight.stall_risk | 失速风险，注意能量。 | Stall risk. Check energy. | 可用 | 90 / 30s |
| engine.oil_high | 油温偏高。 | Oil temp high. | 可用 | 80 / 30s |
| engine.water_high | 温度读数偏高。 | Water temp high. | 可用 | 80 / 30s |
| warning.threshold_clear | 提醒解除。 | Alert cleared. | 可用 | 30 / 30s |
| flight.low_altitude | 海拔低于提醒线。 | Altitude low. | 可用 | 90 / 30s |
| flight.sink_rate | 下降率过大。 | Sink rate. | 可用 | 90 / 30s |
| flight.gear_speed | 起落架速度超限。 | Gear overspeed. | 可用 | 80 / 30s |
| flight.flap_speed | 襟翼速度超限。 | Flap overspeed. | 可用 | 80 / 30s |
| recovery.low_altitude | 海拔已回升。 | Altitude recovered. | 可用 | 30 / 30s |
| recovery.sink_rate | 下降率已缓和。 | Descent easing. | 可用 | 30 / 30s |
| recovery.gear_speed | 起落架速度提醒解除。 | Gear speed clear. | 可用 | 30 / 30s |
| recovery.flap_speed | 襟翼速度提醒解除。 | Flap speed clear. | 可用 | 30 / 30s |
| map.airfield_near | 附近有机场。 | Airfield nearby. | 可用 | 30 / 90s |
| map.airfield_passing | 正在经过机场。 | Passing airfield. | 可用 | 30 / 90s |
| map.spawn_near | 附近有重生点。 | Spawn point nearby. | 可用 | 30 / 90s |
| map.spawn_passing | 正在经过重生点。 | Passing spawn point. | 可用 | 30 / 90s |
| map.objective_near | 附近有地图目标点。 | Objective nearby. | 可用 | 30 / 90s |
| map.objective_passing | 正在经过地图目标点。 | Passing objective. | 可用 | 30 / 90s |
| recovery.overspeed | 速度回到提醒线内。 | Speed back within limits. | 可用 | 30 / 30s |
| recovery.low_speed | 空速已回升。 | Airspeed recovered. | 可用 | 30 / 30s |
| recovery.high_aoa | 迎角已回落。 | Angle of attack recovered. | 可用 | 30 / 30s |
| recovery.high_g | 过载已回落。 | G-load normalized. | 可用 | 30 / 30s |
| recovery.oil_temp | 油温已回落。 | Oil temperature recovered. | 可用 | 30 / 30s |
| recovery.water_temp | 温度读数已回落。 | Water temperature recovered. | 可用 | 30 / 30s |
| recovery.speed_drop | 掉速已缓和。 | Speed loss easing. | 可用 | 30 / 30s |
| recovery.stall_risk | 失速风险减弱。 | Stall risk reduced. | 可用 | 30 / 30s |
| flight.descent | 正在下降。 | Descending. | 可用 | 30 / 90s |
| flight.approach_state | 接近进近航线，核对跑道。 | On approach. Check runway. | 可用 | 60 / 90s |
| flight.recovered | 好多了。 | That's better. | 禁用：请使用已确认的 warning.recovered 事件 | 30 / 30s |
| nav.rtb | 返航，回家。 | RTB. Heading home. | 可用 | 70 / 0s |
| nav.airfield_found | 找到我们的机场了。 | I've got our airfield. | 禁用：机场归属未确认 | 60 / 30s |
| nav.approach | 目前进近状态不错。 | Looking good so far. | 禁用：尚无完整机型进近合格判据 | 60 / 30s |
| gear.reminder | 别忘了起落架。 | Don't forget the gear. | 禁用：需接入可靠的进近构型检查 | 60 / 30s |
| gear.down | 起落架已放下，很好。 | Gear's down. Good. | 禁用：当前版本仅在主动检查单中报告原始百分比 | 30 / 30s |
| landing.touchdown | 好，落地了。 | And we're down. | 禁用：接地尚未可靠确认 | 30 / 60s |
| landing.smooth | 挺稳的，这次算你厉害。 | Smooth. I'll give you that one. | 禁用：接地质量尚未验证 | 10 / 60s |
| landing.hard | 嗯，跑道肯定感受到我们的热情了。 | Well, the runway certainly felt that. | 禁用：接地质量尚未验证 | 10 / 60s |
| landing.parked | 欢迎回家，机长。 | Welcome home, Captain. | 禁用：机场归属和停妥尚未确认 | 30 / 60s |
| combat.double | 两个拿下！<br>双杀，漂亮。 | That's two!<br>Two down. Nice work. | 可用 | 40 / 0s |
| combat.triple | 三个连着拿下！<br>某人今天运气不错啊。<br>三个，继续这个手感。 | Three in a row!<br>Someone is having a lucky day.<br>Three down. Keep it rolling. | 可用 | 40 / 0s |
| combat.fury | 四个，给队友也留几个吧。<br>四个，开始有意思了。 | Four down. Save some for the rest of us.<br>Four. Now we're getting somewhere. | 可用 | 40 / 0s |
| combat.multi | 这下有点炫技了。<br>他们会记住这次出击的。 | Now we're just showing off.<br>They're going to remember this sortie. | 可用 | 40 / 0s |
| combat.streak5 | 五连杀，给队友留几个。<br>五个，这都快成习惯了。 | Five in a row. Leave a few for the team.<br>Five. We're making a habit of this. | 可用 | 40 / 0s |
| combat.streak10 | 十个，谁看一眼记分板。<br>十个，这次有得记了。 | Ten down. Someone check the scoreboard.<br>Ten. That'll leave a mark. | 可用 | 40 / 0s |
| combat.five | 五个确认，今天状态真不错。 | Five confirmed. What a day. | 禁用：尚未绑定独立计数条件 | 40 / 5s |
| sortie.lost | 啧，刚才明明打得不错。 | Damn. We were doing well. | 禁用：没有可靠的本人出击结束事件 | 40 / 30s |
| sortie.restart | 重新开始，再来一次。 | Fresh start. Let's try that again. | 禁用：没有可靠的本人出击开始事件 | 30 / 30s |
| data.unknown | 这个暂时还无法确认。 | I can't confirm that yet. | 可用 | 70 / 0s |
| sortie.end | 飞行复盘交给我。 | I'll take care of the debrief. | 禁用：没有可靠的本人出击结束事件 | 30 / 30s |
| flight.mach1_4 | 马赫数一点四。 | Mach one point four. | 可用 | 30 / 60s |
| flight.mach1_5 | 马赫数一点五。 | Mach one point five. | 可用 | 30 / 60s |
| flight.mach1_6 | 马赫数一点六。 | Mach one point six. | 可用 | 30 / 60s |
| flight.mach1_7 | 马赫数一点七。 | Mach one point seven. | 可用 | 30 / 60s |
| flight.mach1_8 | 马赫数一点八。 | Mach one point eight. | 可用 | 30 / 60s |
| flight.mach1_9 | 马赫数一点九。 | Mach one point nine. | 可用 | 30 / 60s |
| flight.mach2 | 马赫数二。 | Mach two. | 可用 | 30 / 60s |
| flight.mach2_1 | 马赫数二点一。 | Mach two point one. | 可用 | 30 / 60s |
| flight.mach2_2 | 马赫数二点二。 | Mach two point two. | 可用 | 30 / 60s |
| flight.mach2_3 | 马赫数二点三。 | Mach two point three. | 可用 | 30 / 60s |
| flight.mach2_4 | 马赫数二点四。 | Mach two point four. | 可用 | 30 / 60s |
| flight.mach2_5 | 马赫数二点五。 | Mach two point five. | 可用 | 30 / 60s |
| flight.mach2_6 | 马赫数二点六。 | Mach two point six. | 可用 | 30 / 60s |
| flight.mach2_7 | 马赫数二点七。 | Mach two point seven. | 可用 | 30 / 60s |
| flight.mach2_8 | 马赫数二点八。 | Mach two point eight. | 可用 | 30 / 60s |
| flight.mach2_9 | 马赫数二点九。 | Mach two point nine. | 可用 | 30 / 60s |
| flight.mach3 | 马赫数三。 | Mach three. | 可用 | 30 / 60s |
| flight.mach3_1 | 马赫数三点一。 | Mach three point one. | 可用 | 30 / 60s |
| flight.mach3_2 | 马赫数三点二。 | Mach three point two. | 可用 | 30 / 60s |
| flight.mach3_3 | 马赫数三点三。 | Mach three point three. | 可用 | 30 / 60s |
| flight.mach3_4 | 马赫数三点四。 | Mach three point four. | 可用 | 30 / 60s |
| flight.mach3_5 | 马赫数三点五。 | Mach three point five. | 可用 | 30 / 60s |
| flight.mach3_6 | 马赫数三点六。 | Mach three point six. | 可用 | 30 / 60s |
| flight.mach3_7 | 马赫数三点七。 | Mach three point seven. | 可用 | 30 / 60s |
| flight.mach3_8 | 马赫数三点八。 | Mach three point eight. | 可用 | 30 / 60s |
| flight.mach3_9 | 马赫数三点九。 | Mach three point nine. | 可用 | 30 / 60s |
| flight.mach4 | 马赫数四。 | Mach four. | 可用 | 30 / 60s |
| flight.mach4_1 | 马赫数四点一。 | Mach four point one. | 可用 | 30 / 60s |
| flight.mach4_2 | 马赫数四点二。 | Mach four point two. | 可用 | 30 / 60s |
| flight.mach4_3 | 马赫数四点三。 | Mach four point three. | 可用 | 30 / 60s |
| flight.mach4_4 | 马赫数四点四。 | Mach four point four. | 可用 | 30 / 60s |
| flight.mach4_5 | 马赫数四点五。 | Mach four point five. | 可用 | 30 / 60s |
| flight.mach4_6 | 马赫数四点六。 | Mach four point six. | 可用 | 30 / 60s |
| flight.mach4_7 | 马赫数四点七。 | Mach four point seven. | 可用 | 30 / 60s |
| flight.mach4_8 | 马赫数四点八。 | Mach four point eight. | 可用 | 30 / 60s |
| flight.mach4_9 | 马赫数四点九。 | Mach four point nine. | 可用 | 30 / 60s |
| flight.mach5 | 马赫数五。 | Mach five. | 可用 | 30 / 60s |
| flight.mach5_1 | 马赫数五点一。 | Mach five point one. | 可用 | 30 / 60s |
| flight.mach5_2 | 马赫数五点二。 | Mach five point two. | 可用 | 30 / 60s |
| flight.mach5_3 | 马赫数五点三。 | Mach five point three. | 可用 | 30 / 60s |
| flight.mach5_4 | 马赫数五点四。 | Mach five point four. | 可用 | 30 / 60s |
| flight.mach5_5 | 马赫数五点五。 | Mach five point five. | 可用 | 30 / 60s |
| flight.mach5_6 | 马赫数五点六。 | Mach five point six. | 可用 | 30 / 60s |
| flight.mach5_7 | 马赫数五点七。 | Mach five point seven. | 可用 | 30 / 60s |
| flight.mach5_8 | 马赫数五点八。 | Mach five point eight. | 可用 | 30 / 60s |
| flight.mach5_9 | 马赫数五点九。 | Mach five point nine. | 可用 | 30 / 60s |
| flight.mach6 | 马赫数六。 | Mach six. | 可用 | 30 / 60s |
| flight.mach6_1 | 马赫数六点一。 | Mach six point one. | 可用 | 30 / 60s |
| flight.mach6_2 | 马赫数六点二。 | Mach six point two. | 可用 | 30 / 60s |
| flight.mach6_3 | 马赫数六点三。 | Mach six point three. | 可用 | 30 / 60s |
| flight.mach6_4 | 马赫数六点四。 | Mach six point four. | 可用 | 30 / 60s |
| flight.mach6_5 | 马赫数六点五。 | Mach six point five. | 可用 | 30 / 60s |
| flight.mach6_6 | 马赫数六点六。 | Mach six point six. | 可用 | 30 / 60s |
| flight.mach6_7 | 马赫数六点七。 | Mach six point seven. | 可用 | 30 / 60s |
| flight.mach6_8 | 马赫数六点八。 | Mach six point eight. | 可用 | 30 / 60s |
| flight.mach6_9 | 马赫数六点九。 | Mach six point nine. | 可用 | 30 / 60s |
| flight.mach7 | 马赫数七。 | Mach seven. | 可用 | 30 / 60s |
| flight.mach7_1 | 马赫数七点一。 | Mach seven point one. | 可用 | 30 / 60s |
| flight.mach7_2 | 马赫数七点二。 | Mach seven point two. | 可用 | 30 / 60s |
| flight.mach7_3 | 马赫数七点三。 | Mach seven point three. | 可用 | 30 / 60s |
| flight.mach7_4 | 马赫数七点四。 | Mach seven point four. | 可用 | 30 / 60s |
| flight.mach7_5 | 马赫数七点五。 | Mach seven point five. | 可用 | 30 / 60s |
| flight.mach7_6 | 马赫数七点六。 | Mach seven point six. | 可用 | 30 / 60s |
| flight.mach7_7 | 马赫数七点七。 | Mach seven point seven. | 可用 | 30 / 60s |
| flight.mach7_8 | 马赫数七点八。 | Mach seven point eight. | 可用 | 30 / 60s |
| flight.mach7_9 | 马赫数七点九。 | Mach seven point nine. | 可用 | 30 / 60s |
| flight.mach8 | 马赫数八。 | Mach eight. | 可用 | 30 / 60s |
| flight.mach8_1 | 马赫数八点一。 | Mach eight point one. | 可用 | 30 / 60s |
| flight.mach8_2 | 马赫数八点二。 | Mach eight point two. | 可用 | 30 / 60s |
| flight.mach8_3 | 马赫数八点三。 | Mach eight point three. | 可用 | 30 / 60s |
| flight.mach8_4 | 马赫数八点四。 | Mach eight point four. | 可用 | 30 / 60s |
| flight.mach8_5 | 马赫数八点五。 | Mach eight point five. | 可用 | 30 / 60s |
| flight.mach8_6 | 马赫数八点六。 | Mach eight point six. | 可用 | 30 / 60s |
| flight.mach8_7 | 马赫数八点七。 | Mach eight point seven. | 可用 | 30 / 60s |
| flight.mach8_8 | 马赫数八点八。 | Mach eight point eight. | 可用 | 30 / 60s |
| flight.mach8_9 | 马赫数八点九。 | Mach eight point nine. | 可用 | 30 / 60s |
| flight.mach9 | 马赫数九。 | Mach nine. | 可用 | 30 / 60s |
| flight.mach9_1 | 马赫数九点一。 | Mach nine point one. | 可用 | 30 / 60s |
| flight.mach9_2 | 马赫数九点二。 | Mach nine point two. | 可用 | 30 / 60s |
| flight.mach9_3 | 马赫数九点三。 | Mach nine point three. | 可用 | 30 / 60s |
| flight.mach9_4 | 马赫数九点四。 | Mach nine point four. | 可用 | 30 / 60s |
| flight.mach9_5 | 马赫数九点五。 | Mach nine point five. | 可用 | 30 / 60s |
| flight.mach9_6 | 马赫数九点六。 | Mach nine point six. | 可用 | 30 / 60s |
| flight.mach9_7 | 马赫数九点七。 | Mach nine point seven. | 可用 | 30 / 60s |
| flight.mach9_8 | 马赫数九点八。 | Mach nine point eight. | 可用 | 30 / 60s |
| flight.mach9_9 | 马赫数九点九。 | Mach nine point nine. | 可用 | 30 / 60s |
| flight.mach10 | 马赫数十。 | Mach ten. | 可用 | 30 / 60s |

## 动态报告（数值从同一有效快照填入）

以下不是固定录音，花括号表示实时读数；未知字段读作 unavailable／未知。

| 指令 | 中文内容模板／项目 |
|---|---|
| Status report | 综合状态 |
| Fuel check | 燃油与估计续航 |
| Engine check | 发动机读数 |
| Airspeed check | IAS／TAS |
| Altitude check | 海拔高度 |
| Heading check | 机头航向 |
| Position report | 地图归一化 X／Y |
| Warning check | 当前阈值提醒及未确认项 |
| Airfield check / Approach briefing | 目标入口距离、跑道航向偏差、机场归属与标高限制 |
| Flight time | 有效飞行遥测累计时间 |
| Kill count | 本次连接确认战果 |
| Sortie report / Debrief | 有效遥测时间、确认战果、高度／IAS 范围、连续有效片段燃油消耗；出击边界与接地质量未确认 |
| Landing checklist | 起落架百分比、襟翼百分比、IAS；请自行核对当前机型限制 |
| Preflight checklist | 燃油质量、襟翼百分比；机型专属限制未配置 |
| Say again | 重复上一条仍有效的播报；过期或实时数据失效则使用 data.insufficient |

### 主要英文完整模板

- Status report: `Altitude {altitude} m; Indicated airspeed {ias} km/h; Heading {heading} °; Estimated phase {phase}`
- Fuel check: `Fuel mass {fuel} kg; Fraction of initially reported fuel {percent} %; Estimated endurance {minutes} min`
- Engine check: `Engine one RPM {rpm} RPM; Oil temperature {oil} °C; Water temperature {water} °C`
- Airspeed check: `Indicated airspeed {ias} km/h; True airspeed {tas} km/h`
- Altitude check: `Altitude {altitude} m`
- Heading check: `Heading {heading} °`
- Position report: `Map X {x}; Map Y {y}`
- Warning check（燃油提醒）: `Fuel is below the configured warning threshold.` 或 `No configured fuel warning is active.` 随后附当前飞行提醒摘要。
- Warning check（结尾）: `Unconfigured limits, missile classification and touchdown quality remain unverified.`
- 当前无阈值异常: `No configured aircraft threshold alert is active; unavailable items are not confirmed safe.`
- 提醒关闭: `Automatic aircraft alerts are disabled.`
- Airfield check / Approach briefing: `Target threshold distance {distance} m; Runway heading error {heading_error} °. Airfield ownership is unverified. Unknown elevation means no vertical guidance.`
- 缺少导航几何: `No verified navigation geometry is available.`
- Flight time: `Accumulated valid flight telemetry {seconds} s`
- Kill count: `Confirmed kills since connection {count}`
- Sortie report / Debrief: `Local report: Valid flight telemetry time {seconds} s; Confirmed kills since connection {count}; Recorded altitude range {min}–{max} m; Recorded IAS range {min}–{max} km/h; Fuel used across continuous valid segments {fuel_used} kg. Sortie boundary and touchdown quality are not confirmed.`
- Landing checklist: `Landing information checklist. Gear {gear} %; Flaps {flaps} %; Indicated airspeed {ias} km/h. Verify the correct limits for your aircraft.`
- Preflight checklist: `Preflight information checklist. Fuel {fuel} kg; Flaps {flaps} %. Aircraft-specific limits are not configured.`

### 完整性／状态附加句

- 无快照：`I don't have a telemetry snapshot yet.`／“还没有可用的遥测快照。”
- 遥测失效：`Live instruments are unavailable. I won't read old data as current.`／“实时仪表不可用，不会将过期读数作为当前数据播报。”
- 机场归属未验证：`Airfield ownership is unverified; please confirm the selected destination.`／“机场归属未核实，请确认所选目标。”
- 导航数据缺失：`Navigation data is unavailable; the request remains selected.`／“导航数据不可用，已保留请求状态。”
- 语音测试：使用上表 `session.ready` 台词，字幕标记为语音测试；有固定录音时使用音频包。
- 原有语音测试／云端总结等非固定文本保持原功能；云端回答由实际回复生成，无法穷举为固定台词。它们也遵守统一队列和录音／回退模式。

## 旧版问答／手动模拟的保留模板

- 旧版本地总结：`最近60秒记录了{recent}次击毁。本次连接已确认记录{count}次击毁。`
- 旧版连杀查询（已确认）：`当前已确认连杀数为{streak}。`
- 旧版连杀查询（未确认）：`连杀起点未确认；可以手动重置起点。`
- 旧版事实前缀（云端回复使用时）：`本次连接已确认记录{count}次击毁。`、`最近60秒记录了{recent}次击毁。`、`当前已确认连杀数为{streak}。`，后接通过校验的模型回复。
- 手动十次战果模拟按钮：`模拟播报。漂亮，拿下一个！本次连接已记录10次击毁。`（模拟提示，不能当真实战果）。
- 用户自定义行为树 Speak 文本和经授权的云端自由回复可以变化，不属于可穷举的固定音频台词库。

## 使用边界

- Engaging 是机动与已核对加力指令的情境推断，不代表已发现或锁定敌人。不会操作飞机、油门或武器。
- “Let's hunt some wild dogs.” 是用户指定的游戏情境变体，与普通 Engaging 台词随机切换；可通过录音试听按钮单独听这句。
- 燃油百分比相对 Mfuel0，不代表油箱容量。温度、速度和失速风险按当前机型的用户阈值判断；没有配置就不伪造。
- 没有可靠数据的接地质量、导弹分类与出击边界继续保留禁用。

共 178 个 ID；161 个可用 ID；可用英文变体 179 条。
