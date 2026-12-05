namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Threading.Tasks;

  public static class NodeExtensions
  {
    public static long GetFolderSize(this INode node, IMegaApiClient client)
    {
      var allNodes = client.GetNodes();
      return node.GetFolderSize(allNodes);
    }

    public static long GetFolderSize(this INode node, IEnumerable<INode> allNodes)
    {
      if (node.Type == NodeType.File)
      {
        throw new InvalidOperationException("node is not a Directory");
      }

      long folderSize = 0;
      var children = allNodes.Where(x => x.ParentId == node.Id);
      foreach (var childNode in children)
      {
        if (childNode.Type == NodeType.File)
        {
          folderSize += childNode.Size;
        }
        else if (childNode.Type == NodeType.Directory)
        {
          var size = childNode.GetFolderSize(allNodes);
          folderSize += size;
        }
      }

      return folderSize;
    }


    public static async Task<long> GetFolderSizeAsync(this INode node, IMegaApiClient client)
    {
      var allNodes = await client.GetNodesAsync().ConfigureAwait(false);
      return await node.GetFolderSizeAsync(allNodes).ConfigureAwait(false);
    }

    public static async Task<long> GetFolderSizeAsync(this INode node, IEnumerable<INode> allNodes)
    {
      if (node.Type == NodeType.File)
      {
        throw new InvalidOperationException("node is not a Directory");
      }

      long folderSize = 0;
      var children = allNodes.Where(x => x.ParentId == node.Id);
      foreach (var childNode in children)
      {
        if (childNode.Type == NodeType.File)
        {
          folderSize += childNode.Size;
        }
        else if (childNode.Type == NodeType.Directory)
        {
          var size = await childNode.GetFolderSizeAsync(allNodes).ConfigureAwait(false);
          folderSize += size;
        }
      }

      return folderSize;
    }

  }
}
