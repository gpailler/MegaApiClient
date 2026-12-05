namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  /// <summary>
  /// Node as returned by Mega
  /// </summary>
  internal class NodeData
  {
    [JsonPropertyName("h")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("p")]
    public string? ParentId { get; set; }

    [JsonPropertyName("u")]
    public string? Owner { get; set; }

    [JsonPropertyName("t")]
    public NodeType Type { get; set; }

    [JsonPropertyName("s")]
    public long Size { get; set; }

    [JsonPropertyName("ts")]
    public long CreationDate { get; set; }

    [JsonPropertyName("a")]
    public string? Attributes { get; set; }

    [JsonPropertyName("k")]
    public string? Key { get; set; }

    [JsonPropertyName("fa")]
    public string? FileAttributes { get; set; }

    [JsonPropertyName("su")]
    public string? SharingId { get; set; }

    [JsonPropertyName("sk")]
    public string? SharingKey { get; set; }
  }
}
