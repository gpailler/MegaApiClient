using CG.Web.MegaApiClient.Tests.Context;
using System.Threading.Tasks;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  [CollectionDefinition(nameof(NodeOperationsAnonymous))]
  public class NodeOperationsAnonymousTestsCollection : ICollectionFixture<AnonymousTestContext> { }

  [Collection(nameof(NodeOperationsAnonymous))]
  public class NodeOperationsAnonymous : NodeOperations
  {
    public NodeOperationsAnonymous(AnonymousTestContext context, ITestOutputHelper testOutputHelper)
      : base(context, testOutputHelper)
    {
    }

    [Fact]
    public async Task GetAccountInformation_AnonymousUser_Succeeds()
    {
      var accountInformation = await Context.Client.GetAccountInformationAsync();

      Assert.NotNull(accountInformation);
      Assert.Equal(AuthenticatedTestContext.Inputs.TotalQuota, accountInformation.TotalQuota);
      Assert.Equal(0, accountInformation.UsedQuota);
    }
  }
}
