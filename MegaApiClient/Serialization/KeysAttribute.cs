namespace CG.Web.MegaApiClient.Serialization
{
  using Newtonsoft.Json;

  internal class GetUserDataRequest : RequestBase
  {
    public GetUserDataRequest()
      : base("ug")
    {
    }

    [JsonProperty("v")]
    public int Version => 1;
  }

  internal class GetUserDataResponse
  {
    [JsonProperty("^!keys")]
    public VersionedAttribute KeysAttribute { get; private set; }

    internal class VersionedAttribute
    {
      [JsonProperty("av")]
      public string Value { get; private set; }

      [JsonProperty("v")]
      public string Version { get; private set; }
    }
  }

  internal class UpdateKeysAttributeRequest : RequestBase
  {
    public UpdateKeysAttributeRequest(string value, string previousVersion)
      : base("upv")
    {
      KeysAttribute = new[] { value, previousVersion };
    }

    [JsonProperty("^!keys")]
    public string[] KeysAttribute { get; private set; }
  }

  internal class UpdateKeysAttributeResponse
  {
    [JsonProperty("^!keys")]
    public string Version { get; private set; }
  }
}
