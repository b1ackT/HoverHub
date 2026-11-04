using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed class MailOptions
    {
        public bool Enabled { get; set; }
        public List<MailAccount> Accounts { get; set; } = [];
    }
    private MailOptions mailOptions = new();
    private IMailCodeReader mailReader = new MailCodeReader();
    private readonly List<MailCode> mailCodes = [];
    private readonly Dictionary<string, DateTimeOffset> mailSeen = [];
    private readonly DispatcherTimer mailTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly TextBlock mailStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel mailCodeList = new();
    private readonly CheckBox mailEnabled = new() { Content = "自动检查邮箱验证码（每15秒）" };
    private CancellationTokenSource? mailRequest;
    private long mailEpoch;
    private string MailOptionsPath => Path.Combine(FileLog.DirectoryPath, "mail-codes.json");
    private ICopilotSecrets MailSecret(string id) => new CopilotSecrets("HoverHub/Mail/" + id);
    private void InitializeMailCodes()
    {
        try
        {
            if (File.Exists(MailOptionsPath) && new FileInfo(MailOptionsPath).Length < 65536)
                mailOptions = JsonSerializer.Deserialize<MailOptions>(File.ReadAllText(MailOptionsPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        mailOptions.Accounts = (mailOptions.Accounts ?? []).Where(a => a != null && Guid.TryParseExact(a.Id, "N", out _) && MailProvider.Find(a.Provider)?.Accepts(a.Address) == true).DistinctBy(a => a.Id).Take(12).ToList();
        var panel = new StackPanel { Margin = new Thickness(0,8,0,8) };
        mailEnabled.IsChecked = mailOptions.Enabled; panel.Children.Add(mailEnabled);
        var buttons = new WrapPanel();
        void Add(string title, Action action) { var b = new Button { Content = title, Margin = new Thickness(0,5,5,5) }; b.Click += (_,_) => action(); buttons.Children.Add(b); }
        Add("管理邮箱", OpenMailAccounts); Add("立即检查", () => _ = CheckMailCodes());
        Add("添加到胶囊", () => { if (!Widgets.Any(x => x.Kind == "mailCode")) { Widgets.Add(new() { Kind = "mailCode" }); preferences.Save(); UpdateWidgetEditor(); UpdateSummary(); ResizeAppearance(false); } });
        panel.Children.Add(buttons); panel.Children.Add(mailStatus); panel.Children.Add(mailCodeList);
        panel.Children.Add(new TextBlock { Text = "仅读取收件箱最近10分钟的验证码候选；点击复制。邮件不标记已读。验证码在本机临时保留，10分钟后清除；发件人身份仍需自行核对。", TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0,6,0,0) });
        SettingsPanel.Children.Insert(0, new Expander { Header = "邮箱验证码 · Gmail / QQ / 163", Content = panel, Margin = new Thickness(0,0,0,12) });
        mailEnabled.Click += (_,_) =>
        {
            mailOptions.Enabled = mailEnabled.IsChecked == true; SaveMailOptions();
            mailEpoch++; mailRequest?.Cancel(); mailCodes.Clear(); RenderMailCodes();
            if (mailOptions.Enabled && FileLog.TestDirectoryOverride == null) _ = CheckMailCodes();
        };
        mailTimer.Tick += (_,_) => { RenderMailCodes(); if (mailOptions.Enabled) _ = CheckMailCodes(); };
        if (FileLog.TestDirectoryOverride == null) mailTimer.Start();
        mailStatus.Text = "尚未检查 · 已配置 " + mailOptions.Accounts.Count + " 个邮箱";
    }
    private void SaveMailOptions()
    {
        Directory.CreateDirectory(FileLog.DirectoryPath);
        File.WriteAllText(MailOptionsPath, JsonSerializer.Serialize(mailOptions));
    }
    private async Task CheckMailCodes()
    {
        if (closing || mailRequest != null) return;
        if (mailOptions.Accounts.Count == 0) { mailStatus.Text = "请先在“管理邮箱”中添加账号与授权码。"; return; }
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        request.CancelAfter(TimeSpan.FromSeconds(60)); mailRequest = request; long epoch = mailEpoch;
        mailStatus.Text = "正在检查验证码…"; int success = 0, failed = 0;
        try
        {
            foreach (var account in mailOptions.Accounts.ToArray())
            {
                request.Token.ThrowIfCancellationRequested();
                try
                {
                    string? secret = FileLog.TestDirectoryOverride == null ? MailSecret(account.Id).Read() : "fixture";
                    if (string.IsNullOrEmpty(secret)) { failed++; continue; }
                    var codes = await mailReader.ReadAsync(account, secret, request.Token);
                    if (epoch != mailEpoch || closing) return;
                    success++;
                    bool fresh = false;
                    foreach (var code in codes.Where(c => c.AccountId == account.Id && c.Expires > DateTimeOffset.UtcNow && MailVerification.IsRecent(c.Received, DateTimeOffset.UtcNow)))
                    {
                        bool unseen = mailSeen.TryAdd(code.AccountId + ":" + code.MessageId, code.Expires);
                        if (!mailCodes.Any(c => c.AccountId == code.AccountId && c.MessageId == code.MessageId)) mailCodes.Add(code);
                        fresh |= unseen;
                    }
                    if (fresh && IsVisible && !preferences.InformationQuiet && !preferences.AmbientEnabled) PulseEdge();
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { failed++; /* Never log server replies, mail or credentials. */ }
            }
            mailStatus.Text = $"检查完成 · {success} 个成功" + (failed > 0 ? $" · {failed} 个未连接：请核对授权码、IMAP开关及网络（Gmail需能连接Google）。" : "");
        }
        catch (OperationCanceledException) { if (!closing && epoch == mailEpoch) mailStatus.Text = "检查已取消或超时。"; }
        finally { if (ReferenceEquals(mailRequest, request)) mailRequest = null; if (!closing) RenderMailCodes(); }
    }
    private void RenderMailCodes()
    {
        mailCodes.RemoveAll(c => c.Expires <= DateTimeOffset.UtcNow);
        foreach (string id in mailSeen.Where(x => x.Value <= DateTimeOffset.UtcNow).Select(x => x.Key).ToArray()) mailSeen.Remove(id);
        if (mailCodes.Count > 20) mailCodes.RemoveRange(0, mailCodes.Count - 20);
        mailCodeList.Children.Clear();
        foreach (var code in mailCodes.OrderByDescending(c => c.Received))
        {
            var b = new Button { Content = code.Code + " · " + code.Sender + " · 点击复制", Margin = new Thickness(0,4,0,0), HorizontalContentAlignment = HorizontalAlignment.Left };
            b.Click += (_,_) => CopyMailCode(code); mailCodeList.Children.Add(b);
        }
        UpdateSummary();
    }
    private string MailCodeCaption => mailCodes.Where(c => c.Expires > DateTimeOffset.UtcNow).OrderByDescending(c => c.Received).FirstOrDefault()?.Code ?? "等待验证码";
    private void CopyLatestMailCode() { var code = mailCodes.Where(c => c.Expires > DateTimeOffset.UtcNow).OrderByDescending(c => c.Received).FirstOrDefault(); if (code != null) CopyMailCode(code); }
    private void CopyMailCode(MailCode code)
    {
        if (code.Expires <= DateTimeOffset.UtcNow) { RenderMailCodes(); return; }
        try { Clipboard.SetText(code.Code); mailStatus.Text = "验证码已复制，请核对发件人与当前登录操作。"; }
        catch (System.Runtime.InteropServices.ExternalException) { mailStatus.Text = "剪贴板暂被占用，请再点一次。"; }
    }
    private Window? mailAccountWindow;
    private void OpenMailAccounts()
    {
        if (mailAccountWindow != null) { mailAccountWindow.Activate(); return; }
        var panel = new StackPanel { Margin = new Thickness(18) };
        var window = new Window { Title = "HoverHub · 邮箱验证码账号", Width = 480, Height = 570, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        mailAccountWindow = window;
        void Label(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,4) });
        Label("Gmail：开启两步验证后生成应用专用密码；QQ／163：在网页邮箱开启IMAP后生成授权码。不要填写邮箱登录密码。Gmail不支持生成应用密码的账号暂不可接入。");
        var list = new ComboBox { ItemsSource = mailOptions.Accounts.ToArray(), DisplayMemberPath = "Address" }; panel.Children.Add(list);
        var provider = new ComboBox { ItemsSource = MailProvider.All, DisplayMemberPath = "Label", SelectedIndex = 0 }; Label("邮箱类型"); panel.Children.Add(provider);
        var address = new TextBox { Padding = new Thickness(5) }; Label("完整邮箱地址"); panel.Children.Add(address);
        var password = new PasswordBox { Padding = new Thickness(5) }; Label("授权码／应用专用密码（不回显，留空保留已存凭据）"); panel.Children.Add(password);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap }; panel.Children.Add(status);
        list.SelectionChanged += (_,_) => { if (list.SelectedItem is MailAccount a) { address.Text = a.Address; provider.SelectedItem = MailProvider.Find(a.Provider); password.Clear(); } };
        void Button(string title, Action action) { var b = new Button { Content = title, Margin = new Thickness(0,8,0,0) }; b.Click += (_,_) => action(); panel.Children.Add(b); }
        void Changed()
        {
            mailEpoch++; mailRequest?.Cancel(); mailCodes.Clear(); mailSeen.Clear(); SaveMailOptions(); RenderMailCodes();
            list.ItemsSource = mailOptions.Accounts.ToArray(); list.SelectedIndex = -1; password.Clear();
        }
        Button("新增账号（清空输入）", () => { list.SelectedIndex = -1; address.Clear(); password.Clear(); });
        Button("保存账号", () =>
        {
            if (provider.SelectedItem is not MailProvider p || !p.Accepts(address.Text.Trim())) { status.Text = "请填写所选服务商的完整邮箱地址。"; return; }
            var existing = list.SelectedItem as MailAccount;
            if (existing == null && mailOptions.Accounts.Count >= 12) { status.Text = "最多12个账号。"; return; }
            string value = password.Password.Replace(" ", "");
            var account = existing ?? new MailAccount();
            try
            {
                bool identityChanged = existing != null && (account.Address != address.Text.Trim() || account.Provider != p.Id);
                if ((identityChanged || existing == null) && value.Length == 0) { status.Text = "新增或更换邮箱时请填写授权码。"; return; }
                if (value.Length > 0) MailSecret(account.Id).Save(value);
                account.Address = address.Text.Trim(); account.Provider = p.Id;
                if (existing == null) mailOptions.Accounts.Add(account);
                Changed(); status.Text = "已保存，返回HUD点击“立即检查”测试连接。";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { status.Text = "保存失败，请核对授权码格式及本机存储权限。"; }
        });
        Button("删除所选账号及凭据", () => { if (list.SelectedItem is MailAccount a) { MailSecret(a.Id).Delete(); mailOptions.Accounts.Remove(a); Changed(); status.Text = "账号已删除。"; } });
        nint tracked = 0;
        window.Opacity = preferences.WindowOpacityPercent / 100;
        window.SourceInitialized += (_,_) => { tracked = new System.Windows.Interop.WindowInteropHelper(window).Handle; foreground?.Track(tracked); foreground?.AllowActivation(tracked,true); };
        window.Closed += (_,_) => { foreground?.Untrack(tracked); password.Clear(); mailAccountWindow = null; };
        window.Show();
    }
    private void CleanupMailCodes() { mailEpoch++; mailRequest?.Cancel(); mailTimer.Stop(); mailCodes.Clear(); mailSeen.Clear(); mailAccountWindow?.Close(); }
}
