namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Text.RegularExpressions;
  using System.Threading.Tasks;
  using CG.Web.MegaApiClient.Cryptography;
  using CG.Web.MegaApiClient.Serialization;

  public partial class MegaApiClient
  {
    private static readonly Uri s_baseUri = new Uri("https://mega.nz");
    private Node? _trashNode;

    /// <summary>
    /// Retrieve all filesystem nodes
    /// </summary>
    /// <returns>Flat representation of all the filesystem nodes</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    public async Task<IEnumerable<INode>> GetNodesAsync()
    {
      EnsureLoggedIn();

      var response = await GetNodesWithShareKeysAsync().ConfigureAwait(false);

      var nodes = response.Nodes;
      if (_trashNode == null)
      {
        _trashNode = nodes.First(n => n.Type == NodeType.Trash);
      }

      return nodes.Distinct().OfType<INode>();
    }

    /// <summary>
    /// Retrieve children nodes of a parent node
    /// </summary>
    /// <returns>Flat representation of children nodes</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">Parent node is null</exception>
    public async Task<IEnumerable<INode>> GetNodesAsync(INode parent)
    {
      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.Where(n => n.ParentId == parent.Id);
    }

    /// <summary>
    /// Delete a node from the filesytem
    /// </summary>
    /// <remarks>
    /// You can only delete <see cref="NodeType.Directory" /> or <see cref="NodeType.File" /> node
    /// </remarks>
    /// <param name="node">Node to delete</param>
    /// <param name="moveToTrash">Moved to trash if true, Permanently deleted if false</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not a directory or a file</exception>
    public async Task DeleteAsync(INode node, bool moveToTrash = true)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      EnsureLoggedIn();

      if (moveToTrash)
      {
        if (_trashNode == null)
        {
          // The trash is known once the nodes have been retrieved
          await GetNodesAsync().ConfigureAwait(false);
        }

        await MoveAsync(node, _trashNode!).ConfigureAwait(false);
      }
      else
      {
        await RequestAsync(new DeleteRequest(node)).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Create a folder on the filesytem
    /// </summary>
    /// <param name="name">Folder name</param>
    /// <param name="parent">Parent node to attach created folder</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">name or parent is null</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types are allowed expect <see cref="NodeType.File" />)</exception>
    public async Task<INode> CreateFolderAsync(string name, INode parent)
    {
      if (string.IsNullOrEmpty(name))
      {
        throw new ArgumentNullException("name");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (parent.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid parent node");
      }

      EnsureLoggedIn();

      var key = Crypto.CreateAesKey();
      var attributes = Crypto.EncryptAttributes(new Attributes(name), key);
      var encryptedKey = Crypto.EncryptAes(key, _masterKey!);

      var request = CreateNodeRequest.CreateFolderNodeRequest(parent, attributes.ToBase64(), encryptedKey.ToBase64(), key);
      var response = GetNodesResponse.Deserialize(await RequestAsync(request).ConfigureAwait(false), _masterKey!);
      return response.Nodes[0];
    }

    /// <summary>
    /// Retrieve an url to download specified node
    /// </summary>
    /// <param name="node">Node to retrieve the download link (only <see cref="NodeType.File" /> or <see cref="NodeType.Directory" /> can be downloaded)</param>
    /// <returns>Download link to retrieve the node with associated key</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> or <see cref="NodeType.Directory" /> can be downloaded)</exception>
    public async Task<Uri> GetDownloadLinkAsync(INode node)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.File && node.Type != NodeType.Directory)
      {
        throw new ArgumentException("Invalid node");
      }

      EnsureLoggedIn();

      byte[]? shareKey = null;
      if (node.Type == NodeType.Directory)
      {
        // Request an export share on the node or we will receive an AccessDenied
        shareKey = await ShareNodeAsync(node).ConfigureAwait(false) ?? throw new InvalidOperationException("The share key of the node is not available");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      var request = new GetDownloadLinkRequest(node);
      var response = await RequestAsync<string>(request).ConfigureAwait(false);

      return new Uri(s_baseUri, string.Format(
          "/{0}/{1}#{2}",
          node.Type == NodeType.Directory ? "folder" : "file",
          response,
          (shareKey ?? nodeCrypto.FullKey)!.ToBase64()));
    }

    /// <summary>
    /// Retrieve public properties of a file from a specified Uri
    /// </summary>
    /// <param name="uri">Uri to retrive properties</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    public async Task<INode> GetNodeFromLinkAsync(Uri uri)
    {
      if (uri == null)
      {
        throw new ArgumentNullException(nameof(uri));
      }

      if (uri.AbsolutePath.StartsWith("/file/") == false)
      {
        throw new ArgumentException("Uri must be a valid file share starting with /file/. Use GetNodesFromLink() for folder share", nameof(uri));
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var id, out var iv, out var metaMac, out var key);

      // Retrieve attributes
      var downloadRequest = new DownloadUrlRequestFromId(id);
      var downloadResponse = await RequestAsync<DownloadUrlResponse>(downloadRequest).ConfigureAwait(false);

      return new PublicNode(new Node(id, downloadResponse, key, iv, metaMac), null);
    }

    /// <summary>
    /// Retrieve list of nodes from a specified Uri
    /// </summary>
    /// <param name="uri">Uri</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    public async Task<IEnumerable<INode>> GetNodesFromLinkAsync(Uri uri)
    {
      if (uri == null)
      {
        throw new ArgumentNullException(nameof(uri));
      }

      if (uri.AbsolutePath.StartsWith("/folder/") == false)
      {
        throw new ArgumentException("Uri must be a valid folder share starting with /folder/. Use GetNodeFromLink() for file share", nameof(uri));
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var shareId, out _, out _, out var key);

      // Retrieve attributes
      var getNodesRequest = new GetNodesRequest(shareId);
      var json = await RequestAsync(getNodesRequest).ConfigureAwait(false);
      var getNodesResponse = GetNodesResponse.Deserialize(json, key, folderLink: true);

      return getNodesResponse.Nodes.Select(x => new PublicNode(x, shareId)).OfType<INode>();
    }

    /// <summary>
    /// Change node parent
    /// </summary>
    /// <param name="sourceNode">Node to move</param>
    /// <param name="destinationParentNode">New parent</param>
    /// <returns>Moved node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or destinationParentNode is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.Directory" /> and <see cref="NodeType.File" /> are supported)</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> MoveAsync(INode sourceNode, INode destinationParentNode)
    {
      var node = sourceNode;
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (destinationParentNode == null)
      {
        throw new ArgumentNullException("destinationParentNode");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      if (destinationParentNode.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid destination parent node");
      }

      EnsureLoggedIn();

      await RequestAsync(new MoveRequest(node, destinationParentNode)).ConfigureAwait(false);
      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.First(n => n.Equals(node));
    }

    /// <summary>
    /// Change node name
    /// </summary>
    /// <param name="sourceNode">Node to rename</param>
    /// <param name="newName">New name</param>
    /// <returns>Renamed node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or newName is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.Directory" /> and <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> RenameAsync(INode sourceNode, string newName)
    {
      var node = sourceNode;
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      if (string.IsNullOrEmpty(newName))
      {
        throw new ArgumentNullException("newName");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      if (node is PublicNode)
      {
        // The nodes of a folder link are read-only
        throw new ApiException(ApiResultCode.AccessDenied);
      }

      if (!(node is Node { Attributes: not null } decryptedNode) || nodeCrypto.Key == null)
      {
        throw new ArgumentException("node cannot be renamed (its key is not available)");
      }

      EnsureLoggedIn();

      var encryptedAttributes = Crypto.EncryptAttributes(new Attributes(newName, decryptedNode.Attributes), nodeCrypto.Key);
      await RequestAsync(new RenameRequest(node, encryptedAttributes.ToBase64())).ConfigureAwait(false);
      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.First(n => n.Equals(node));
    }

    private static void GetPartsFromUri(Uri uri, out string id, out byte[]? iv, out byte[]? metaMac, out byte[] key)
    {
      if (!TryGetPartsFromUri(uri, out var uriId, out var decryptedKey, out var isFolder)
          && !TryGetPartsFromLegacyUri(uri, out uriId, out decryptedKey, out isFolder))
      {
        throw new ArgumentException(string.Format("Invalid uri. Unable to extract Id and Key from the uri {0}", uri));
      }

      id = uriId!;
      if (isFolder)
      {
        iv = null;
        metaMac = null;
        key = decryptedKey!;
      }
      else
      {
        Crypto.GetPartsFromDecryptedKey(decryptedKey!, out iv, out metaMac, out key);
      }
    }

    private static bool TryGetPartsFromUri(Uri uri, out string? id, out byte[]? decryptedKey, out bool isFolder)
    {
      var uriRegex = new Regex(@"/(?<type>(file|folder))/(?<id>[^#]+)#(?<key>[^$/]+)");
      var match = uriRegex.Match(uri.PathAndQuery + uri.Fragment);
      if (match.Success)
      {
        id = match.Groups["id"].Value;
        decryptedKey = match.Groups["key"].Value.FromBase64();
        isFolder = match.Groups["type"].Value == "folder";
        return true;
      }
      else
      {
        id = null;
        decryptedKey = null;
        isFolder = default;
        return false;
      }
    }

    private static bool TryGetPartsFromLegacyUri(Uri uri, out string? id, out byte[]? decryptedKey, out bool isFolder)
    {
      var uriRegex = new Regex(@"#(?<type>F?)!(?<id>[^!]+)!(?<key>[^$!\?]+)");
      var match = uriRegex.Match(uri.Fragment);
      if (match.Success)
      {
        id = match.Groups["id"].Value;
        decryptedKey = match.Groups["key"].Value.FromBase64();
        isFolder = match.Groups["type"].Value == "F";
        return true;
      }
      else
      {
        id = null;
        decryptedKey = null;
        isFolder = default;
        return false;
      }
    }
  }
}
