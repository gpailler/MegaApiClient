namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Text.Json.Serialization;

  internal abstract class RequestBase
  {
    protected RequestBase(string action)
    {
      Action = action;
      QueryArguments = new Dictionary<string, string>();
    }

    [JsonPropertyName("a")]
    [JsonPropertyOrder(-1)]
    public string Action { get; }

    [JsonIgnore]
    public Dictionary<string, string> QueryArguments { get; }
  }
}
