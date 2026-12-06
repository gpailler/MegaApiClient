using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CG.Web.MegaApiClient.Serialization;
using CG.Web.MegaApiClient.Tests.Context;
using Moq;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  using ITestContext = Context.ITestContext;
  public abstract class NodeOperations : TestsBase
  {
    private const string DefaultNodeName = "NodeName";

    protected NodeOperations(ITestContext context, ITestOutputHelper testOutputHelper)
      : base(context, testOutputHelper)
    {
    }

    [Theory]
    [InlineData(NodeType.Root)]
    [InlineData(NodeType.Inbox)]
    [InlineData(NodeType.Trash)]
    public async Task Validate_DefaultNodes_Succeeds(NodeType nodeType)
    {
      // Arrange + Act
      var nodes = (await Context.Client.GetNodesAsync()).ToArray();

      // Assert
      Assert.Equal(Context.ProtectedNodes.Count(), nodes.Length);
      var node = Assert.Single(nodes, x => x.Type == nodeType);
      Assert.Empty(node.ParentId);
      Assert.Null(node.Name);
      Assert.Equal(0, node.Size);
    }

    [Theory]
    [InlineData(NodeType.Root)]
    [InlineData(NodeType.Trash)]
    public async Task CreateFolder_Succeeds(NodeType parentNodeType)
    {
      // Arrange
      var parentNode = await GetNodeAsync(parentNodeType);

      // Act
      var createdNode = await CreateFolderNodeAsync(parentNode);

      // Assert
      Assert.NotNull(createdNode);
      Assert.Equal(DefaultNodeName, createdNode.Name);
      Assert.Equal(NodeType.Directory, createdNode.Type);
      Assert.Equal(0, createdNode.Size);
      Assert.NotNull(createdNode.ParentId);
      Assert.Equal(parentNode.Id, createdNode.ParentId);
      Assert.Single(await Context.Client.GetNodesAsync(), x => x.Name == DefaultNodeName);
    }

    [Theory, MemberData(nameof(InvalidCreateFolderParameters))]
    public async Task CreateFolder_InvalidParameters_Throws(string name, NodeType? parentNodeType, Type expectedExceptionType, string expectedMessage)
    {
      var parentNode = parentNodeType == null ? null : Mock.Of<INode>(x => x.Type == parentNodeType.Value);
      var exception = await Assert.ThrowsAsync(expectedExceptionType, () => Context.Client.CreateFolderAsync(name, parentNode));
      Assert.Equal(expectedMessage, exception.GetType() == typeof(ArgumentNullException) ? ((ArgumentNullException)exception).ParamName : exception.Message);
    }

    public static IEnumerable<object[]> InvalidCreateFolderParameters
    {
      get
      {
        yield return new object[] { null, null, typeof(ArgumentNullException), "name" };
        yield return new object[] { "", null, typeof(ArgumentNullException), "name" };
        yield return new object[] { "name", null, typeof(ArgumentNullException), "parent" };
        yield return new object[] { null, NodeType.File, typeof(ArgumentNullException), "name" };
        yield return new object[] { "name", NodeType.File, typeof(ArgumentException), "Invalid parent node" };
      }
    }

    [Theory]
    [InlineData("name", "name")]
    [InlineData("name", "NAME")]
    public async Task CreateFolder_SameName_Succeeds(string nodeName1, string nodeName2)
    {
      // Arrange
      var parentNode = await GetNodeAsync(NodeType.Root);

      // Act
      var node1 = await CreateFolderNodeAsync(parentNode, nodeName1);
      var node2 = await CreateFolderNodeAsync(parentNode, nodeName2);

      // Assert
      Assert.NotEqual(node1, node2);
      Assert.NotSame(node1, node2);
    }

    [Fact]
    public async Task GetNodes_Succeeds()
    {
      // Arrange
      var parentNode = await GetNodeAsync(NodeType.Root);

      // Act
      var createdNode = await CreateFolderNodeAsync(parentNode);

      // Assert
      Assert.Equal(Context.ProtectedNodes.Count() + 1, (await Context.Client.GetNodesAsync()).Count());
      Assert.Single(await Context.Client.GetNodesAsync(parentNode), x => x.Equals(createdNode));
    }

    [Fact]
    public async Task GetNodes_NullParentNode_Throws()
    {
      await Assert.ThrowsAsync<ArgumentNullException>("parent", () => Context.Client.GetNodesAsync(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_Succeeds(bool? moveToTrash)
    {
      // Arrange
      var parentNode = await GetNodeAsync(NodeType.Root);
      var trashNode = await GetNodeAsync(NodeType.Trash);
      var createdNode = await CreateFolderNodeAsync(parentNode);

      // Assert
      var nodes = (await Context.Client.GetNodesAsync(parentNode)).ToArray();
      Assert.Equal(Context.PermanentRootNodes.Count() + 1, nodes.Length);
      Assert.Single(nodes, x => x.Equals(createdNode));
      Assert.Empty(await Context.Client.GetNodesAsync(trashNode));

      // Act
      if (moveToTrash == null)
      {
        await Context.Client.DeleteAsync(createdNode);
      }
      else
      {

        await Context.Client.DeleteAsync(createdNode, moveToTrash.Value);
      }

      // Assert
      Assert.Equal(Context.PermanentRootNodes.Count(), (await Context.Client.GetNodesAsync(parentNode)).Count());

      if (moveToTrash.GetValueOrDefault(true))
      {
        Assert.Single(await Context.Client.GetNodesAsync(trashNode), x => x.Equals(createdNode));
      }
      else
      {
        Assert.Empty(await Context.Client.GetNodesAsync(trashNode));
      }
    }

    [Fact]
    public async Task Delete_NullNode_Throws()
    {
      await Assert.ThrowsAsync<ArgumentNullException>(() => Context.Client.DeleteAsync(null));
    }

    [Theory]
    [InlineData(NodeType.Root)]
    [InlineData(NodeType.Inbox)]
    [InlineData(NodeType.Trash)]
    public async Task Delete_InvalidNode_Throws(NodeType nodeType)
    {
      var node = await GetNodeAsync(nodeType);

      var exception = await Assert.ThrowsAsync<ArgumentException>(() => Context.Client.DeleteAsync(node));
      Assert.Equal("Invalid node type", exception.Message);
    }

    [Theory]
    [InlineData(NodeType.Root)]
    [InlineData(NodeType.Trash)]
    [InlineData(NodeType.Inbox)]
    public async Task SameNode_Equality_Succeeds(NodeType nodeType)
    {
      var node1 = await GetNodeAsync(nodeType);
      var node2 = await GetNodeAsync(nodeType);

      Assert.Equal(node1, node2);
      Assert.Equal(node1.GetHashCode(), node2.GetHashCode());
      Assert.NotSame(node1, node2);
    }

    [Theory, MemberData(nameof(InvalidMoveParameters))]
    public async Task Move_InvalidParameters_Throws(NodeType? nodeType, NodeType? destinationParentNodeType, Type expectedExceptionType, string expectedMessage)
    {
      var node = nodeType == null ? null : Mock.Of<INode>(x => x.Type == nodeType.Value);
      var destinationParentNode = destinationParentNodeType == null ? null : Mock.Of<INode>(x => x.Type == destinationParentNodeType.Value);
      var exception = await Assert.ThrowsAsync(expectedExceptionType, () => Context.Client.MoveAsync(node, destinationParentNode));
      Assert.Equal(expectedMessage, exception.GetType() == typeof(ArgumentNullException) ? ((ArgumentNullException)exception).ParamName : exception.Message);
    }

    public static IEnumerable<object[]> InvalidMoveParameters
    {
      get
      {
        yield return new object[] { null, null, typeof(ArgumentNullException), "node" };
        yield return new object[] { null, NodeType.Directory, typeof(ArgumentNullException), "node" };
        yield return new object[] { NodeType.File, null, typeof(ArgumentNullException), "destinationParentNode" };
        yield return new object[] { NodeType.Root, NodeType.Directory, typeof(ArgumentException), "Invalid node type" };
        yield return new object[] { NodeType.Inbox, NodeType.Directory, typeof(ArgumentException), "Invalid node type" };
        yield return new object[] { NodeType.Trash, NodeType.Directory, typeof(ArgumentException), "Invalid node type" };
        yield return new object[] { NodeType.File, NodeType.File, typeof(ArgumentException), "Invalid destination parent node" };
      }
    }

    [Theory]
    [InlineData(NodeType.Trash)]
    public async Task Move_Succeeds(NodeType destinationParentNodeType)
    {
      // Arrange
      var parentNode = await GetNodeAsync(NodeType.Root);
      var destinationParentNode = await GetNodeAsync(destinationParentNodeType);
      var node = await CreateFolderNodeAsync(parentNode);

      // Assert
      Assert.Single(await Context.Client.GetNodesAsync(parentNode), x => x.Equals(node));
      Assert.Empty(await Context.Client.GetNodesAsync(destinationParentNode));

      // Act
      var movedNode = await Context.Client.MoveAsync(node, destinationParentNode);

      // Assert
      Assert.DoesNotContain(await Context.Client.GetNodesAsync(parentNode), x => x.Equals(node));
      Assert.Single(await Context.Client.GetNodesAsync(destinationParentNode), x => x.Equals(movedNode));
    }

    [Theory]
    [InlineData(NodeType.Directory)]
    [InlineData(NodeType.File)]
    public async Task Rename_Succeeds(NodeType nodeType)
    {
      // Arrange
      var parentNode = await GetNodeAsync(NodeType.Root);
      INode createdNode;
      var modificationDate = new DateTime(2000, 01, 02, 03, 04, 05);
      switch (nodeType)
      {
        case NodeType.Directory:
          createdNode = await Context.Client.CreateFolderAsync("Data", parentNode);
          break;

        case NodeType.File:
          var data = new byte[123];
          new Random().NextBytes(data);

          using (var stream = new MemoryStream(data))
          {
            createdNode = await Context.Client.UploadAsync(stream, "Data", parentNode, modificationDate: modificationDate);
          }

          break;

        default:
          throw new NotSupportedException();
      }

      // Assert
      var nodes = (await Context.Client.GetNodesAsync(parentNode)).ToArray();
      Assert.Equal(Context.PermanentRootNodes.Count() + 1, nodes.Length);
      Assert.Single(nodes, x => x.Equals(createdNode));
      if (nodeType == NodeType.File)
      {
        Assert.Equal(modificationDate, createdNode.ModificationDate);
      }

      // Act
      var renamedNode = await Context.Client.RenameAsync(createdNode, "Data2");

      // Assert
      Assert.Equal("Data2", renamedNode.Name);
      nodes = (await Context.Client.GetNodesAsync(parentNode)).ToArray();
      Assert.Equal(Context.PermanentRootNodes.Count() + 1, nodes.Length);
      Assert.Single(nodes, x => x.Equals(createdNode));
      if (nodeType == NodeType.File)
      {
        Assert.Equal(modificationDate, renamedNode.ModificationDate);
      }
    }

    [Theory]
    [JsonInputsDataAttribute("FileLink")]
    public async Task GetNodeFromLink_WithFileAttributes_Succeeds(string fileLink)
    {
      var node = await Context.Client.GetNodeFromLinkAsync(new Uri(fileLink));

      Assert.NotNull(node);
      Assert.Equal("SharedFile.jpg", node.Name);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.Size, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.ModificationDate, node.ModificationDate);
      Assert.Null(node.CreationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.Fingerprint, node.Fingerprint);
      Assert.Equal(2, node.FileAttributes.Length);
    }

    [Theory]
    [JsonInputsDataAttribute("FolderLink")]
    public async Task GetNodeFromLink_WithFolderLink_Throws(string folderLink)
    {
      var exception = await Assert.ThrowsAsync<ArgumentException>(() => Context.Client.GetNodeFromLinkAsync(new Uri(folderLink)));
      Assert.Equal("Uri must be a valid file share starting with /file/. Use GetNodesFromLink() for folder share (Parameter 'uri')", exception.Message);
    }

    [Theory]
    [JsonInputsDataAttribute("FileLink")]
    public async Task GetNodesFromLink_WithFileLink_Throws(string fileLink)
    {
      var exception = await Assert.ThrowsAsync<ArgumentException>(() => Context.Client.GetNodesFromLinkAsync(new Uri(fileLink)));
      Assert.Equal("Uri must be a valid folder share starting with /folder/. Use GetNodeFromLink() for file share (Parameter 'uri')", exception.Message);
    }

    [Theory]
    [JsonInputsDataAttribute("ZipFileLink")]
    public async Task GetNodeFromLink_WithoutFileAttributes_Succeeds(string fileLink)
    {
      var node = await Context.Client.GetNodeFromLinkAsync(new Uri(fileLink));

      Assert.NotNull(node);
      Assert.Equal("SampleZipFile.zip", node.Name);
      Assert.Equal(AuthenticatedTestContext.Inputs.SampleZipFile.Size, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SampleZipFile.ModificationDate, node.ModificationDate);
      Assert.Null(node.CreationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SampleZipFile.Fingerprint, node.Fingerprint);
      Assert.Empty(node.FileAttributes);
    }

    [Theory]
    [JsonInputsDataAttribute(new object[] { null }, new string[] { "FolderLink" })]
    [JsonInputsDataAttribute(new object[] { "/file/SELECTED_FILE_NODE_ID" }, new string[] { "FolderLink" })]
    [JsonInputsDataAttribute(new object[] { "/folder/SELECTED_FOLDER_NODE_ID" }, new string[] { "FolderLink" })]
    public async Task GetNodesFromLink_Succeeds(string suffix, string folderLink)
    {
      var nodes = await Context.Client.GetNodesFromLinkAsync(new Uri(folderLink + suffix));

      Assert.Equal(4, nodes.Count());
      INode node;
      node = Assert.Single(nodes, x => x.Name == "SharedFile.jpg");
      Assert.Equal(NodeType.File, node.Type);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.Id, node.Id);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFolder.Id, node.ParentId);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.Size, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.ModificationDate, node.ModificationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.CreationDate, node.CreationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFile.Fingerprint, node.Fingerprint);
      Assert.Equal(2, node.FileAttributes.Length);

      node = Assert.Single(nodes, x => x.Name == "SharedFolder");
      Assert.Equal(NodeType.Root, node.Type);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFolder.Id, node.Id);
      Assert.Null(node.ParentId);
      Assert.Equal(0, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFolder.CreationDate, node.CreationDate);
      Assert.Null(node.ModificationDate);
      Assert.Null(node.Fingerprint);
      Assert.Empty(node.FileAttributes);

      node = Assert.Single(nodes, x => x.Name == "SharedSubFolder");
      Assert.Equal(NodeType.Directory, node.Type);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedSubFolder.Id, node.Id);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFolder.Id, node.ParentId);
      Assert.Equal(0, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedSubFolder.CreationDate, node.CreationDate);
      Assert.Null(node.ModificationDate);
      Assert.Null(node.Fingerprint);
      Assert.Empty(node.FileAttributes);

      node = Assert.Single(nodes, x => x.Name == "SharedFileUpSideDown.jpg");
      Assert.Equal(NodeType.File, node.Type);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFileUpSideDown.Id, node.Id);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedSubFolder.Id, node.ParentId);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFileUpSideDown.Size, node.Size);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFileUpSideDown.ModificationDate, node.ModificationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFileUpSideDown.CreationDate, node.CreationDate);
      Assert.Equal(AuthenticatedTestContext.Inputs.SharedFileUpSideDown.Fingerprint, node.Fingerprint);
      Assert.Equal(2, node.FileAttributes.Length);
    }

    [Fact]
    public void DeserializeNodes_SkipInvalidKeys_Succeeds()
    {
      var data = @"
      {
        'f': [
          {
            'h': 'kBEQkB6B',
            'p': 'kUMDWapK',
            'u': 'tQyS8DbSPXY',
            't': 0,
            'a': 'v03r4dTkEn24_4UMAshsntkEg2dm4HJxupEt-FkasIZfqwG9QbSS-TPpg-ftS0ps0wxa7UEKcCKxu0Dw55kcGR4bbLEcPJ9i8w3WBqxRWdnSyoDt7_pLBZMsSiY1oUjg',
            'k': 'tQyS8DbSPXY:bIUK8KCjsB3-cIAyjWTwxl-vqj_wbxyHvpxdnKPLDCk',
            's': 54161282,
            'ts': 1624367975
          },
          {
            'h': 'AR0VEIwJ',
            'p': '4NUFWaiQ',
            'u': 'tQyS8DbSPXY',
            't': 0,
            'a': 'xkoxdtzKjvB71ooZ7VrKyujxKxs_tDmIlqybvd-Rr-JM38OQ_1xcbD2F-qYgunW7x_1dgB8aFm-8xmfZ0GmefSvSfp-tC3XF2eDlOG6nZoA',
            'k': 'tQyS8DbSPXY:CAAZ9In47mdjTNVgtPoheuvFkFe6sP-bWdeCRVJClvOB5iXmFFIzV-GR7jASHrAnPOTAXXoSHQepGDqr_44Nvi5plYevduF7gvB8FHSUfhpPF2NvqAdFrv8R2SdyOLvX4f41J9CT7gSHS6sYL1l_JweYR7OL7R7GVle30THuW93D3G1FhIKNTyoXlJ9uBGcRZ_gowLT5jjjkgXfc7uRjos2mgumlVZHNY761mBKZaASPnJ12iTXaLLrgZEHcIL9csgOf_BA_C_b7VS6oqTYJha789Z0OrfXLKy9U0ctHQhP6gYp8BeKeqbJ7Of8gaIM6-zC2NfaezZCj8EaWFEp3PG-H',
            's': 23840386,
            'ts': 1624534319
          }
        ]
      }";

      var nodes = GetNodesResponse.Deserialize(data.Replace('\'', '"'), new byte[16]).Nodes;

      Assert.Equal(2, nodes.Length);
      Assert.NotNull(nodes[0].Name);
      Assert.NotNull(nodes[0].Key);
      Assert.NotNull(nodes[0].FullKey);
      Assert.Null(nodes[1].Name);
      Assert.Null(nodes[1].FullKey);
    }
  }
}
