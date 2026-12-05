namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Json.Serialization;

  internal class GetDownloadLinkRequest : RequestBase
  {
    public GetDownloadLinkRequest(INode node)
      : base("l")
    {
      Id = node.Id;
    }

    [JsonPropertyName("n")]
    public string Id { get; set; }
  }
}
