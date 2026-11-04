using System.Net;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record MailProvider(string Id, string Label, string Host, string Domain)
{
    public static readonly MailProvider[] All = [new("gmail", "Gmail", "imap.gmail.com", "gmail.com"), new("qq", "QQ 邮箱", "imap.qq.com", "qq.com"), new("163", "163 邮箱", "imap.163.com", "163.com")];
    public static MailProvider? Find(string id) => All.FirstOrDefault(p => p.Id == id);
    public bool Accepts(string address) => address.Length <= 254 && !address.Any(char.IsWhiteSpace) && address.EndsWith("@" + Domain, StringComparison.OrdinalIgnoreCase) && address.Count(c => c == '@') == 1 && address.IndexOf('@') > 0;
}
public sealed record MailCode(string AccountId, string MessageId, string Code, string Sender, DateTimeOffset Received, DateTimeOffset Expires);

public static class MailVerification
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(100);
    private static readonly Regex Tags = new("<[^>]{0,4096}>", RegexOptions.Singleline, Limit);
    private static readonly Regex Hidden = new(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline, Limit);
    private static readonly Regex Context = new(@"验证码|校验码|动态码|一次性密码|verification\s+code|security\s+code|one[ -]time\s+(?:password|code)|login\s+code|\bOTP\b", RegexOptions.IgnoreCase, Limit);
    private static readonly Regex Candidates = new(@"(?<![\p{L}\p{N}])(?:[0-9]{4,8}|[A-Z0-9]{6,8})(?![\p{L}\p{N}])", RegexOptions.None, Limit);
    public static string? Extract(string subject, string body, bool html = false)
    {
        if (subject.Length > 4096 || body.Length > 262144) return null;
        try
        {
            string text = subject + "\n" + (html ? WebUtility.HtmlDecode(Tags.Replace(Hidden.Replace(body, " "), " ")) : body);
            var contexts = Context.Matches(text).Cast<Match>().ToArray();
            if (contexts.Length == 0) return null;
            var ranked = Candidates.Matches(text).Cast<Match>().Where(m => m.Value.Any(char.IsDigit))
                .Select(m => new { Code = m.Value, Distance = contexts.Min(c => m.Index >= c.Index + c.Length ? m.Index - c.Index - c.Length : c.Index >= m.Index + m.Length ? c.Index - m.Index - m.Length : 0) })
                .Where(x => x.Distance <= 64).GroupBy(x => x.Code).Select(g => g.OrderBy(x => x.Distance).First()).OrderBy(x => x.Distance).ToArray();
            if (ranked.Length == 0 || ranked.Length > 1 && ranked[1].Distance <= ranked[0].Distance + 16) return null;
            return ranked[0].Code;
        }
        catch (RegexMatchTimeoutException) { return null; }
    }
    public static bool IsRecent(DateTimeOffset received, DateTimeOffset now) => received >= now.AddMinutes(-10) && received <= now.AddMinutes(1);
}
