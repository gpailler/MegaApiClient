---
uid: samples
---

The samples use the asynchronous methods. Each of them has a synchronous counterpart (`Login`, `GetNodes`, `DownloadFile`...) with the same behavior, available with `using CG.Web.MegaApiClient.Compatibility;`.


### List all files / folders on your Mega account
```csharp
using CG.Web.MegaApiClient;

async Task Main()
{
  MegaApiClient client = new MegaApiClient();
  await client.LoginAsync("username@domain.com", "passw0rd");

  // GetNodesAsync retrieves all files/folders metadata from Mega
  // so this method can be time consuming
  IEnumerable<INode> nodes = await client.GetNodesAsync();

  INode parent = nodes.Single(n => n.Type == NodeType.Root);
  DisplayNodesRecursive(nodes, parent);

  await client.LogoutAsync();
}

void DisplayNodesRecursive(IEnumerable<INode> nodes, INode parent, int level = 0)
{
  IEnumerable<INode> children = nodes.Where(x => x.ParentId == parent.Id);
  foreach (INode child in children)
  {
    string infos = $"- {child.Name} - {child.Size} bytes - {child.CreationDate}";
    Console.WriteLine(infos.PadLeft(infos.Length + level, '\t'));
    if (child.Type == NodeType.Directory)
    {
      DisplayNodesRecursive(nodes, child, level + 1);
    }
  }
}
```


### Download file from a Mega link
```csharp
using CG.Web.MegaApiClient;

async Task Main()
{
  MegaApiClient client = new MegaApiClient();
  await client.LoginAnonymousAsync();

  Uri fileLink = new Uri("https://mega.nz/file/W0UAgJaK#XOYyTETrIy8daz3_dw3fdh6Hh8EFEdrnbyoop1r9R6g");
  INode node = await client.GetNodeFromLinkAsync(fileLink);

  Console.WriteLine($"Downloading {node.Name}");
  await client.DownloadFileAsync(fileLink, node.Name);

  await client.LogoutAsync();
}
```


### Download folder content from a Mega link
```csharp
using CG.Web.MegaApiClient;

async Task Main()
{
  MegaApiClient client = new MegaApiClient();
  await client.LoginAnonymousAsync();

  Uri folderLink = new Uri("https://mega.nz/folder/e4diDZ7T#iJnegBO_m6OXBQp27lHCrg");
  IEnumerable<INode> nodes = await client.GetNodesFromLinkAsync(folderLink);
  foreach (INode node in nodes.Where(x => x.Type == NodeType.File))
  {
    string parents = GetParents(node, nodes);
    Directory.CreateDirectory(parents);
    Console.WriteLine($"Downloading {parents}\\{node.Name}");
    await client.DownloadFileAsync(node, Path.Combine(parents, node.Name));
  }

  await client.LogoutAsync();
}

string GetParents(INode node, IEnumerable<INode> nodes)
{
    List<string> parents = new List<string>();
    while (node.ParentId != null)
    {
        INode parentNode = nodes.Single(x => x.Id == node.ParentId);
        parents.Insert(0, parentNode.Name);
        node = parentNode;
    }

    return string.Join('\\', parents);
}
```


### Upload a file to your Mega account and retrieve public download link
```csharp
using CG.Web.MegaApiClient;

async Task Main()
{
  MegaApiClient client = new MegaApiClient();
  await client.LoginAsync("username@domain.com", "passw0rd");

  IEnumerable<INode> nodes = await client.GetNodesAsync();

  INode root = nodes.Single(x => x.Type == NodeType.Root);
  INode myFolder = await client.CreateFolderAsync("Upload", root);

  INode myFile = await client.UploadFileAsync("MyFile.ext", myFolder);
  Uri downloadLink = await client.GetDownloadLinkAsync(myFile);
  Console.WriteLine(downloadLink);

  await client.LogoutAsync();
}
```


