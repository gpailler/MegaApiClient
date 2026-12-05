namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using Moq;
  using Xunit;

  public class ApiRequestRetryTests
  {
    [Fact]
    public void Request_SucceedsAfterRetry_ContinuesWithResponse()
    {
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .SetupSequence(x => x.PostRequestJson(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>()))
        .Returns("-3")              // Pre-login request: Mega asks to retry
        .Returns("[{\"v\":1}]")     // Pre-login request: succeeds on the second attempt
        .Returns("-9");             // Login request: unknown account

      var options = new Options(computeApiRequestRetryWaitDelay: NoDelay);
      var client = new MegaApiClient(options, webClientMock.Object);

      var exception = Assert.Throws<ApiException>(() => client.Login("username@example.com", "password"));

      Assert.Equal(ApiResultCode.ResourceNotExists, exception.ApiResultCode);
      webClientMock.Verify(x => x.PostRequestJson(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(3));
    }

    [Fact]
    public void Request_HashcashAlwaysRequired_Throws()
    {
      // Easiest challenge: half of the tokens are valid
      var challenge = $"1:255:0:{Convert.ToBase64String(new byte[48])}";
      var webClientMock = new Mock<IWebClient>();
      webClientMock
        .Setup(x => x.PostRequestJson(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>()))
        .Returns($"[{(int)ApiResultCode.HashcashRequired}, \"{challenge}\"]");

      var client = new MegaApiClient(new Options(computeApiRequestRetryWaitDelay: NoDelay), webClientMock.Object);

      var exception = Assert.Throws<ApiException>(() => client.Login("username@example.com", "password"));

      Assert.Equal(ApiResultCode.HashcashRequired, exception.ApiResultCode);
      webClientMock.Verify(x => x.PostRequestJson(It.IsAny<Uri>(), It.IsAny<string>(), It.IsNotNull<string>()), Times.Exactly(3));
      webClientMock.Verify(x => x.PostRequestJson(It.IsAny<Uri>(), It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(4));
    }

    private static bool NoDelay(int attempt, out TimeSpan delay)
    {
      delay = TimeSpan.Zero;
      return attempt <= 3;
    }
  }
}
