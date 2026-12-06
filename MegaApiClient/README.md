# MegaApiClient

MegaApiClient is a C# .NET library to access the [MEGA](https://mega.nz) cloud storage and file hosting service.

- Login with an account (two-factor authentication supported) or anonymously
- Browse, create, rename, move and delete files and folders
- Upload and download files, with progression and cancellation
- Read and download public file and folder links
- Asynchronous API (the synchronous methods of 1.x are available in the `CG.Web.MegaApiClient.Compatibility` namespace)
- Targets .NET Standard 2.0 and .NET 8

## Getting started

```csharp
using CG.Web.MegaApiClient;

var client = new MegaApiClient();
await client.LoginAsync("username@domain.com", "passw0rd");

IEnumerable<INode> nodes = await client.GetNodesAsync();
INode root = nodes.Single(x => x.Type == NodeType.Root);

INode folder = await client.CreateFolderAsync("Upload", root);
INode file = await client.UploadFileAsync("MyFile.ext", folder);
Uri link = await client.GetDownloadLinkAsync(file);

await client.LogoutAsync();
```

## Documentation

- [Installation, samples and FAQ](https://gpailler.github.io/MegaApiClient/)
- [Migrating from 1.x](https://gpailler.github.io/MegaApiClient/articles/migration.html)
- [Release notes](https://github.com/gpailler/MegaApiClient/releases)

MegaApiClient is not affiliated with MEGA. The source is available on [GitHub](https://github.com/gpailler/MegaApiClient) under the MIT license.
