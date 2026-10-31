namespace HoverHub.Core;

public sealed record MediaCandidate(string Id, string App, bool Playing, bool Current);
public static class MediaPriority
{
    public static string? Select(IEnumerable<MediaCandidate> input, string preferredApp, string? preferredSession = null)
    {
        var all = input.ToArray();
        return all.FirstOrDefault(x => x.Id == preferredSession && x.Playing)?.Id
            ?? all.FirstOrDefault(x => x.App == preferredApp && x.Playing)?.Id
            ?? all.FirstOrDefault(x => x.Current && x.Playing)?.Id
            ?? all.FirstOrDefault(x => x.Playing)?.Id
            ?? all.FirstOrDefault(x => x.Id == preferredSession)?.Id
            ?? all.FirstOrDefault(x => x.App == preferredApp)?.Id
            ?? all.FirstOrDefault(x => x.Current)?.Id ?? all.FirstOrDefault()?.Id;
    }
}
