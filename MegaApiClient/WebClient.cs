namespace CG.Web.MegaApiClient
{
  using System;
  using System.IO;
  using System.Net;
  using System.Reflection;
  using System.Text;
  using System.Threading;
  using System.Security.Authentication;
  using System.Net.Http;
  using System.Net.Http.Headers;

  public class WebClient : IWebClient
  {
    private const int DefaultResponseTimeout = Timeout.Infinite;

    private static readonly HttpClient s_sharedHttpClient = CreateHttpClient(DefaultResponseTimeout, GenerateUserAgent());

    private readonly HttpClient _httpClient;

    public WebClient(int responseTimeout = DefaultResponseTimeout, ProductInfoHeaderValue userAgent = null)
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

    public string PostRequestJson(Uri url, string jsonData)
    {
      using (var jsonStream = new MemoryStream(jsonData.ToBytes()))
      {
        using (var responseStream = PostRequest(url, jsonStream, "application/json", null))
        {
          return StreamToString(responseStream);
        }
      }
    }

    public string PostRequestJson(Uri url, string jsonData, string hashcash)
    {
      using (var jsonStream = new MemoryStream(jsonData.ToBytes()))
      {
        using (var responseStream = PostRequest(url, jsonStream, "application/json", hashcash))
        {
          return StreamToString(responseStream);
        }
      }
    }

    public string PostRequestRaw(Uri url, Stream dataStream)
    {
      using (var responseStream = PostRequest(url, dataStream, "application/json"))
      {
        return StreamToString(responseStream);
      }
    }

    public Stream PostRequestRawAsStream(Uri url, Stream dataStream)
    {
      return PostRequest(url, dataStream, "application/octet-stream");
    }

    public Stream GetRequestRaw(Uri url)
    {
      return _httpClient.GetStreamAsync(url).Result;
    }

    private Stream PostRequest(Uri url, Stream dataStream, string contentType) {
      return PostRequest(url, dataStream, contentType, null);
    }

    private Stream PostRequest(Uri url, Stream dataStream, string contentType, string hashcash)
    {
      using (var content = new StreamContent(dataStream, BufferSize))
      {
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var requestMessage = new HttpRequestMessage(HttpMethod.Post, url)
        {
          Content = content
        };

        if(hashcash != null)
        {
          requestMessage.Headers.Add("X-Hashcash", hashcash);
        }

        var response = _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead).Result;
        if (!response.IsSuccessStatusCode
            && response.StatusCode == HttpStatusCode.InternalServerError
            && response.ReasonPhrase == "Server Too Busy")
        {
          return new MemoryStream(Encoding.UTF8.GetBytes(((long)ApiResultCode.RequestFailedRetry).ToString()));
        }

        if(!response.IsSuccessStatusCode
           && response.StatusCode == HttpStatusCode.PaymentRequired
           && response.Headers.TryGetValues("X-Hashcash", out var hashcashValues))
         {
           foreach(var value in hashcashValues)
           {
             hashcash = value;
             break;
           }

          var json = $"[{(long)ApiResultCode.HashcashRequired}, \"{hashcash}\"]"; 
          return new MemoryStream(Encoding.UTF8.GetBytes(json));
         }

        response.EnsureSuccessStatusCode();

        return response.Content.ReadAsStreamAsync().Result;
      }
    }

    private string StreamToString(Stream stream)
    {
      using (var streamReader = new StreamReader(stream, Encoding.UTF8))
      {
        return streamReader.ReadToEnd();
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
      return new ProductInfoHeaderValue(assemblyName.Name, assemblyName.Version.ToString(2));
    }
  }
}
