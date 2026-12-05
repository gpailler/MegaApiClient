namespace CG.Web.MegaApiClient.Tests
{
  using System.Linq;
  using CG.Web.MegaApiClient.Cryptography;
  using CG.Web.MegaApiClient.Serialization;
  using Newtonsoft.Json;
  using Xunit;

  public class FolderLinkKeysTests
  {
    private const string RootId = "rootId00";

    [Theory]
    [InlineData("{0}")]
    [InlineData("otherId1:{1}/{0}")]
    [InlineData("otherId1:{1}/otherId2:{1}/{0}")]
    [InlineData("{0}/otherId1:{1}")]
    public void GetNodesResponse_FolderLink_UsesTheKeyOfTheLink(string keyFormat)
    {
      var linkKey = Crypto.CreateAesKey();
      var otherKey = Crypto.CreateAesKey().Concat(Crypto.CreateAesKey()).ToArray().ToBase64();
      var json = $"{{\"f\":[{GetNodeJson(RootId, "parentId", "Root", linkKey, keyFormat, otherKey)},{GetNodeJson("childId0", RootId, "Child", linkKey, keyFormat, otherKey)}]}}";

      var response = JsonConvert.DeserializeObject<GetNodesResponse>(json, new GetNodesResponseConverter(linkKey, folderLink: true));

      Assert.Equal(new[] { "Root", "Child" }, response.Nodes.Select(x => x.Name));
    }

    [Theory]
    [InlineData("{0}")]
    [InlineData("otherId1:{1}/{0}")]
    [InlineData("{0}/childId0:{1}")]
    [InlineData("childId0:{1}/{0}")]
    public void PublicNode_FolderLink_OnlyTheSharedFolderIsTheRoot(string keyFormat)
    {
      var linkKey = Crypto.CreateAesKey();
      var otherKey = Crypto.CreateAesKey().Concat(Crypto.CreateAesKey()).ToArray().ToBase64();
      var json = $"{{\"f\":[{GetNodeJson(RootId, "parentId", "Root", linkKey, keyFormat, otherKey)},{GetNodeJson("childId0", RootId, "Child", linkKey, keyFormat, otherKey)}]}}";

      var response = JsonConvert.DeserializeObject<GetNodesResponse>(json, new GetNodesResponseConverter(linkKey, folderLink: true));
      var nodes = response.Nodes.Select(x => new PublicNode(x, "shareId")).ToArray();

      Assert.Equal(new[] { NodeType.Root, NodeType.Directory }, nodes.Select(x => x.Type));
      Assert.Equal(new[] { null, RootId }, nodes.Select(x => x.ParentId));
    }

    private static string GetNodeJson(string id, string parentId, string name, byte[] linkKey, string keyFormat, string otherKey)
    {
      var key = Crypto.CreateAesKey();
      var attributes = Crypto.EncryptAttributes(new Attributes(name), key).ToBase64();
      var serializedKey = string.Format(keyFormat, $"{RootId}:{Crypto.EncryptKey(key, linkKey).ToBase64()}", otherKey);

      return $"{{\"h\":\"{id}\",\"p\":\"{parentId}\",\"t\":1,\"a\":\"{attributes}\",\"k\":\"{serializedKey}\",\"ts\":0}}";
    }
  }
}
