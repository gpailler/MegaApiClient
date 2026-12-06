namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  internal class PreLoginRequest : RequestBase
  {
    public PreLoginRequest(string userHandle)
      : base("us0")
    {
      UserHandle = userHandle;
    }

    [JsonPropertyName("user")]
    public string UserHandle { get; set; }
  }

  internal class PreLoginResponse
  {
    [JsonPropertyName("s")]
    public string? Salt { get; set; }

    [JsonPropertyName("v")]
    public int Version { get; set; }
  }
}
