namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  internal class GetUserDataRequest : RequestBase
  {
    public GetUserDataRequest()
      : base("ug")
    {
    }

    [JsonPropertyName("v")]
    public int Version { get; } = 1;
  }

  internal class GetUserDataResponse
  {
    [JsonPropertyName("^!keys")]
    public VersionedAttribute? KeysAttribute { get; set; }

    internal class VersionedAttribute
    {
      [JsonPropertyName("av")]
      public string? Value { get; set; }

      [JsonPropertyName("v")]
      public string? Version { get; set; }
    }
  }

  internal class UpdateKeysAttributeRequest : RequestBase
  {
    public UpdateKeysAttributeRequest(string value, string? previousVersion)
      : base("upv")
    {
      KeysAttribute = new[] { value, previousVersion };
    }

    [JsonPropertyName("^!keys")]
    public string?[] KeysAttribute { get; set; }
  }

  internal class UpdateKeysAttributeResponse
  {
    [JsonPropertyName("^!keys")]
    public string? Version { get; set; }
  }
}
