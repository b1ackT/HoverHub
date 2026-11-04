using HoverHub.Core;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MimeKit;

namespace HoverHub.App;

internal sealed class MailAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Provider { get; set; } = "qq";
    public string Address { get; set; } = "";
}
internal interface IMailCodeReader
{
    Task<MailCode[]> ReadAsync(MailAccount account, string secret, CancellationToken ct);
}
internal sealed class MailCodeReader : IMailCodeReader
{
    public async Task<MailCode[]> ReadAsync(MailAccount account, string secret, CancellationToken ct)
    {
        var provider = MailProvider.Find(account.Provider) ?? throw new ArgumentException("Unknown provider");
        if (!provider.Accepts(account.Address)) throw new ArgumentException("Invalid address");
        using var client = new ImapClient { Timeout = 15000 };
        await client.ConnectAsync(provider.Host, 993, SecureSocketOptions.SslOnConnect, ct);
        await client.AuthenticateAsync(account.Address, secret, ct);
        if (client.Capabilities.HasFlag(ImapCapabilities.Id))
            await client.IdentifyAsync(new ImapImplementation { Name = "HoverHub", Version = "1.0" }, ct);
        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
        var result = new List<MailCode>();
        if (inbox.Count > 0)
        {
            var summaries = await inbox.FetchAsync(Math.Max(0, inbox.Count - 30), -1,
                MessageSummaryItems.UniqueId | MessageSummaryItems.InternalDate | MessageSummaryItems.Envelope | MessageSummaryItems.Size | MessageSummaryItems.BodyStructure, ct);
            foreach (var item in summaries.OrderByDescending(x => x.InternalDate).Take(30))
            {
                if (item.InternalDate is not { } received || !MailVerification.IsRecent(received, DateTimeOffset.UtcNow) || item.Size is not <= 262144) continue;
                var part = item.TextBody ?? item.HtmlBody;
                if (part == null) continue;
                using var entity = await inbox.GetBodyPartAsync(item.UniqueId, part, ct);
                if (entity is not TextPart text) continue;
                string? code = MailVerification.Extract(item.Envelope?.Subject ?? "", text.Text, text.IsHtml);
                if (code == null) continue;
                string sender = item.Envelope?.From.Mailboxes.FirstOrDefault()?.Address ?? "未知发件人";
                result.Add(new(account.Id, inbox.UidValidity + ":" + item.UniqueId.Id, code, sender, received, received.AddMinutes(10)));
            }
        }
        await client.DisconnectAsync(true, ct);
        return result.ToArray();
    }
}
