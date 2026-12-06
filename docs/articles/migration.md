---
uid: migration
---

# Migrating from 1.x to 2.0

MegaApiClient 2.0 keeps the same features and the same method names as 1.x: most applications only need a new `using` directive to be recompiled.
This page lists what changed.


### Supported frameworks
The library now targets **.NET Standard 2.0** and **.NET 8**.

The .NET Framework 4.0 to 4.6.1 and .NET Standard 1.3 targets are removed. Applications that cannot move to .NET Framework 4.6.2 or later can stay on MegaApiClient 1.x.


### Newtonsoft.Json is replaced by System.Text.Json
The package does not depend on Newtonsoft.Json anymore.

The only visible impact is on the <xref:CG.Web.MegaApiClient.MegaApiClient.AuthInfos> and <xref:CG.Web.MegaApiClient.MegaApiClient.LogonSessionToken> objects that an application can save to reuse a session: they no longer carry Newtonsoft.Json attributes and are designed to be serialized with System.Text.Json.
```csharp
using System.Text.Json;

// Save the session
string json = JsonSerializer.Serialize(await client.LoginAsync("username@domain.com", "passw0rd"));

// Reuse the session
await client.LoginAsync(JsonSerializer.Deserialize<MegaApiClient.LogonSessionToken>(json));
```
The format of the JSON is unchanged: a session saved with 1.x and Newtonsoft.Json can still be read.


### Synchronous methods
The synchronous methods (`Login`, `GetNodes`, `Download`...) are not members of <xref:CG.Web.MegaApiClient.MegaApiClient> and <xref:CG.Web.MegaApiClient.IMegaApiClient> anymore.
They are extension methods (see <xref:CG.Web.MegaApiClient.Compatibility.MegaApiClientExtensions>) and the files using them need a new directive:
```csharp
using CG.Web.MegaApiClient.Compatibility;
```
They block the calling thread until their asynchronous counterpart completes, so the asynchronous methods should be preferred, particularly in applications with a user interface.

As a consequence:
- a custom implementation of <xref:CG.Web.MegaApiClient.IMegaApiClient> only contains the asynchronous methods
- the synchronous methods cannot be replaced in a mock of <xref:CG.Web.MegaApiClient.IMegaApiClient> anymore: the asynchronous methods must be set up instead
- `node.GetFolderSize(client)` needs the same directive


### Asynchronous methods
The `...Async` methods are now really asynchronous: no thread is blocked while a request, a download or an upload is running.

Two details may differ from 1.x:
- the <xref:CG.Web.MegaApiClient.MegaApiClient.ApiRequestFailed> event can be raised on a thread pool thread
- the streams returned by <xref:CG.Web.MegaApiClient.MegaApiClient.DownloadAsync*> support asynchronous reads (`ReadAsync`, `CopyToAsync`)


### Custom IWebClient
<xref:CG.Web.MegaApiClient.IWebClient> only contains asynchronous methods and each one receives a `CancellationToken`.
A custom implementation must be updated as follows:

| 1.x                                              | 2.0                                                                       |
|--------------------------------------------------|---------------------------------------------------------------------------|
| `string PostRequestJson(url, jsonData)`          | removed                                                                   |
| `string PostRequestJson(url, jsonData, hashcash)`| `Task<string> PostRequestJsonAsync(url, jsonData, hashcash, cancellationToken)` |
| `string PostRequestRaw(url, dataStream)`         | `Task<string> PostRequestRawAsync(url, dataStream, cancellationToken)`    |
| `Stream PostRequestRawAsStream(url, dataStream)` | `Task<Stream> PostRequestRawAsStreamAsync(url, dataStream, cancellationToken)` |
| `Stream GetRequestRaw(url)`                      | `Task<Stream> GetRequestRawAsync(url, cancellationToken)`                 |

The default <xref:CG.Web.MegaApiClient.WebClient> always relies on `HttpClient`.


### Nullable reference types
The library is annotated for nullable reference types. A project with `<Nullable>enable</Nullable>` may report new warnings, for example on <xref:CG.Web.MegaApiClient.INode.Name> or <xref:CG.Web.MegaApiClient.INode.ParentId> which can be `null`.


### Removed types
The following public types were implementation details and are removed:
- `BigInteger` (in the global namespace): use `System.Numerics.BigInteger`
- `Medo.Security.Cryptography.Pbkdf2`: use `System.Security.Cryptography.Rfc2898DeriveBytes`
