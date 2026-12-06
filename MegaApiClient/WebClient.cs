namespace CG.Web.MegaApiClient
{
  using System;
  using System.IO;
  using System.Net;
  using System.Reflection;
  using System.Text;
  using System.Threading;
  using System.Threading.Tasks;
  using System.Security.Authentication;
  using System.Net.Http;
  using System.Net.Http.Headers;

  public class WebClient : IWebClient
  {
    private const int DefaultResponseTimeout = Timeout.Infinite;

    private static readonly HttpClient s_sharedHttpClient = CreateHttpClient(DefaultResponseTimeout, GenerateUserAgent());

    private readonly HttpClient _httpClient;

    public WebClient(int responseTimeout = DefaultResponseTimeout, ProductInfoHeaderValue? userAgent = null)
    {
      if (responseTimeout == DefaultResponseTimeout && userAgent == null)
      {
        _httpClient = s_sharedHttpClient;
      }
      else
      {
        _httpClient = CreateHttpClient(responseTimeout, userAgent ?? GenerateUserAgent());
      }
    }

    public int BufferSize { get; set; } = Options.DefaultBufferSize;

    public async Task<string> PostRequestJsonAsync(Uri url, string jsonData, string? hashcash, CancellationToken cancellationToken)
    {
      using (var jsonStream = new MemoryStream(jsonData.ToBytes()))
      {
        using (var responseStream = await PostRequestAsync(url, jsonStream, "application/json", hashcash, cancellationToken).ConfigureAwait(false))
        {
          return await StreamToStringAsync(responseStream, cancellationToken).ConfigureAwait(false);
        }
      }
    }

    public async Task<string> PostRequestRawAsync(Uri url, Stream dataStream, CancellationToken cancellationToken)
    {
      using (var responseStream = await PostRequestAsync(url, dataStream, "application/json", null, cancellationToken).ConfigureAwait(false))
      {
        return await StreamToStringAsync(responseStream, cancellationToken).ConfigureAwait(false);
      }
    }

    public Task<Stream> PostRequestRawAsStreamAsync(Uri url, Stream dataStream, CancellationToken cancellationToken)
    {
      return PostRequestAsync(url, dataStream, "application/octet-stream", null, cancellationToken);
    }

    public async Task<Stream> GetRequestRawAsync(Uri url, CancellationToken cancellationToken)
    {
      var requestMessage = new HttpRequestMessage(HttpMethod.Get, url);
      var response = await _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
      EnsureSuccessStatusCode(response);

      return await ReadAsStreamAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Stream> PostRequestAsync(Uri url, Stream dataStream, string contentType, string? hashcash, CancellationToken cancellationToken)
    {
      using (var content = new StreamContent(dataStream, BufferSize))
      {
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var requestMessage = new HttpRequestMessage(HttpMethod.Post, url)
        {
          Content = content
        };

        if (hashcash != null)
        {
          requestMessage.Headers.Add("X-Hashcash", hashcash);
        }

        var response = await _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode
            && response.StatusCode == HttpStatusCode.InternalServerError
            && response.ReasonPhrase == "Server Too Busy")
        {
          response.Dispose();

          return new MemoryStream(Encoding.UTF8.GetBytes(((long)ApiResultCode.RequestFailedRetry).ToString()));
        }

        if (!response.IsSuccessStatusCode
            && response.StatusCode == HttpStatusCode.PaymentRequired
            && response.Headers.TryGetValues("X-Hashcash", out var hashcashValues))
        {
          foreach (var value in hashcashValues)
          {
            hashcash = value;
            break;
          }

          response.Dispose();

          var json = $"[{(long)ApiResultCode.HashcashRequired}, \"{hashcash}\"]";
          return new MemoryStream(Encoding.UTF8.GetBytes(json));
        }

        EnsureSuccessStatusCode(response);

        return await ReadAsStreamAsync(response, cancellationToken).ConfigureAwait(false);
      }
    }

    private static void EnsureSuccessStatusCode(HttpResponseMessage response)
    {
      try
      {
        response.EnsureSuccessStatusCode();
      }
      catch
      {
        // The connection is released without waiting for the garbage collector
        response.Dispose();
        throw;
      }
    }

    // Opening the stream of a response can only be cancelled on .NET 8
    private static Task<Stream> ReadAsStreamAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
#if NET8_0_OR_GREATER
      return response.Content.ReadAsStreamAsync(cancellationToken);
#else
      cancellationToken.ThrowIfCancellationRequested();

      return response.Content.ReadAsStreamAsync();
#endif
    }

    private static async Task<string> StreamToStringAsync(Stream stream, CancellationToken cancellationToken)
    {
      using (var streamReader = new StreamReader(new CancellableStream(stream, cancellationToken), Encoding.UTF8))
      {
        return await streamReader.ReadToEndAsync().ConfigureAwait(false);
      }
    }

    private static HttpClient CreateHttpClient(int timeout, ProductInfoHeaderValue userAgent)
    {
      var httpClientHandler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
#if NET8_0_OR_GREATER
      httpClientHandler.SslProtocols = SslProtocols.Tls12;
#else
      try
      {
        httpClientHandler.SslProtocols = SslProtocols.Tls12;
      }
      catch (PlatformNotSupportedException)
      {
        // .NET Framework 4.6.2 and 4.7 cannot configure the protocols of a single handler
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
      }
#endif

      var httpClient = new HttpClient(httpClientHandler, true);

      httpClient.Timeout = TimeSpan.FromMilliseconds(timeout);
      httpClient.DefaultRequestHeaders.UserAgent.Add(userAgent);

      return httpClient;
    }

    private static ProductInfoHeaderValue GenerateUserAgent()
    {
      var assemblyName = typeof(WebClient).GetTypeInfo().Assembly.GetName();
      return new ProductInfoHeaderValue(assemblyName.Name!, assemblyName.Version!.ToString(2));
    }
  }
}
