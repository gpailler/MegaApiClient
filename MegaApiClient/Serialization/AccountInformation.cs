namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Linq;
  using System.Text.Json.Serialization;

  internal class AccountInformationRequest : RequestBase
  {
    public AccountInformationRequest()
      : base("uq")
    {
    }

    [JsonPropertyName("strg")]
    public int Storage { get; } = 1;

    [JsonPropertyName("xfer")]
    public int Transfer { get; } = 0;

    [JsonPropertyName("pro")]
    public int AccountType { get; } = 0;
  }

  internal class AccountInformationResponse : IAccountInformation
  {
    [JsonPropertyName("mstrg")]
    public long TotalQuota { get; set; }

    [JsonPropertyName("cstrg")]
    public long UsedQuota { get; set; }

    [JsonPropertyName("cstrgn")]
    public Dictionary<string, long[]> MetricsSerialized { get; set; } = null!;

    [JsonIgnore]
    public IEnumerable<IStorageMetrics> Metrics => MetricsSerialized.Select(x => (IStorageMetrics)new StorageMetrics(x.Key, x.Value));

    private class StorageMetrics : IStorageMetrics
    {
      public StorageMetrics(string nodeId, long[] metrics)
      {
        NodeId = nodeId;
        BytesUsed = metrics[0];
        FilesCount = metrics[1];
        FoldersCount = metrics[2];
      }

      public string NodeId { get; }

      public long BytesUsed { get; }

      public long FilesCount { get; }

      public long FoldersCount { get; }
    }
  }
}
