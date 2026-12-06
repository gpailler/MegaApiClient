namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.IO;
  using System.Threading;
  using System.Threading.Tasks;
  using Moq;
  using Xunit;

  public class DownloadStreamTests
  {
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Download_DisposeStream_ClosesHttpStream(bool withProgress, bool withCancellationToken)
    {
      var httpStream = new DisposableStream();
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .Setup(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync("[{\"s\":16,\"at\":\"\",\"g\":\"https://example.com/download\"}]");
      webClientMock
        .Setup(x => x.GetRequestRawAsync(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(httpStream);

      var client = new MegaApiClient(webClientMock.Object);
      await client.LoginAsync(new MegaApiClient.LogonSessionToken("sessionId", new byte[16]));
      var uri = new Uri($"https://mega.nz/file/handle00#{Convert.ToBase64String(new byte[32]).TrimEnd('=')}");

      var stream = await client.DownloadAsync(
        uri,
        withProgress ? new Progress<double>() : null,
        withCancellationToken ? CancellationToken.None : null);
      Assert.False(httpStream.Disposed);

      stream.Dispose();

      Assert.True(httpStream.Disposed);
    }

    [Fact]
    public async Task DownloadFileAttribute_NodeWithoutFileAttributes_ReturnsNull()
    {
      var client = new MegaApiClient(new Mock<IWebClient>().Object);
      await client.LoginAsync(new MegaApiClient.LogonSessionToken("sessionId", new byte[16]));

      // Node which could not be decrypted
      var node = new Mock<INode>();
      node.As<INodeCrypto>();
      node.SetupGet(x => x.Type).Returns(NodeType.File);
      node.SetupGet(x => x.FileAttributes).Returns((IFileAttribute[])null);

      Assert.Null(await client.DownloadFileAttributeAsync(node.Object, FileAttributeType.Thumbnail));
    }

    [Fact]
    public async Task Rename_NodeWithoutKey_Throws()
    {
      var client = new MegaApiClient(new Mock<IWebClient>().Object);
      await client.LoginAsync(new MegaApiClient.LogonSessionToken("sessionId", new byte[16]));

      var node = new Mock<INode>();
      node.As<INodeCrypto>();
      node.SetupGet(x => x.Type).Returns(NodeType.File);

      await Assert.ThrowsAsync<ArgumentException>(() => client.RenameAsync(node.Object, "name"));
    }

    private class DisposableStream : MemoryStream
    {
      public bool Disposed { get; private set; }

      protected override void Dispose(bool disposing)
      {
        base.Dispose(disposing);
        Disposed = true;
      }
    }
  }
}
