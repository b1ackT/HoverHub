using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed class WebDownloadJob
    {
        public string Id { get; set; } = "";
        public string File { get; set; } = "";
        public string Source { get; set; } = "";
        public string State { get; set; } = "queued";
        public long Bytes { get; set; }
        public string? Error { get; set; }
    }
    private sealed record ImageWork(WebDownloadJob Job, Uri Uri, string Referrer, string Cookie, string UserAgent);
    private readonly List<WebDownloadJob> downloadJobs = [];
    private readonly Queue<ImageWork> imageQueue = new();
    private bool downloadingImages;
    private string DownloadDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "HoverHub");
    private string DownloadHistoryFile => Path.Combine(FileLog.DirectoryPath, "downloads.json");

    private void RegisterWebDownloads()
    {
        router.Register("web.downloads", "查看最近图片下载记录", (r, ct) => OnUi(r, () =>
        {
            webWindow?.Hint(downloadJobs.Count == 0 ? "还没有图片下载记录。" : string.Join("\n", downloadJobs.TakeLast(5).Select(j => $"{Path.GetFileName(j.File)} · {j.State} · {j.Bytes / 1024} KB")));
            return CommandResult.Ok(r, "最近图片下载记录", downloadJobs.TakeLast(100).ToArray());
        }, ct));
        try
        {
            if (File.Exists(DownloadHistoryFile) && new FileInfo(DownloadHistoryFile).Length < 256 * 1024)
                foreach (var job in JsonSerializer.Deserialize<WebDownloadJob[]>(File.ReadAllText(DownloadHistoryFile)) ?? [])
                { if (job.State is "queued" or "downloading") job.State = "interrupted"; downloadJobs.Add(job); }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        router.Register("web.images", "将当前 Pixiv 作品或 X 帖子的图片加入下载队列", async (r, ct) =>
        {
            return await Dispatcher.InvokeAsync(async () =>
            {
                if (webWindow?.Browser.CoreWebView2 == null) return CommandResult.Fail(r, "not_open", "请先打开 Pixiv 作品页或 X 帖子。");
                var window = webWindow;
                const string script = """
                (async()=>{
                  const u=new URL(location.href), result={images:[],source:u.origin+u.pathname};
                  if(u.hostname==='www.pixiv.net'||u.hostname==='pixiv.net'){
                    const id=u.pathname.match(/artworks\/(\d+)/)?.[1];if(!id)return {...result,error:'请打开具体 Pixiv 作品页'};
                    const abort=new AbortController(),timeout=setTimeout(()=>abort.abort(),7000);
                    try{const response=await fetch('/ajax/illust/'+id+'/pages',{credentials:'same-origin',signal:abort.signal});const data=await response.json();
                      if(data.error||!Array.isArray(data.body))return {...result,error:'请先登录 Pixiv 或检查作品访问权限'};
                      result.images=data.body.slice(0,100).map((p,i)=>({url:p.urls.original,name:'pixiv-'+id+'-p'+i}));
                    }finally{clearTimeout(timeout)}
                  }else if(u.hostname==='x.com'||u.hostname==='www.x.com'||u.hostname==='twitter.com'){
                    const id=u.pathname.match(/status\/(\d+)/)?.[1];if(!id)return {...result,error:'请打开具体 X 帖子后保存图片'};
                    const modal=document.querySelector('[role="dialog"]');
                    const article=[...document.querySelectorAll('article')].find(a=>[...a.querySelectorAll('a[href]')].some(x=>x.getAttribute('href').includes('/status/'+id)));
                    const root=modal||article;if(!root)return {...result,error:'帖子图片尚未加载'};
                    result.images=[...new Set([...root.querySelectorAll('img')].map(x=>x.currentSrc||x.src).filter(x=>x.startsWith('https://pbs.twimg.com/media/')))].map((src,i)=>{const img=new URL(src);img.searchParams.set('name','orig');return {url:img.href,name:'x-'+id+'-'+i}});
                  }else return {...result,error:'当前仅支持 Pixiv 作品图片与 X 帖子图片'};
                  return result;
                })()
                """;
                string raw = await window.Browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = script, awaitPromise = true, returnByValue = true })).WaitAsync(TimeSpan.FromSeconds(9), ct);
                using var parsed = JsonDocument.Parse(raw);
                if (!parsed.RootElement.TryGetProperty("result", out var result) || !result.TryGetProperty("value", out var value)) return CommandResult.Fail(r, "page_unavailable", "无法读取当前作品，请等待页面加载。");
                if (value.TryGetProperty("error", out var error)) return CommandResult.Fail(r, "page_unavailable", error.GetString() ?? "无法读取作品。");
                string source = value.GetProperty("source").GetString() ?? "";
                var sourceUri = new Uri(source);
                int count = 0;
                foreach (var image in value.GetProperty("images").EnumerateArray().Take(100))
                {
                    if (!Uri.TryCreate(image.GetProperty("url").GetString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                        !(uri.Host.EndsWith(".pximg.net", StringComparison.OrdinalIgnoreCase) || uri.Host == "pbs.twimg.com")) continue;
                    string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
                    if (extension.Length == 0 && uri.Host == "pbs.twimg.com") extension = uri.Query.Contains("format=png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
                    if (!new[] { ".jpg", ".jpeg", ".png", ".webp", ".gif" }.Contains(extension)) continue;
                    string name = image.GetProperty("name").GetString() ?? "image";
                    name = string.Concat(name.Take(100).Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_'));
                    string file = Path.Combine(DownloadDirectory, name + extension);
                    if (downloadJobs.Any(j => j.File == file && j.State is "queued" or "downloading")) continue;
                    var cookies = await window.Browser.CoreWebView2.CookieManager.GetCookiesAsync(uri.ToString());
                    string cookie = string.Join("; ", cookies.Select(x => x.Name + "=" + x.Value));
                    var job = new WebDownloadJob { Id = Guid.NewGuid().ToString("N"), File = file, Source = source };
                    downloadJobs.Add(job); imageQueue.Enqueue(new(job, uri, sourceUri.GetLeftPart(UriPartial.Authority) + "/", cookie, window.Browser.CoreWebView2.Settings.UserAgent)); count++;
                }
                if (count == 0) return CommandResult.Fail(r, "no_images", "未找到可下载图片；分段视频和 Ugoira 转换暂不支持。");
                SaveDownloadHistory(); _ = DownloadImagesAsync(); window.Hint($"已加入 {count} 张图片；保存到 下载\\HoverHub。");
                return CommandResult.Ok(r, "作品图片已加入下载队列。", new { count, directory = DownloadDirectory });
            }).Task.Unwrap();
        });
    }
    private void SaveDownloadHistory()
    {
        try
        {
            Directory.CreateDirectory(FileLog.DirectoryPath);
            File.WriteAllText(DownloadHistoryFile + ".tmp", JsonSerializer.Serialize(downloadJobs.TakeLast(100).ToArray()));
            File.Move(DownloadHistoryFile + ".tmp", DownloadHistoryFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    private async Task DownloadImagesAsync()
    {
        if (downloadingImages) return;
        downloadingImages = true;
        try
        {
            Directory.CreateDirectory(DownloadDirectory);
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            while (imageQueue.TryDequeue(out var work) && !lifetime.IsCancellationRequested)
            {
                var job = work.Job; string part = job.File + "." + job.Id[..8] + ".part";
                if (File.Exists(job.File)) { job.State = "exists"; SaveDownloadHistory(); continue; }
                try
                {
                    job.State = "downloading"; SaveDownloadHistory();
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromMinutes(2));
                    using var request = new HttpRequestMessage(HttpMethod.Get, work.Uri);
                    request.Headers.Referrer = new Uri(work.Referrer); request.Headers.TryAddWithoutValidation("User-Agent", work.UserAgent);
                    if (work.Cookie.Length > 0) request.Headers.Add("Cookie", work.Cookie);
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token); response.EnsureSuccessStatusCode();
                    if (response.Content.Headers.ContentType?.MediaType is { } type && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && type != "application/octet-stream") throw new InvalidDataException("服务器未返回图片。");
                    await using (var source = await response.Content.ReadAsStreamAsync(timeout.Token))
                    await using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                    {
                        var buffer = new byte[65536]; int read;
                        while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
                        {
                            job.Bytes += read; if (job.Bytes > 256 * 1024 * 1024) throw new InvalidDataException("图片超过单文件限制。");
                            await file.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                        }
                    }
                    File.Move(part, job.File); job.State = "completed";
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException or UnauthorizedAccessException)
                {
                    job.State = lifetime.IsCancellationRequested ? "interrupted" : "failed"; job.Error = ex.GetType().Name;
                    try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { }
                }
                SaveDownloadHistory();
                webWindow?.Hint($"图片下载：{Path.GetFileName(job.File)} · {job.State}");
            }
        }
        finally { downloadingImages = false; }
    }
}
