namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Collections.Generic;
  using System.IO;
  using System.Linq;
  using System.Threading;
  using System.Threading.Tasks;
  using Moq;
  using Xunit;

  public class UploadProgressTests
  {
    [Theory]
    [InlineData(300000)]
    [InlineData(65536)]
    public async Task Upload_ChunkRequestFails_RaisesApiRequestFailedOncePerAttempt(int dataSize)
    {
      var webClientMock = CreateWebClientMock();
      webClientMock
        .Setup(x => x.PostRequestRawAsync(It.IsAny<Uri>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
        .ThrowsAsync(new IOException());

      var client = await CreateClientAsync(webClientMock);
      var failures = new List<ApiRequestFailedEventArgs>();
      client.ApiRequestFailed += (_, e) => failures.Add(e);
      var progress = new List<double>();

      await Assert.ThrowsAsync<UploadException>(() => UploadAsync(client, dataSize, progress));

      Assert.Equal(new[] { 1, 2, 3 }, failures.Select(x => x.AttemptNum));
      Assert.All(failures, x => Assert.IsType<IOException>(x.Exception));
      Assert.DoesNotContain(100d, progress);
    }

    [Theory]
    [InlineData(300000)]
    [InlineData(65536)]
    [InlineData(4 * 65536)]
    public async Task Upload_NodeCreationFails_ReportsIncreasingProgressionWithoutCompletion(int dataSize)
    {
      var webClientMock = CreateWebClientMock("-9");
      webClientMock
        .Setup(x => x.PostRequestRawAsync(It.IsAny<Uri>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(Convert.ToBase64String(new byte[27]));

      var client = await CreateClientAsync(webClientMock);
      var progress = new List<double>();

      var exception = await Assert.ThrowsAsync<ApiException>(() => UploadAsync(client, dataSize, progress));

      Assert.Equal(ApiResultCode.ResourceNotExists, exception.ApiResultCode);
      Assert.Equal(progress.OrderBy(x => x), progress);
      Assert.DoesNotContain(100d, progress);
    }

    private static Mock<IWebClient> CreateWebClientMock(string nodeCreationResponse = null)
    {
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .Setup(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync((Uri _, string json, string _, CancellationToken _) =>
        {
          // Request of the upload url, then creation of the node
          return json.Contains("\"a\":\"u\"") ? "[{\"p\":\"https://example.com/upload\"}]" : nodeCreationResponse;
        });

      return webClientMock;
    }

    private static async Task<MegaApiClient> CreateClientAsync(Mock<IWebClient> webClientMock)
    {
      var client = new MegaApiClient(new Options(computeApiRequestRetryWaitDelay: NoDelay), webClientMock.Object);
      await client.LoginAsync(new MegaApiClient.LogonSessionToken("sessionId", new byte[16]));

      return client;
    }

    private static async Task UploadAsync(MegaApiClient client, int dataSize, List<double> progress)
    {
      var parent = new Mock<INode>();
      parent.As<INodeCrypto>().SetupGet(x => x.SharedKey).Returns((byte[])null);
      parent.SetupGet(x => x.Id).Returns("parent00");
      parent.SetupGet(x => x.Type).Returns(NodeType.Directory);

      using (var stream = new MemoryStream(new byte[dataSize]))
      {
        await client.UploadAsync(stream, "name", parent.Object, new SyncProgress<double>(progress.Add), DateTime.UtcNow, CancellationToken.None);
      }
    }

    private static bool NoDelay(int attempt, out TimeSpan delay)
    {
      delay = TimeSpan.Zero;
      return attempt <= 3;
    }
  }
}
