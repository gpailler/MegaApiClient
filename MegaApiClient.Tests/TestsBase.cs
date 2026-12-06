using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CG.Web.MegaApiClient.Compatibility;
using CG.Web.MegaApiClient.Tests.Context;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  using ITestContext = Context.ITestContext;
  public abstract class TestsBase : IDisposable
  {
    protected readonly ITestContext Context;

    protected TestsBase(ITestContext context, ITestOutputHelper testOutputHelper)
    {
      Context = context;
      Context.SetLogger(testOutputHelper);

      if (Context.Client.IsLoggedIn)
      {
        SanitizeStorage();
      }
    }

    public virtual void Dispose()
    {
      Context.ClearLogger();
    }

    protected async Task<INode> GetNodeAsync(NodeType nodeType)
    {
      var node = (await Context.Client.GetNodesAsync()).SingleOrDefault(x => x.Type == nodeType);
      Assert.NotNull(node);

      return node;
    }

    protected async Task<INode> GetNodeAsync(string nodeId)
    {
      var node = (await Context.Client.GetNodesAsync()).Single(x => x.Id == nodeId);
      Assert.NotNull(node);

      return node;
    }

    protected Task<INode> CreateFolderNodeAsync(INode parentNode, string name = "NodeName")
    {
      return Context.Client.CreateFolderAsync(name, parentNode);
    }

    protected void SanitizeStorage(IEnumerable<string> protectedNodes = null)
    {
      IEnumerable<INode> nodes = Context.Client.GetNodes().ToArray();

      var nodesToRemove = nodes.Where(x => IsProtectedNode(protectedNodes ?? Context.ProtectedNodes, x) == false).ToArray();
      if (nodesToRemove.Length == 0)
      {
        // Storage is already clean, no need to retrieve the nodes again
        Assert.Equal((protectedNodes ?? Context.ProtectedNodes).Count(), nodes.Count());
        return;
      }

      foreach (var node in nodesToRemove)
      {
        try
        {
          Context.Client.Delete(node, false);
        }
        catch (ApiException ex)
        {
          // Don't throw if node is already removed
          if (ex.ApiResultCode != ApiResultCode.AccessDenied)
          {
            throw;
          }
        }
      }

      Assert.Equal((protectedNodes ?? Context.ProtectedNodes).Count(), Context.Client.GetNodes().Count());
    }

    private static bool IsProtectedNode(IEnumerable<string> protectedNodes, INode node)
    {
      return node.Type == NodeType.Inbox
        || node.Type == NodeType.Root
        || node.Type == NodeType.Trash
        || protectedNodes.Any(x => x == node.Id);
    }
  }
}
