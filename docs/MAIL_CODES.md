# 邮箱验证码

设置 → **邮箱验证码 · Gmail / QQ / 163** → 管理邮箱。可添加多个账号（最多12个），手动检查或开启每15秒自动检查；默认关闭自动检查。点击“添加到胶囊”，或在逐项模块编辑器添加“邮箱验证码”。点击胶囊里的验证码复制，设置面板可查看多个验证码及发件人。

QQ、163需要在网页版邮箱中启用IMAP并生成授权码。Gmail使用开启两步验证后生成的应用专用密码；不支持生成应用密码的账号暂不能使用此接入方式，本版不含Google OAuth。不要填写邮箱登录密码。Gmail需本机网络能够连接Google的IMAP服务；本模块使用直接TLS套接字，系统HTTP代理不会自动用于IMAP（可使用本机网络层代理）。

固定服务器：Gmail `imap.gmail.com`、QQ `imap.qq.com`、163 `imap.163.com`，全部993端口、TLS证书正常验证。使用MailKit，收件箱以只读方式打开，读取最新30封的摘要，仅对内部收件时间在最近10分钟、总大小不超过256KiB的邮件取文本正文。不会下载附件、打开远程图片、发送邮件、删除邮件或标记已读。授权码保存在Windows凭据管理器 `HoverHub/Mail/{账号随机ID}`，本机设置文件仅含邮箱地址、服务商和开关。

识别中文验证码/校验码/动态码/一次性密码以及英文verification code/security code/login code/OTP上下文附近的4–8位数字或6–8位包含数字的大写字母数字码，保留前导零。多个同等接近的不同候选不展示；不是所有邮件模板都能识别。发件人字段只是邮件声明，并不证明身份，使用前核对当前登录操作。验证码候选最长显示到收件后10分钟，不代表服务实际有效期；不会自动填入网页。

验证码与正文只保留内存，不进入普通信息历史、活动日志或CLI输出；复制是用户主动操作，剪贴板后续由Windows及其他应用管理。自动检查关闭会清空当前显示，手动检查仍可使用。新候选触发已有HUD边缘流光，不创建额外通知窗口。删除账号会删除对应凭据。

测试：`. .\Use-HoverDotNet.ps1; dotnet run --project tests/HoverHub.MailChecks -c Release`。隔离配置和模拟邮件源，不访问真实邮箱、凭据管理器或剪贴板。

参考：[MailKit](https://github.com/jstedfast/MailKit)、[Google应用专用密码](https://support.google.com/mail/answer/185833?hl=en)、[Google邮件客户端配置](https://support.google.com/mail/answer/7126229?hl=en)。
