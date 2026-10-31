namespace HoverHub.Core;

public readonly record struct NotificationStamp(uint Id, long CreatedTicks);

public sealed class NotificationTracker
{
    private HashSet<NotificationStamp> previous = [];
    private bool primed;
    public int Observe(IEnumerable<NotificationStamp> snapshot) => ObserveNew(snapshot).Length;
    public NotificationStamp[] ObserveNew(IEnumerable<NotificationStamp> snapshot)
    {
        var current = snapshot.ToHashSet();
        NotificationStamp[] added = primed ? current.Where(x => !previous.Contains(x)).ToArray() : [];
        previous = current; primed = true; return added;
    }
    public void Reset() { previous.Clear(); primed = false; }
}
