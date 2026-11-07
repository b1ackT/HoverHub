# 音乐卡片：数据、语义和降级

## 数据适配

建议使用 Windows `GlobalSystemMediaTransportControlsSessionManager`（GSMTC）获取会话与媒体信息，验证实际播放器支持；不要假设每个软件都能完整提供时长、封面与可控能力。来源进程仅用于识别/诊断，不当作歌名。

规范化结构（示例）：

```json
{
  "sourceId": "cloudmusic.exe",
  "trackId": "session-track-key",
  "title": "Once Upon A Time (House Extended Mix)",
  "artist": "Max Oazo",
  "album": null,
  "artwork": null,
  "playbackStatus": "playing",
  "positionSeconds": null,
  "durationSeconds": null,
  "canPlayPause": true,
  "canSkipNext": null,
  "confidence": "reported_by_session"
}
```

注：以上是显示示例，不是实时抓到的播放数据；没有时间信息就不用显示进度槽。

## 视觉行为

- compact：来源图标（或简化音符）、歌名省略、播放暂停状态；根据可用空间显示控制。
- peek：专辑封面、歌名、歌手、一个主要操作；来源标签仅在必要时弱化显示。
- expanded：保留上方同一个媒体对象，下方长出进度槽、时间与更多控制；不出现原始 metadata 文本。
- 歌名过长：单行省略，不触发横向无限扩张；展开态可以换行两行，但布局高度上限确定。
- 切歌：封面 + 两行文本交叉淡入，卡片外轮廓基本不变；暂停只更新图标，不扩张外形。
- 退出播放器：卡片平滑退回常驻态，必要时显示“音乐已停止”短提示。
- 缺少封面：使用矢量音乐图标 + 纯色柔和背景，不用随机网络封面。
- 缺少时间：隐藏进度条与时刻；不能以假进度表示正在播放。
- 多会话：按明确策略选当前 active/playing 会话，允许用户手动切换，不要将另一程序的数据拼接进当前歌曲。

## 严禁

把 `cloudmusic.exe`、`music:cloudmusic.exe`、原始 JSON、游戏的 `ircm` 或 `repair_time` 放进主媒体标题；时间值为 NaN、负数、0/0 等无效情况时绘制进度条。
