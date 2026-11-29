using System.Text.Json.Serialization;

namespace Bearcat.ImageHosters.LoePic.Api;

public class UploadResponse
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("links")]
    public UploadLinks? Links { get; init; }
}
