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

    private static bool NoDelay(int attempt, out TimeSpan delay)
    {
      delay = TimeSpan.Zero;
      return attempt <= 3;
    }
  }
}
