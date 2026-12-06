namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  internal class DownloadUrlRequest : RequestBase
  {
    public DownloadUrlRequest(INode node)
      : base("g")
    {
      Id = node.Id;

      if (node is PublicNode publicNode)
      {
        QueryArguments["n"] = publicNode.ShareId!;
      }
    }

    [JsonPropertyName("g")]
    public int G { get; } = 1;

    [JsonPropertyName("n")]
    public string Id { get; set; }
  }

  internal class DownloadUrlRequestFromId : RequestBase
  {
    public DownloadUrlRequestFromId(string id)
      : base("g")
    {
      Id = id;
    }

    [JsonPropertyName("g")]
    public int G { get; } = 1;

    [JsonPropertyName("p")]
    public string Id { get; set; }
  }

  internal class DownloadUrlResponse
  {
    [JsonPropertyName("g")]
    public string Url { get; set; } = null!;

    [JsonPropertyName("s")]
    public long Size { get; set; }

    [JsonPropertyName("at")]
    public string SerializedAttributes { get; set; } = null!;

    [JsonPropertyName("fa")]
    public string? SerializedFileAttributes { get; set; }
  }
}
