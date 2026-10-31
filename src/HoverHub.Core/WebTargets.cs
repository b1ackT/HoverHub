namespace HoverHub.Core;

public static class WebTargets
{
    public static string? Site(string key) => key switch
    {
        "bilibili" => "https://www.bilibili.com/", "bilibili-live" => "https://live.bilibili.com/",
        "douyin" => "https://www.douyin.com/", "pixiv" => "https://www.pixiv.net/", "x" => "https://x.com/", _ => null
    };
    public static bool ValidUrl(string? value) => value is { Length: > 0 and <= 4096 } && Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback) && uri.UserInfo.Length == 0;
}
