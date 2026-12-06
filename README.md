# MegaApiClient

[![Build status](https://github.com/gpailler/MegaApiClient/actions/workflows/main.yml/badge.svg)](https://github.com/gpailler/MegaApiClient/actions/workflows/main.yml)
[![Nuget version](https://img.shields.io/nuget/v/MegaApiClient)](https://www.nuget.org/packages/MegaApiClient/)
[![Nuget downloads](https://img.shields.io/nuget/dt/MegaApiClient)](https://www.nuget.org/packages/MegaApiClient/)
[![License](https://img.shields.io/github/license/gpailler/MegaApiClient)](https://github.com/gpailler/MegaApiClient/blob/main/LICENSE)

MegaApiClient is a C# .NET library to access the [MEGA](https://mega.nz) cloud storage and file hosting service.

- Login with an account (two-factor authentication supported) or anonymously
- Browse, create, rename, move and delete files and folders
- Upload and download files, with progression and cancellation
- Read and download public file and folder links
- Asynchronous API (the synchronous methods of 1.x are available in the `CG.Web.MegaApiClient.Compatibility` namespace)
- Targets .NET Standard 2.0 and .NET 8

> [!NOTE]
> **MegaApiClient is in passive maintenance mode.**
> The library stays available on GitHub and NuGet and pull requests are welcome, but I do not actively fix issues or add features. [More details](https://github.com/gpailler/MegaApiClient/issues/242)

## Installation

```
dotnet add package MegaApiClient
```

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

The synchronous methods of 1.x (`Login`, `GetNodes`, `UploadFile`...) are still available with `using CG.Web.MegaApiClient.Compatibility;`.

## Documentation

- [Installation, samples and FAQ](https://gpailler.github.io/MegaApiClient/)
- [Migrating from 1.x](https://gpailler.github.io/MegaApiClient/articles/migration.html)
- [Release notes](https://github.com/gpailler/MegaApiClient/releases)

## Contributing

Pull requests are welcome. The solution builds with the .NET SDK (`dotnet build`), but most of the tests use a dedicated MEGA account and cannot run without its password.

## License

MegaApiClient is released under the [MIT license](LICENSE). It is not affiliated with MEGA.
