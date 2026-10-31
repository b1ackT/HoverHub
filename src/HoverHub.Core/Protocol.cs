using System.Buffers.Binary;
using System.Text.Json;

namespace HoverHub.Core;

public sealed record CommandRequest(string RequestId, string Command, JsonElement Arguments)
{
    public static CommandRequest Create(string command, object? arguments = null) =>
        new(Guid.NewGuid().ToString("N"), command, JsonSerializer.SerializeToElement(arguments ?? new { }, Wire.Json));

    public string? String(string key) => Arguments.ValueKind == JsonValueKind.Object &&
        Arguments.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

public sealed record CommandResult(string RequestId, bool Success, string Code, string Message, object? Data = null)
{
    public static CommandResult Ok(CommandRequest request, string message, object? data = null) =>
        new(request.RequestId, true, "ok", message, data);
    public static CommandResult Fail(CommandRequest request, string code, string message) =>
        new(request.RequestId, false, code, message);
}

public static class Wire
{
    public const int MaxBytes = 1024 * 1024;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };

    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        if (body.Length > MaxBytes) throw new InvalidDataException("消息超过 1 MiB。");
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellationToken)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellationToken);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size <= 0 || size > MaxBytes) throw new InvalidDataException("无效消息长度。");
        byte[] body = new byte[size];
        await stream.ReadExactlyAsync(body, cancellationToken);
        return JsonSerializer.Deserialize<T>(body, Json) ?? throw new InvalidDataException("空消息。");
    }
}
