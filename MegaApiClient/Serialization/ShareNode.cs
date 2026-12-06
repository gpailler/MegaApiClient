namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Linq;
  using CG.Web.MegaApiClient.Cryptography;
  using System.Text.Json.Serialization;

  internal class ShareNodeRequest : RequestBase
  {
    /// <param name="node">Node to share</param>
    /// <param name="shareKey">Share key of the node</param>
    /// <param name="nodes">Nodes of the account when the share key is not already used by a share (or null)</param>
    /// <param name="masterKey">
    /// Master key for the accounts sending their share keys to Mega (or null for the accounts
    /// storing them in the ^!keys attribute)
    /// </param>
    public ShareNodeRequest(INode node, byte[] shareKey, IEnumerable<INode>? nodes, byte[]? masterKey = null)
      : base("s2")
    {
      Id = node.Id;
      Options = new[] { new ShareOption() };

      // Both fields are still required when the share key is stored in the ^!keys attribute
      SharedKey = (masterKey == null ? new byte[16] : Crypto.EncryptKey(shareKey, masterKey)).ToBase64();
      HandleAuth = (masterKey == null ? new byte[16] : Crypto.EncryptKey((node.Id + node.Id).ToBytes(), masterKey)).ToBase64();

      if (nodes != null)
      {
        AddShareData(node, shareKey, nodes);
      }
    }

    private void AddShareData(INode node, byte[] shareKey, IEnumerable<INode> nodes)
    {
      Share = new ShareData(node.Id);
      foreach (var sharedNode in new[] { node }.Concat(GetRecursiveChildren(nodes.ToArray(), node)))
      {
        Share.AddItem(sharedNode.Id, ((INodeCrypto)sharedNode).FullKey!, shareKey);
      }
    }

    private static IEnumerable<INode> GetRecursiveChildren(INode[] nodes, INode parent)
    {
      var parentIds = new Dictionary<string, string?>();
      foreach (var node in nodes)
      {
        parentIds[node.Id] = node.ParentId;
      }

      foreach (var node in nodes.Where(x => x.Type == NodeType.Directory || x.Type == NodeType.File))
      {
        var parentId = node.Id;
        while (parentId != null && parentIds.TryGetValue(parentId, out parentId))
        {
          if (parentId == parent.Id)
          {
            yield return node;
            break;
          }
        }
      }
    }

    [JsonPropertyName("n")]
    public string Id { get; set; }

    [JsonPropertyName("ha")]
    public string HandleAuth { get; set; }

    [JsonPropertyName("s")]
    public ShareOption[] Options { get; set; }

    [JsonPropertyName("cr")]
    public ShareData? Share { get; set; }

    [JsonPropertyName("ok")]
    public string SharedKey { get; set; }

    /// <summary>
    /// Export share (link) with a read-only access
    /// </summary>
    internal class ShareOption
    {
      [JsonPropertyName("r")]
      public int AccessLevel { get; } = 0;

      [JsonPropertyName("u")]
      public string User { get; } = "EXP";
    }
  }
}
