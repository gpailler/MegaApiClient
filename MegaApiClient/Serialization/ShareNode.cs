namespace CG.Web.MegaApiClient.Serialization
{
  using System.Collections.Generic;
  using System.Linq;
  using CG.Web.MegaApiClient.Cryptography;
  using Newtonsoft.Json;

  internal class ShareNodeRequest : RequestBase
  {
    /// <param name="node">Node to share</param>
    /// <param name="shareKey">Share key of the node</param>
    /// <param name="nodes">Nodes of the account when the share key is not already used by a share (or null)</param>
    /// <param name="masterKey">
    /// Master key for the accounts sending their share keys to Mega (or null for the accounts
    /// storing them in the ^!keys attribute)
    /// </param>
    public ShareNodeRequest(INode node, byte[] shareKey, IEnumerable<INode> nodes, byte[] masterKey = null)
      : base("s2")
    {
      Id = node.Id;
      Options = new object[] { new { r = 0, u = "EXP" } };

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
        Share.AddItem(sharedNode.Id, ((INodeCrypto)sharedNode).FullKey, shareKey);
      }
    }

    private IEnumerable<INode> GetRecursiveChildren(INode[] nodes, INode parent)
    {
      var parentIds = new Dictionary<string, string>();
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

    [JsonProperty("n")]
    public string Id { get; private set; }

    [JsonProperty("ha")]
    public string HandleAuth { get; private set; }

    [JsonProperty("s")]
    public object[] Options { get; private set; }

    [JsonProperty("cr")]
    public ShareData Share { get; private set; }

    [JsonProperty("ok")]
    public string SharedKey { get; private set; }
  }
}
