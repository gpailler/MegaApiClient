---
uid: faq
---

### How can I download a file into a specific location?
You can use a stream with the <xref:CG.Web.MegaApiClient.MegaApiClient.DownloadAsync*> method to control the destination of your download
```csharp
var destination = @"SubFolder\MyFile.jpg";
using (var stream = await client.DownloadAsync(node))
{
  using (var fileStream = new FileStream(destination, FileMode.CreateNew))
  {
    await stream.CopyToAsync(fileStream);
  }
}
```


### How can I retrieve progression during download/upload?
You have several options:
- Use the `progress` parameter of methods like <xref:CG.Web.MegaApiClient.MegaApiClient.DownloadFileAsync*> / <xref:CG.Web.MegaApiClient.MegaApiClient.UploadAsync*>

```csharp
async Task Main()
{
  var client = new MegaApiClient();
  await client.LoginAnonymousAsync();

  Uri fileLink = new Uri("https://mega.nz/#!bkwkHC7D!AWJuto8_fhleAI2WG0RvACtKkL_s9tAtvBXXDUp2bQk");
  INode node = await client.GetNodeFromLinkAsync(fileLink);

  IProgress<double> progressHandler = new Progress<double>(x => Console.WriteLine("{0}%", x));
  await client.DownloadFileAsync(fileLink, node.Name, progressHandler);

  await client.LogoutAsync();
}
```


- Use the methods <xref:CG.Web.MegaApiClient.MegaApiClient.DownloadAsync*> / <xref:CG.Web.MegaApiClient.MegaApiClient.UploadAsync*> with a custom stream implementation to retrieve progression

```csharp
// Upload
using (var fileStream = new FileStream(filepath, FileMode.Open))
using (var progressionStream = new ProgressionStream(fileStream, x => Console.WriteLine("{0}%", x)))
{
  await client.UploadAsync(progressionStream, filename, parent);
}

// Download
using (var downloadStream = await client.DownloadAsync(node))
using (var progressionStream = new ProgressionStream(downloadStream, x => Console.WriteLine("{0}%", x)))
using (var fileStream = new FileStream(filePath, FileMode.Create))
{
  await progressionStream.CopyToAsync(fileStream);
}

public class ProgressionStream : Stream
{
  public delegate void ProgressionHandler(double progression);

  private Stream _sourceStream;
  private ProgressionHandler _progressionHandler;

  public ProgressionStream(Stream sourceStream, ProgressionHandler progressionHandler)
  {
    this._sourceStream = sourceStream;
    this._progressionHandler = progressionHandler;
  }

  public override int Read(byte[] array, int offset, int count)
  {
    this._progressionHandler(this.Position / (double)this.Length * 100);

    return this._sourceStream.Read(array, offset, count);
  }

  public override bool CanRead
  {
    get { return this._sourceStream.CanRead; }
  }

  public override bool CanSeek
  {
    get { return this._sourceStream.CanSeek; }
  }

  public override bool CanWrite
  {
    get { return this._sourceStream.CanWrite; }
  }

  public override long Length
  {
    get { return this._sourceStream.Length; }
  }

  public override long Position
  {
    get { return this._sourceStream.Position; }
    set { this._sourceStream.Position = value; }
  }

  public override void Flush()
  {
    this._sourceStream.Flush();
  }

  public override long Seek(long offset, SeekOrigin origin)
  {
    return this._sourceStream.Seek(offset, origin);
  }

  public override void SetLength(long value)
  {
    this._sourceStream.SetLength(value);
  }

  public override void Write(byte[] buffer, int offset, int count)
  {
    this._sourceStream.Write(buffer, offset, count);
  }
}
```


### How can I control download/upload speed?
You can use a custom Stream implementation with <xref:CG.Web.MegaApiClient.MegaApiClient.DownloadAsync*> / <xref:CG.Web.MegaApiClient.MegaApiClient.UploadAsync*> methods.
Take a look on [ThrottledStream](https://github.com/duplicati/duplicati/blob/master/Duplicati/Library/Utility/ThrottledStream.cs) implementation from Duplicati project.


### How can I customize MegaApiClient options (application key, buffers)?
When creating the MegaApiClient, you can pass a custom configuration class called <xref:CG.Web.MegaApiClient.Options>.


### Should I use the synchronous or the asynchronous methods?
<xref:CG.Web.MegaApiClient.MegaApiClient> only exposes asynchronous methods (for example <xref:CG.Web.MegaApiClient.MegaApiClient.GetNodesAsync*>): they do not block a thread during the network operations.

The synchronous methods of MegaApiClient 1.x (`Login`, `GetNodes`, `Download`...) are extension methods available with `using CG.Web.MegaApiClient.Compatibility;` (see <xref:CG.Web.MegaApiClient.Compatibility.MegaApiClientExtensions>).
They block the calling thread until the asynchronous ones complete, so the asynchronous methods should be preferred.


### How can I save a session to avoid a full login each time?
<xref:CG.Web.MegaApiClient.MegaApiClient.LoginAsync*> returns a <xref:CG.Web.MegaApiClient.MegaApiClient.LogonSessionToken> that can be serialized with System.Text.Json and reused later.
```csharp
// First run
MegaApiClient.LogonSessionToken token = await client.LoginAsync("username@domain.com", "passw0rd");
File.WriteAllText("session.json", JsonSerializer.Serialize(token));

// Next runs
var token = JsonSerializer.Deserialize<MegaApiClient.LogonSessionToken>(File.ReadAllText("session.json"));
await client.LoginAsync(token);
```
The token gives a full access to the account: store it as carefully as a password.

In an application published with native AOT or trimming, the token must be serialized with a source generated `JsonSerializerContext` declared by the application:
```csharp
[JsonSerializable(typeof(MegaApiClient.LogonSessionToken))]
internal partial class AppJsonContext : JsonSerializerContext
{
}

string json = JsonSerializer.Serialize(token, AppJsonContext.Default.LogonSessionToken);
```


### How can I use this library when I have a proxy with authentication?
You can add the following line to specify proxy credentials for the whole application.
```csharp
// .NET / .NET Core
HttpClient.DefaultProxy.Credentials = new NetworkCredential("Username", "Password");

// .NET Framework
WebRequest.DefaultWebProxy.Credentials = new NetworkCredential("Username", "Password");
```


### What is 509 error code / MEGA's 5GB download restriction?
Free accounts on Mega have a 5GB download restriction per day. If you want to download more than 5GB, you need a paid account.
