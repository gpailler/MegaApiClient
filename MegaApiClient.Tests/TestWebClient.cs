namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.IO;
  using System.Net;
  using System.Net.Http;
  using System.Net.Sockets;
  using System.Threading;
  using System.Threading.Tasks;
  using Polly;
  using CG.Web.MegaApiClient.Tests.Context;

  internal class TestWebClient : IWebClient
  {
    private static IWebClient s_webClient = CreateWebClient();

    private readonly AsyncPolicy _policy;
    private readonly Action<string> _logMessageAction;

    public TestWebClient(int maxRetry, Action<string> logMessageAction)
    {
      _policy = Policy
        .Handle<WebException>()
        .Or<SocketException>()
        .Or<TaskCanceledException>()
        .Or<AggregateException>()
        .Or<HttpRequestException>()
        .WaitAndRetryAsync(maxRetry, retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)), OnRetry);
      _logMessageAction = logMessageAction;
    }

    public enum CallType
    {
      PostRequestJson,
      PostRequestRaw,
      PostRequestRawAsStream,
      GetRequestRaw
    }

    public event Action<CallType, Uri> OnCalled;

    public int BufferSize
    {
      get => s_webClient.BufferSize;
      set => s_webClient.BufferSize = value;
    }

    public Task<string> PostRequestJsonAsync(Uri url, string jsonData, string hashcash, CancellationToken cancellationToken)
    {
      return _policy.ExecuteAsync(async () =>
      {
        var result = await s_webClient.PostRequestJsonAsync(url, jsonData, hashcash, cancellationToken);
        OnCalled?.Invoke(CallType.PostRequestJson, url);

        return result;
      });
    }

    public Task<string> PostRequestRawAsync(Uri url, Stream dataStream, CancellationToken cancellationToken)
    {
      return _policy.ExecuteAsync(async () =>
      {
        // Create a copy of the stream because webClient can dispose it
        // It's useful in case of retries
        var dataStreamCopy = CloneStream(dataStream);

        var result = await s_webClient.PostRequestRawAsync(url, dataStreamCopy, cancellationToken);
        OnCalled?.Invoke(CallType.PostRequestRaw, url);

        return result;
      });
    }

    public Task<Stream> PostRequestRawAsStreamAsync(Uri url, Stream dataStream, CancellationToken cancellationToken)
    {
      return _policy.ExecuteAsync(async () =>
      {
        // Create a copy of the stream because webClient can dispose it
        // It's useful in case of retries
        var dataStreamCopy = CloneStream(dataStream);

        var result = await s_webClient.PostRequestRawAsStreamAsync(url, dataStreamCopy, cancellationToken);
        OnCalled?.Invoke(CallType.PostRequestRawAsStream, url);

        return result;
      });
    }

    public Task<Stream> GetRequestRawAsync(Uri url, CancellationToken cancellationToken)
    {
      return _policy.ExecuteAsync(async () =>
      {
        var result = await s_webClient.GetRequestRawAsync(url, cancellationToken);
        OnCalled?.Invoke(CallType.GetRequestRaw, url);

        return result;
      });
    }

    private static Stream CloneStream(Stream dataStream)
    {
      var buffer = new byte[dataStream.Length];
      var cloneStream = new MemoryStream(buffer);
      dataStream.CopyTo(cloneStream);

      dataStream.Position = 0;
      cloneStream.Position = 0;

      return cloneStream;
    }

    private void OnRetry(Exception ex, TimeSpan ts)
    {
      s_webClient = CreateWebClient();

      if (ex is AggregateException aEx)
      {
        _logMessageAction("AggregateException...");
        ex = aEx.InnerException;

        if (ex is TaskCanceledException tEx)
        {
          _logMessageAction("TaskCanceledException...");
          if (tEx.InnerException != null)
          {
            ex = tEx.InnerException;
          }
        }
      }

      _logMessageAction($"Request failed: {ts.TotalSeconds}s, {ex}, {ex.Message}");
    }

    private static IWebClient CreateWebClient()
    {
      return new Web.MegaApiClient.WebClient(TestContext.WebTimeout, null);
    }
  }
}
