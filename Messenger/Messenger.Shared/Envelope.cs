using System.Text.Json;

namespace Messenger.Shared;

public class Envelope
{
    public string Type { get; set; } = string.Empty;
    public JsonElement? Data { get; set; }

    public static Envelope Create<T>(string type, T data)
    {
        return new Envelope
        {
            Type = type,
            Data = JsonSerializer.SerializeToElement(data, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
        };
    }

    public T? GetData<T>() => Data is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } el
        ? el.Deserialize<T>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) : default;
}