namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Threading;
  using System.Threading.Tasks;
  using CG.Web.MegaApiClient.Compatibility;
  using Moq;
  using Xunit;

  public class ApiRequestRetryTests
  {
    [Fact]
    public void Request_SucceedsAfterRetry_ContinuesWithResponse()
    {
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .SetupSequence(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync("-3")              // Pre-login request: Mega asks to retry
        .ReturnsAsync("[{\"v\":1}]")     // Pre-login request: succeeds on the second attempt
        .ReturnsAsync("-9");             // Login request: unknown account

      var options = new Options(computeApiRequestRetryWaitDelay: NoDelay);
      var client = new MegaApiClient(options, webClientMock.Object);

      var exception = Assert.Throws<ApiException>(() => client.Login("username@example.com", "password"));

      Assert.Equal(ApiResultCode.ResourceNotExists, exception.ApiResultCode);
      webClientMock.Verify(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public void Request_HashcashAlwaysRequired_Throws()
    {
      // Easiest challenge: half of the tokens are valid
      var challenge = $"1:255:0:{Convert.ToBase64String(new byte[48])}";
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .Setup(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync($"[{(int)ApiResultCode.HashcashRequired}, \"{challenge}\"]");

      var client = new MegaApiClient(new Options(computeApiRequestRetryWaitDelay: NoDelay), webClientMock.Object);

      var exception = Assert.Throws<ApiException>(() => client.Login("username@example.com", "password"));

      Assert.Equal(ApiResultCode.HashcashRequired, exception.ApiResultCode);
      webClientMock.Verify(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsNotNull<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
      webClientMock.Verify(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
    }

    [Fact]
    public async Task Request_SentFromApiRequestFailedHandler_DoesNotDeadlock()
    {
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .SetupSequence(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync("-3")              // Pre-login request: Mega asks to retry
        .ReturnsAsync("-9")              // Request sent by the handler
        .ReturnsAsync("-9");             // Pre-login request: second attempt

      var client = new MegaApiClient(new Options(computeApiRequestRetryWaitDelay: NoDelay), webClientMock.Object);
      var handlerCalls = 0;
      ApiException handlerException = null;
      client.ApiRequestFailed += (_, _) =>
      {
        if (++handlerCalls == 1)
        {
          handlerException = Assert.Throws<ApiException>(() => client.GenerateAuthInfos("username@example.com", "password"));
        }
      };

      var login = Task.Run(() => Assert.Throws<ApiException>(() => client.Login("username@example.com", "password")), TestContext.Current.CancellationToken);
      var completed = await Task.WhenAny(login, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

      Assert.Same(login, completed);
      Assert.Equal(ApiResultCode.ResourceNotExists, handlerException.ApiResultCode);
      Assert.Equal(3, handlerCalls);
    }

    [Fact]
    public async Task Request_SentFromFlowOfCompletedRequest_IsSynchronized()
    {
      var pendingResponse = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
      var calls = 0;
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .Setup(x => x.PostRequestJsonAsync(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .Returns(() => Interlocked.Increment(ref calls) == 2 ? pendingResponse.Task : Task.FromResult("-9"));

      var client = new MegaApiClient(new Options(computeApiRequestRetryWaitDelay: NoDelay), webClientMock.Object);
      ExecutionContext handlerContext = null;
      client.ApiRequestFailed += (_, _) => handlerContext ??= ExecutionContext.Capture();

      // The handler keeps the flow of a request (as a task started from it would do)
      await Assert.ThrowsAsync<ApiException>(() => client.GenerateAuthInfosAsync("username@example.com", "password"));

      var runningRequest = client.GenerateAuthInfosAsync("username@example.com", "password");
      Task waitingRequest = null;
      ExecutionContext.Run(handlerContext, _ => waitingRequest = client.GenerateAuthInfosAsync("username@example.com", "password"), null);
      await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

      Assert.Equal(2, calls);

      pendingResponse.SetResult("-9");
      await Assert.ThrowsAsync<ApiException>(() => runningRequest);
      await Assert.ThrowsAsync<ApiException>(() => waitingRequest);
      Assert.Equal(3, calls);
    }

    private static bool NoDelay(int attempt, out TimeSpan delay)
    {
      delay = TimeSpan.Zero;
      return attempt <= 3;
    }
  }
}
