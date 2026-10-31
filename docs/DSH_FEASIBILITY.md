# DeepSeek Harness／DeepSeek 网页接入评估

评估日期：2026-11-01。仅研究公开源码与文档；没有安装、启动或连接 DSH，没有上传资料、调用模型或自动提交网页消息。官方仓库本次 master 树返回 `ce7073d51254c26cd63b22a60835b8f948deb447`，本机安装版本尚未联调。以下工期为单人开发估计，不是已验证的接口承诺。

## 判断

建议先做 **HoverHub → DSH 本机桥接 → 指定会话分析 → 结果回到信息胶囊**。把拖动／停留作为触发方式，业务调用走 DSH 的会话与附件接口。DeepSeek 普通网页应单独适配，不能把它当成 DSH 的另一个窗口。

DSH 官方提供 `headless`、`sdk`／`sdk-minimal` 的 stdio JSON-RPC 和 `acp` 模式，因此新建后台分析任务具备已有入口。仅启动一个 SDK 进程，不等于已接入用户桌面里当前打开的会话。[官方 CLI 行为](https://github.com/deepseek-ai/deepseek-harness/blob/master/apps/cli/reference/README.md)

若要使用现有桌面／本地网页会话，应通过插件桥接现有 Host：Session Controller 已有会话、prompt、历史与跟随能力，Gateway 同时处理调用、流、连接身份和访问控制。需要明确 Host、Session 和认证，不能猜端口后直接发送未认证请求。[Session Controller](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/api/session-controller/README.md)、[API Gateway](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/api/gateway/README.md)

## 可行性和难度

| 方案 | 可行性 | 难度 | 原型 / 较完整版本估计 |
|---|---|---|---|
| 发送胶囊文字到 DSH 独立分析任务 | 高 | 中 | 1–2 / 3–5 工作日 |
| 接入现有 DSH 桌面或本地网页指定会话 | 高，需兼容安装版本与认证 | 中偏高 | 2–4 / 5–8 工作日 |
| 从胶囊导出真实文件，再拖入 DSH | 高；进入附件不等于自动分析 | 中 | 1–2 / 3–5 工作日 |
| 拖到已绑定窗口，停留 2 秒后走桥接分析 | 高 | 中偏高 | 在桥接基础上再 1–2 / 3–5 工作日 |
| 普通 DeepSeek 网页自动上传、填写并发送 | 可以尝试，需要浏览器侧适配 | 高、维护成本更高 | 3–5 / 7–12 工作日，仍受站点变化影响 |

表中任务有重叠，不能直接相加工期。模型推理和上传耗时不受这 2 秒控制；2 秒只代表触发前的停留阈值。

DSH 的文件上传已有会话级回执、进度和取消；prompt 使用对应会话的回执。故可以把文件传输完成与“开始分析”分成两个明确阶段，传输失败时不误发分析请求。[文件上传接口](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/client/file-upload/README.md)

DSH UI 已支持外来文件的页面拖放区域；其自有拖动 token 只在自己的应用实例内有效。HoverHub 应导出真实 PNG／文本／文件并使用标准系统拖放，不仿造 DSH 内部 token。现有拖放能力本身不会调用模型。[拖动机制](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/client/ui-file-drag/README.md)、[附件界面](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/client/ui-attachment/README.md)

## 2 秒停留的实现范围

建议分开“移动胶囊”和“拖动分析”。后者必须先绑定目标应用、会话与携带内容，例如当前信息文字、用户选择的文件，或明确启用的目标窗口截图。

实现上需要绕过 HoverHub 自己的置顶窗口命中，找到下面的目标窗口；连续停留于同一目标 2 秒，显示倒计时，再以本次拖动唯一 ID 提交。离开目标、松开或取消时复位，同一次拖动只能触发一次。浏览器窗口可能有多个标签页，仅靠标题不足以确认 DeepSeek 页面和会话，需要扩展／页面桥接或明确绑定。

难点主要在多屏 DPI、窗口遮挡、跨权限拖放、目标会话变化、上传与模型请求的异步状态，以及取消和防止重复提交。SDK 后台分析通常无需抢前台；直接操作普通网页的输入框、文件选择和发送可能改变焦点，不能保证游戏内无感操作。

附件能上传不代表模型能原生理解所有格式。图像路径需要支持图像的模型；SVG 可先渲染为 PNG，或作为文本／普通文件处理，文件也应按类型选择解析方式。[附件存储契约](https://github.com/deepseek-ai/deepseek-harness/blob/master/docs/subsystems/attachment.md)、[Python SDK](https://github.com/deepseek-ai/deepseek-harness/blob/master/docs/user/guide/python-sdk.md)

## 普通 DeepSeek 网页

本次确认的官方开发入口是 DeepSeek API，不能据此推断它可以操控现有网页账号和网页历史。若只要分析结果，官方 API 可作为独立通道；若必须在当前网页会话里显示结果，则需要浏览器扩展或网页适配，处理页面结构、上传完成状态、登录变化与发送状态，难度明显更高。[官方 API](https://api-docs.deepseek.com/)

DSH 更适合作为第一阶段：桥接保持凭据由 DSH 管理，分析任务选择受限能力和明确的资料范围；不要照搬 `sdk-minimal` 的全文件权限配置。完成结果可发布为 HoverHub 的重要信息，失败／进度按用户规则分层。此方案在本次 0.8.0 中只评估，不包含任何接入代码。
