namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  internal class DownloadFileAttributeRequest : RequestBase
  {
    public DownloadFileAttributeRequest(string fileAttributeHandle)
      : base("ufa")
    {
      Id = fileAttributeHandle;
    }

    [JsonPropertyName("ssl")]
    public int Ssl => 2;

    [JsonPropertyName("r")]
    public int R => 1;

    [JsonPropertyName("fah")]
    public string Id { get; set; }
  }

  internal class DownloadFileAttributeResponse
  {
    [JsonPropertyName("p")]
    public string Url { get; set; } = null!;
  }
}
