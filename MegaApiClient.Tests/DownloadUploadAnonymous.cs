using CG.Web.MegaApiClient.Tests.Context;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  [CollectionDefinition(nameof(DownloadUploadAnonymous))]
  public class DownloadUploadAnonymousTestsCollection : ICollectionFixture<AnonymousTestContext> { }

  [Collection(nameof(DownloadUploadAnonymous))]
  public class DownloadUploadAnonymous : DownloadUpload
  {
    public DownloadUploadAnonymous(AnonymousTestContext context, ITestOutputHelper testOutputHelper)
      : base(context, testOutputHelper)
    {
    }
  }
}
