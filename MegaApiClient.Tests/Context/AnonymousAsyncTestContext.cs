using System;
using Xunit;

namespace CG.Web.MegaApiClient.Tests.Context
{
  public class AnonymousAsyncTestContext : AnonymousTestContext, IDisposable
  {
    public void Dispose()
    {
      ((MegaApiClientAsyncWrapper)Client).Dispose();
    }

    protected override IMegaApiClient CreateClient()
    {
      return new MegaApiClientAsyncWrapper(base.CreateClient());
    }
  }
}
