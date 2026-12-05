namespace CG.Web.MegaApiClient
{
  using System;
  using System.IO;
  using System.Threading;
  using System.Threading.Tasks;

  public interface IWebClient
  {
    int BufferSize { get; set; }

    Task<string> PostRequestJsonAsync(Uri url, string jsonData, string? hashcash, CancellationToken cancellationToken);

    Task<string> PostRequestRawAsync(Uri url, Stream dataStream, CancellationToken cancellationToken);

    Task<Stream> PostRequestRawAsStreamAsync(Uri url, Stream dataStream, CancellationToken cancellationToken);

    Task<Stream> GetRequestRawAsync(Uri url, CancellationToken cancellationToken);
  }
}
