namespace HoverHub.Core;

public sealed record CommandCapability(string Command, string Description, bool PreservesForeground);
public sealed record ActivityEntry(long Sequence, DateTimeOffset Time, string Command, string Code, string Message);

public sealed class CommandRouter
{
    private readonly Dictionary<string, (CommandCapability Capability, Func<CommandRequest, CancellationToken, Task<CommandResult>> Handler)> handlers = new(StringComparer.Ordinal);
    private readonly Queue<ActivityEntry> activity = new();
    private readonly object gate = new();
    private long sequence;
    public event Action<ActivityEntry>? Completed;

    public void Register(string command, string description,
        Func<CommandRequest, CancellationToken, Task<CommandResult>> handler, bool preservesForeground = true)
        => handlers.Add(command, (new(command, description, preservesForeground), handler));

    public CommandCapability[] Capabilities => handlers.Values.Select(x => x.Capability).OrderBy(x => x.Command).ToArray();

    public ActivityEntry[] ReadActivity(long after = 0)
    {
        lock (gate) return activity.Where(x => x.Sequence > after).ToArray();
    }

    public async Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken cancellationToken = default)
    {
        CommandResult result;
        if (string.IsNullOrWhiteSpace(request.RequestId) || string.IsNullOrWhiteSpace(request.Command) ||
            request.Arguments.ValueKind != System.Text.Json.JsonValueKind.Object)
            result = CommandResult.Fail(request, "invalid_request", "命令需要 requestId、command 和 arguments 对象。");
        else if (!handlers.TryGetValue(request.Command, out var entry))
            result = CommandResult.Fail(request, "unsupported", "当前版本不支持此命令。");
        else
        {
            try { result = await entry.Handler(request, cancellationToken); }
            catch (OperationCanceledException) { result = CommandResult.Fail(request, "cancelled", "操作取消或超时；请先检查实际状态再重试。"); }
            catch (Exception ex) { result = CommandResult.Fail(request, "failed", ex.Message); }
        }
        // Polling reads are deliberately not added to the activity feed.
        if (request.Command is not ("system.status" or "system.activity" or "system.capabilities" or "media.status" or "lyrics.status" or "notifications.status" or "hud.status" or "web.status" or "web.media.status" or "files.explorer.status" or "process.status" or "information.status" or "information.history" or "ambient.status" or "radar.status" or "hud.presentation.status" or "hud.widgets.status"))
        {
            ActivityEntry item;
            lock (gate)
            {
                item = new(++sequence, DateTimeOffset.Now, request.Command, result.Code, result.Message);
                activity.Enqueue(item);
                while (activity.Count > 100) activity.Dequeue();
            }
            Completed?.Invoke(item);
        }
        return result;
    }
}
