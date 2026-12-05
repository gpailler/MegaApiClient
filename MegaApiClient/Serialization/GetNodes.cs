namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Linq;
  using System.Text.Json;
  using System.Text.Json.Serialization;

  internal class GetNodesRequest : RequestBase
  {
    public GetNodesRequest(string? shareId = null)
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

    [JsonPropertyName("c")]
    public int C { get; set; }

    [JsonPropertyName("r")]
    public int R { get; set; }
  }

  /// <summary>
  /// Nodes and share keys as returned by Mega
  /// </summary>
  internal class GetNodesResponseData
  {
    [JsonPropertyName("f")]
    public NodeData[]? Nodes { get; set; }

    [JsonPropertyName("ok")]
    public List<SharedKey>? SharedKeys { get; set; }
  }

  internal class GetNodesResponse
  {
    /// <param name="data">Nodes and share keys returned by Mega</param>
    /// <param name="masterKey">Master key of the account, or key of the folder link</param>
    /// <param name="additionalSharedKeys">Share keys not returned with the nodes (or null)</param>
    /// <param name="folderLink">The nodes are those of a folder link</param>
    public GetNodesResponse(GetNodesResponseData data, byte[] masterKey, IEnumerable<SharedKey>? additionalSharedKeys = null, bool folderLink = false)
    {
      var sharedKeys = data.SharedKeys ?? new List<SharedKey>();
      if (additionalSharedKeys != null)
      {
        // Share keys coming from the ^!keys attribute replace the ones returned with the nodes
        var mergedSharedKeys = additionalSharedKeys.ToList();
        mergedSharedKeys.AddRange(sharedKeys.Where(x => mergedSharedKeys.All(y => y.Id != x.Id)).ToList());
        sharedKeys = mergedSharedKeys;
      }

      SharedKeys = sharedKeys;

      var nodesData = data.Nodes ?? new NodeData[0];
      var masterKeyHandle = folderLink ? GetRootNodeId(nodesData) : null;
      var nodes = nodesData.Select(x => new Node(x, masterKey, sharedKeys, masterKeyHandle)).ToArray();

      UnsupportedNodes = nodes.Where(x => x.EmptyKey).ToArray();
      Nodes = nodes.Where(x => !x.EmptyKey).ToArray();
    }

    public Node[] Nodes { get; }

    public Node[] UnsupportedNodes { get; }

    public List<SharedKey> SharedKeys { get; }

    public static GetNodesResponse Deserialize(string json, byte[] masterKey, IEnumerable<SharedKey>? additionalSharedKeys = null, bool folderLink = false)
    {
      var data = JsonSerializer.Deserialize(json, MegaJsonContext.Instance.GetNodesResponseData);

      return new GetNodesResponse(data!, masterKey, additionalSharedKeys, folderLink);
    }

    /// <summary>
    /// The keys of the nodes of a folder link are encrypted with the key of the link
    /// and identified by the id of the shared folder (the only node without parent)
    /// </summary>
    private static string? GetRootNodeId(NodeData[] nodes)
    {
      var ids = new HashSet<string?>(nodes.Select(x => x.Id));

      return nodes.FirstOrDefault(x => !ids.Contains(x.ParentId))?.Id;
    }
  }
}
