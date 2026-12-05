namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Linq;
  using System.Runtime.Serialization;
  using Newtonsoft.Json;
  using Newtonsoft.Json.Linq;

  internal class GetNodesRequest : RequestBase
  {
    public GetNodesRequest(string shareId = null)
      : base("f")
    {
      C = 1;

      if (shareId != null)
      {
        QueryArguments["n"] = shareId;

        // Retrieve all nodes in all subfolders
        R = 1;
      }
    }

    [JsonProperty("c")]
    public int C { get; private set; }

    [JsonProperty("r")]
    public int R { get; private set; }
  }

  internal class GetNodesResponse
  {
    private readonly byte[] _masterKey;
    private readonly IEnumerable<SharedKey> _additionalSharedKeys;
    private readonly bool _folderLink;
    private List<SharedKey> _sharedKeys;

    public GetNodesResponse(byte[] masterKey, IEnumerable<SharedKey> additionalSharedKeys = null, bool folderLink = false)
    {
      _masterKey = masterKey;
      _additionalSharedKeys = additionalSharedKeys;
      _folderLink = folderLink;
    }

    public Node[] Nodes { get; private set; }

    public Node[] UnsupportedNodes { get; private set; }

    [JsonProperty("f")]
    public JRaw NodesSerialized { get; private set; }

    [JsonProperty("ok")]
    public List<SharedKey> SharedKeys
    {
      get => _sharedKeys;
      private set => _sharedKeys = value;
    }

    [OnDeserialized]
    public void OnDeserialized(StreamingContext ctx)
    {
      if (_additionalSharedKeys != null)
      {
        // Share keys coming from the ^!keys attribute replace the ones returned with the nodes
        var sharedKeys = _additionalSharedKeys.ToList();
        sharedKeys.AddRange((_sharedKeys ?? new List<SharedKey>()).Where(x => sharedKeys.All(y => y.Id != x.Id)).ToList());
        _sharedKeys = sharedKeys;
      }

      _sharedKeys = _sharedKeys ?? new List<SharedKey>();

      var nodesSerialized = NodesSerialized.ToString();
      var masterKeyHandle = _folderLink ? GetRootNodeId(nodesSerialized) : null;
      var tempNodes = JsonConvert.DeserializeObject<Node[]>(nodesSerialized, new NodeConverter(_masterKey, ref _sharedKeys, masterKeyHandle));

      UnsupportedNodes = tempNodes.Where(x => x.EmptyKey).ToArray();
      Nodes = tempNodes.Where(x => !x.EmptyKey).ToArray();
    }

    /// <summary>
    /// The keys of the nodes of a folder link are encrypted with the key of the link
    /// and identified by the id of the shared folder (the only node without parent)
    /// </summary>
    private static string GetRootNodeId(string nodesSerialized)
    {
      var nodes = JArray.Parse(nodesSerialized).OfType<JObject>().ToArray();
      var ids = new HashSet<string>(nodes.Select(x => (string)x["h"]));
      var rootNode = nodes.FirstOrDefault(x => !ids.Contains((string)x["p"]));

      return (string)rootNode?["h"];
    }
  }
}
