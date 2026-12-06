using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CG.Web.MegaApiClient.Tests.Context;
using Moq;
using xRetry.v3;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  [Collection(nameof(AuthenticatedTestContext))]
  public class DownloadUploadAuthenticated : DownloadUpload
  {
    private readonly long _savedReportProgressChunkSize;

    public DownloadUploadAuthenticated(AuthenticatedTestContext context, ITestOutputHelper testOutputHelper)
      : base(context, testOutputHelper)
    {
      _savedReportProgressChunkSize = Context.Options.ReportProgressChunkSize;
    }

    public override void Dispose()
    {
      Context.Options.ReportProgressChunkSize = _savedReportProgressChunkSize;
      base.Dispose();
    }

    private static int Timeout => (int)(AuthenticatedTestContext.WebTimeout * 0.9);

    [Fact]
    public async Task DownloadNode_ToStream_Succeeds()
    {
      var node = await GetNodeAsync((string)AuthenticatedTestContext.Inputs.SharedFile.Id);

      using Stream stream = await Context.Client.DownloadAsync(node);
      using Stream expectedStream = new FileStream(GetAbsoluteFilePath("Data/SampleFile.jpg"), FileMode.Open, FileAccess.Read);
      AreStreamsEquivalent(stream, expectedStream);
    }

    [Theory, MemberData(nameof(GetDownloadLinkInvalidParameter))]
    public async Task GetDownloadLink_InvalidNode_Throws(NodeType? nodeType, Type expectedExceptionType, string expectedMessage)
    {
      var node = nodeType == null ? null : Mock.Of<INode>(x => x.Type == nodeType.Value);
      var exception = await Assert.ThrowsAsync(expectedExceptionType, () => Context.Client.GetDownloadLinkAsync(node));
      if (expectedExceptionType == typeof(ArgumentException))
      {
        Assert.Equal(expectedMessage, exception.Message);
      }
    }

    public static IEnumerable<object[]> GetDownloadLinkInvalidParameter
    {
      get
      {
        yield return new object[] { null, typeof(ArgumentNullException), null };
        yield return new object[] { NodeType.Inbox, typeof(ArgumentException), "Invalid node" };
        yield return new object[] { NodeType.Root, typeof(ArgumentException), "Invalid node" };
        yield return new object[] { NodeType.Trash, typeof(ArgumentException), "Invalid node" };
        yield return new object[] { NodeType.File, typeof(ArgumentException), "node must implement INodeCrypto" };
      }
    }

    [Fact]
    public async Task UploadStream_DownloadLink_Succeeds()
    {
      var data = new byte[123];
      Random.NextBytes(data);

      var parent = await GetNodeAsync(NodeType.Root);

      using Stream stream = new MemoryStream(data);
      var node = await Context.Client.UploadAsync(stream, "test", parent);

      var uri = await Context.Client.GetDownloadLinkAsync(node);

      stream.Position = 0;
      AreStreamsEquivalent(await Context.Client.DownloadAsync(uri), stream);
    }

    [Theory]
    [JsonInputsData("SharedFile.Id", "FileLink")]
    [JsonInputsData("SharedFolder.Id", "FolderLink")]
    public async Task GetDownloadLink_ExistingLinks_Succeeds(string id, string expectedLink)
    {
      var node = await GetNodeAsync(id);

      var link = await Context.Client.GetDownloadLinkAsync(node);
      Assert.Equal(expectedLink, link.AbsoluteUri);
    }

    [Fact]
    public async Task GetDownloadLink_FolderNewLink_Succeeds()
    {
      // Create folders structure with subdirectories and file to ensure
      // all children can be decrypted with the link
      var rootNode = await GetNodeAsync(NodeType.Root);
      var folderNode = await CreateFolderNodeAsync(rootNode, "Test");
      var subFolderNode = await CreateFolderNodeAsync(folderNode, "AA");
      var subFolderNode2 = await CreateFolderNodeAsync(folderNode, "BB");
      var subSubFolderNode = await CreateFolderNodeAsync(subFolderNode, "subAA");
      var subSubFileNode = await Context.Client.UploadFileAsync(GetAbsoluteFilePath("Data/SampleFile.jpg"), subSubFolderNode);

      var link = await Context.Client.GetDownloadLinkAsync(folderNode);

      Assert.NotNull(((INodeCrypto)await GetNodeAsync(folderNode.Id)).SharedKey);
      var linkNodes = (await Context.Client.GetNodesFromLinkAsync(link)).ToArray();
      foreach (var node in new[] { folderNode, subFolderNode, subFolderNode2, subSubFolderNode, subSubFileNode })
      {
        Assert.Contains(linkNodes, x => x.Id == node.Id && x.Name == node.Name);
      }
    }

    [Theory]
    [InlineData(FileAttributeType.Thumbnail, "Data/SampleFile_thumbnail.jpg")]
    [InlineData(FileAttributeType.Preview, "Data/SampleFile_preview.jpg")]
    public async Task DownloadFileAttribute_ToStream_Succeeds(FileAttributeType fileAttributeType, string expectedFileContent)
    {
      var node = await GetNodeAsync((string)AuthenticatedTestContext.Inputs.SharedFile.Id);

      using Stream stream = await Context.Client.DownloadFileAttributeAsync(node, fileAttributeType);
      using Stream expectedStream = new FileStream(GetAbsoluteFilePath(expectedFileContent), FileMode.Open, FileAccess.Read);
      AreStreamsEquivalent(stream, expectedStream);
    }

    [Theory]
    [InlineData(null, 8)]
    [InlineData(1024L * 64L, 8)]
    [InlineData(100000L, 4)]
    [InlineData(200000L, 2)]
    public async Task DownloadFileAsync_FromNode_Succeeds(long? reportProgressChunkSize, long expectedResult)
    {
      // Arrange
      Context.Options.ReportProgressChunkSize = reportProgressChunkSize.GetValueOrDefault(Context.Options.ReportProgressChunkSize);
      var node = await GetNodeAsync((string)AuthenticatedTestContext.Inputs.SharedFile.Id);

      var eventTester = new EventTester<double>();
      IProgress<double> progress = new SyncProgress<double>(eventTester.OnRaised);

      var outputFile = GetTempFileName();

      // Act
      await Context.Client.DownloadFileAsync(node, outputFile, progress).WaitAsync(TimeSpan.FromMilliseconds(Timeout), Xunit.TestContext.Current.CancellationToken);

      // Assert
      AreFileEquivalent(GetAbsoluteFilePath("Data/SampleFile.jpg"), outputFile);

      Assert.Equal(expectedResult, eventTester.Calls);
    }

    [Fact]
    public async Task DownloadFileAsync_FromLink_Succeeds()
    {
      // Arrange
      const string ExpectedResultFile = "Data/SampleFile.jpg";

      var eventTester = new EventTester<double>();
      IProgress<double> progress = new SyncProgress<double>(eventTester.OnRaised);

      var outputFile = GetTempFileName();

      // Act
      await Context.Client.DownloadFileAsync(new Uri((string)AuthenticatedTestContext.Inputs.FileLink), outputFile, progress).WaitAsync(TimeSpan.FromMilliseconds(Timeout), Xunit.TestContext.Current.CancellationToken);

      // Assert
      Assert.Equal(8, eventTester.Calls);
      AreFileEquivalent(GetAbsoluteFilePath(ExpectedResultFile), outputFile);
    }

    [Theory]
    [InlineData(123456, 2)]
    public async Task UploadStreamAsync_DownloadLink_Succeeds(int dataSize, int expectedProgressionCalls)
    {
      //Arrange
      var data = new byte[dataSize];
      Random.NextBytes(data);

      var parent = await GetNodeAsync(NodeType.Root);

      using Stream stream = new MemoryStream(data);
      double previousProgression = 0;
      var eventTester = new EventTester<double>();
      IProgress<double> progress = new SyncProgress<double>(x =>
      {
        if (previousProgression > x)
        {
          // Reset eventTester (because upload was restarted)
          eventTester.Reset();
        }

        previousProgression = x;
        eventTester.OnRaised(x);
      });

      // Act
      var uploadedNode = await Context.Client.UploadAsync(stream, "test", parent, progress).WaitAsync(TimeSpan.FromMilliseconds(Timeout), Xunit.TestContext.Current.CancellationToken);

      // Assert
      Assert.NotNull(uploadedNode);
      Assert.Equal(expectedProgressionCalls, eventTester.Calls);

      var uri = await Context.Client.GetDownloadLinkAsync(uploadedNode);
      stream.Position = 0;
      AreStreamsEquivalent(await Context.Client.DownloadAsync(uri), stream);
    }

    [RetryFact]
    public async Task AsyncMethods_WithoutProgression_Succeeds()
    {
      var root = await GetNodeAsync(NodeType.Root);
      var node = await GetNodeAsync((string)AuthenticatedTestContext.Inputs.SharedFile.Id);
      var uri = new Uri((string)AuthenticatedTestContext.Inputs.FileLink);
      var sampleFilePath = GetAbsoluteFilePath("Data/SampleFile.jpg");
      var timeout = TimeSpan.FromMilliseconds(Timeout);
      var cancellationToken = Xunit.TestContext.Current.CancellationToken;

      using (await Context.Client.DownloadAsync(node).WaitAsync(timeout, cancellationToken))
      {
      }

      using (await Context.Client.DownloadAsync(uri).WaitAsync(timeout, cancellationToken))
      {
      }

      await Context.Client.DownloadFileAsync(node, GetTempFileName()).WaitAsync(timeout, cancellationToken);

      await Context.Client.DownloadFileAsync(uri, GetTempFileName()).WaitAsync(timeout, cancellationToken);

      using (var sampleFileStream = new FileStream(sampleFilePath, FileMode.Open, FileAccess.Read))
      {
        await Context.Client.UploadAsync(sampleFileStream, Guid.NewGuid().ToString("N"), root).WaitAsync(timeout, cancellationToken);
      }

      await Context.Client.UploadFileAsync(sampleFilePath, root).WaitAsync(timeout, cancellationToken);
    }
  }
}
