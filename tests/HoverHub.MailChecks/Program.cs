using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

sealed class MailChecks : Application
{
    [STAThread] static void Main()
    {
        var app = new MailChecks(); XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source = XDocument.Load(System.IO.Path.Combine(AppContext.BaseDirectory,"AppResources.source.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns+"ResourceDictionary",new XAttribute(XNamespace.Xmlns+"x","http://schemas.microsoft.com/winfx/2006/xaml"),source.Root!.Element(ns+"Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        MainWindow? window = null;
        void Check(bool ok,string text) { if (!ok) throw new Exception(text); }
        try
        {
            Check(MailVerification.Extract("验证码", "您的验证码为 039471，请勿泄露") == "039471", "Chinese/leading zeros");
            Check(MailVerification.Extract("Login code", "Your verification code is A7B4C9") == "A7B4C9", "Alphanumeric");
            Check(MailVerification.Extract("Security code", "<style>123456</style><b>839271</b>",true) == "839271", "HTML hidden/style");
            Check(MailVerification.Extract("收据", "订单号 839271") == null, "Order falsely extracted");
            Check(MailVerification.Extract("", "验证码 123456 654321") == null, "Ambiguous codes accepted");
            Check(MailVerification.Extract("", "验证码 " + new string('x',100) + " 123456") == null, "Far code accepted");
            Check(MailVerification.Extract("验证码", new string('x',262145)) == null, "Oversized mail accepted");
            var now = DateTimeOffset.UtcNow;
            Check(!MailVerification.IsRecent(now.AddMinutes(-11),now) && !MailVerification.IsRecent(now.AddMinutes(2),now), "Date bounds");
            Check(MailProvider.All.Length == 3 && MailProvider.Find("qq")!.Accepts("123@qq.com") && !MailProvider.Find("qq")!.Accepts("123@qq.com.evil.test"), "Host/address bounds");
            FileLog.TestDirectoryOverride = System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HoverHub-Mail-"+Guid.NewGuid().ToString("N"));
            window = new MainWindow(new CommandRouter());
            object Get(string name) => typeof(MainWindow).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!;
            object? Invoke(string name, params object[] args) => typeof(MainWindow).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,args);
            var options = Get("mailOptions");
            Check(!(bool)options.GetType().GetProperty("Enabled")!.GetValue(options)!, "Mailbox automatically enabled");
            var accounts = (List<MailAccount>)options.GetType().GetProperty("Accounts")!.GetValue(options)!;
            var account = new MailAccount { Address = "fixture@qq.com", Provider = "qq" }; accounts.Add(account);
            var fake = new FakeReader(); typeof(MainWindow).GetField("mailReader",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,fake);
            await (Task)Invoke("CheckMailCodes")!;
            var codes = (List<MailCode>)Get("mailCodes");
            Check(codes.Count == 1 && codes[0].Code == "039471", "Fresh code not rendered");
            await (Task)Invoke("CheckMailCodes")!;
            Check(codes.Count == 1 && fake.Calls == 2, "UID dedup");
            codes.Clear(); await (Task)Invoke("CheckMailCodes")!;
            Check(codes.Count == 1, "Manual refresh after clearing lost valid code");
            var information = (InformationCenter)Get("information");
            Check(!information.History.Any(x => x.Body.Contains("039471") || x.Title.Contains("039471")), "Code leaked into history");
            Check(((StackPanel)Get("mailCodeList")).Children.Count == 1, "List not updated");
            Check(CapsuleWidgets.Known("mailCode") && (string)Invoke("WidgetValue","mailCode")! == "039471", "Modular capsule value");
            codes[0] = codes[0] with { Expires = now.AddSeconds(-1) }; Invoke("RenderMailCodes");
            Check(codes.Count == 0 && (string)Invoke("WidgetValue","mailCode")! == "等待验证码", "Expired code retained");
            fake.Pending = new TaskCompletionSource<MailCode[]>(); var pending = (Task)Invoke("CheckMailCodes")!;
            typeof(MainWindow).GetField("mailEpoch",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,1L);
            fake.Pending.SetResult([new(account.Id,"other","999999","fixture.test",now,now.AddMinutes(10))]); await pending;
            Check(codes.Count == 0, "Cancelled/reconfigured result applied");
            Check(!System.IO.File.Exists(System.IO.Path.Combine(FileLog.TestDirectoryOverride,"information-history.json")), "OTP persisted");
            Console.WriteLine("PASS: contextual numeric/alphanumeric/HTML extraction, ambiguity, size/date/provider limits, disabled startup, mocked IMAP workflow, UID dedup, modular capsule, no history, expiry and stale-request rejection. No mailbox/network/clipboard access.");
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
        finally
        {
            if (window != null) { typeof(MainWindow).GetField("closing",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,true); window.Close(); typeof(MainWindow).GetMethod("Cleanup",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null); }
            Shutdown();
        }
    }
}
sealed class FakeReader : IMailCodeReader
{
    public int Calls;
    public TaskCompletionSource<MailCode[]>? Pending;
    public Task<MailCode[]> ReadAsync(MailAccount account,string secret,CancellationToken ct)
    {
        Calls++; if (Pending != null) return Pending.Task;
        var now = DateTimeOffset.UtcNow;
        return Task.FromResult<MailCode[]>([new(account.Id,"fixture:1","039471","fixture.test",now,now.AddMinutes(10)),new(account.Id,"old","123456","fixture.test",now.AddMinutes(-20),now.AddMinutes(-10))]);
    }
}
