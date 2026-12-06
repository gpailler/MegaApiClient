namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.Globalization;
  using System.Security.Cryptography;
  using System.Text.Json;
  using System.Threading;
  using System.Threading.Tasks;
  using CG.Web.MegaApiClient.Serialization;

  public partial class MegaApiClient
  {
    private static readonly Uri s_baseApiUri = new Uri("https://g.api.mega.co.nz/cs");
    private readonly SemaphoreSlim _apiRequestSemaphore = new SemaphoreSlim(1, 1);
    private readonly AsyncLocal<object?> _apiRequestFailedFlow = new AsyncLocal<object?>();
    private volatile object? _apiRequestFailedHandlers;
    private uint _sequenceIndex = (uint)(uint.MaxValue * new Random().NextDouble());

    private Task<string> RequestAsync(RequestBase request, CancellationToken cancellationToken = default)
    {
      return RequestAsync<string>(request, cancellationToken);
    }

    private async Task<TResponse> RequestAsync<TResponse>(RequestBase request, CancellationToken cancellationToken = default)
            where TResponse : class
    {
      // A request sent by a handler of the ApiRequestFailed event runs inside the request
      // which failed: this one already owns the semaphore
      var failedFlow = _apiRequestFailedFlow.Value;
      if (!_options.SynchronizeApiRequests || (failedFlow != null && failedFlow == _apiRequestFailedHandlers))
      {
        return await RequestCoreAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
      }

      await _apiRequestSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
      try
      {
        return await RequestCoreAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
      }
      finally
      {
        _apiRequestSemaphore.Release();
      }
    }

    private async Task<TResponse> RequestCoreAsync<TResponse>(RequestBase request, CancellationToken cancellationToken)
        where TResponse : class
    {
      // Mega expects an array of requests
      var dataRequest = "[" + JsonSerializer.Serialize(request, request.GetType(), MegaJsonContext.Instance) + "]";
      var uri = GenerateUrl(request.QueryArguments);
      TResponse? data = null;
      var attempt = 0;
      var apiCode = ApiResultCode.Ok;
      string? hashcash = null;
      var hashcashAttempts = 0;
      while (_options.ComputeApiRequestRetryWaitDelay(++attempt, out var retryDelay))
      {
        var dataResult = await _webClient.PostRequestJsonAsync(uri, dataRequest, hashcash, cancellationToken).ConfigureAwait(false);

        data = ParseResponse<TResponse>(dataResult, out var responseCode, out var challenge);
        if (responseCode != null)
        {
          apiCode = responseCode.Value;

          if (apiCode != ApiResultCode.Ok)
          {
            OnApiRequestFailed(new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiCode, dataResult));
          }

          if (apiCode == ApiResultCode.HashcashRequired)
          {
            if (++hashcashAttempts > MaxHashcashAttempts)
            {
              // Mega keeps rejecting the tokens
              throw new ApiException(apiCode);
            }

            hashcash = GenerateHashcashToken(challenge!);
            attempt = 0;
            apiCode = ApiResultCode.Ok;
            continue;
          }

          if (apiCode == ApiResultCode.RequestFailedRetry)
          {
            await Task.Delay(retryDelay, cancellationToken).ConfigureAwait(false);
            continue;
          }

          if (apiCode != ApiResultCode.Ok)
          {
            throw new ApiException(apiCode);
          }
        }

        // The request succeeded (the code of a previous failed attempt must be discarded)
        apiCode = ApiResultCode.Ok;
        break;
      }

      if (apiCode != ApiResultCode.Ok)
      {
        throw new ApiException(apiCode);
      }

      return data!;
    }

    private void OnApiRequestFailed(ApiRequestFailedEventArgs e)
    {
      var handlers = ApiRequestFailed;
      if (handlers == null)
      {
        return;
      }

      // The flow is inherited by the requests sent by the handlers (and by the tasks they start):
      // they only skip the semaphore while the handlers are running
      var previousFlow = _apiRequestFailedFlow.Value;
      var previousHandlers = _apiRequestFailedHandlers;
      _apiRequestFailedHandlers = _apiRequestFailedFlow.Value = new object();
      try
      {
        handlers(this, e);
      }
      finally
      {
        _apiRequestFailedHandlers = previousHandlers;
        _apiRequestFailedFlow.Value = previousFlow;
      }
    }

    /// <summary>
    /// Mega returns an error code (a number, or an array starting with a number)
    /// or an array containing the response of the request
    /// </summary>
    /// <param name="dataResult">Data returned by Mega</param>
    /// <param name="responseCode">The code returned by Mega, or null when a response is returned instead</param>
    /// <param name="hashcashChallenge">The challenge to solve when the code is <see cref="ApiResultCode.HashcashRequired" /></param>
    /// <returns>The response of the request (the serialized response when a string is expected)</returns>
    private static TResponse? ParseResponse<TResponse>(string dataResult, out ApiResultCode? responseCode, out string? hashcashChallenge)
        where TResponse : class
    {
      responseCode = ApiResultCode.RequestFailedRetry;
      hashcashChallenge = null;

      if (string.IsNullOrEmpty(dataResult))
      {
        return null;
      }

      using (var document = JsonDocument.Parse(dataResult))
      {
        var root = document.RootElement;
        switch (root.ValueKind)
        {
          case JsonValueKind.Null:
            return null;

          case JsonValueKind.Number:
            responseCode = (ApiResultCode)root.GetInt32();
            return root.GetRawText() as TResponse;

          case JsonValueKind.Array when root[0].ValueKind == JsonValueKind.Number:
            responseCode = (ApiResultCode)root[0].GetInt32();
            if (responseCode == ApiResultCode.HashcashRequired)
            {
              hashcashChallenge = root[1].GetString();
            }

            return root[0].GetRawText() as TResponse;

          default:
            responseCode = null;
            var response = root[0];

            if (typeof(TResponse) != typeof(string))
            {
              return (TResponse?)response.Deserialize(typeof(TResponse), MegaJsonContext.Instance);
            }

            // A response made of a single string is returned without its quotes
            return (response.ValueKind == JsonValueKind.String ? response.GetString() : response.GetRawText()) as TResponse;
        }
      }
    }

    private Uri GenerateUrl(Dictionary<string, string> queryArguments)
    {
      var query = new Dictionary<string, string>(queryArguments)
      {
        ["id"] = (_sequenceIndex++ % uint.MaxValue).ToString(CultureInfo.InvariantCulture),
        ["ak"] = _options.ApplicationKey
      };

      if (!string.IsNullOrEmpty(_sessionId))
      {
        query["sid"] = _sessionId!;
      }

      var builder = new UriBuilder(s_baseApiUri);
      var arguments = "";
      foreach (var item in query)
      {
        arguments = arguments + item.Key + "=" + item.Value + "&";
      }

      arguments = arguments.Substring(0, arguments.Length - 1);

      builder.Query = arguments;
      return builder.Uri;
    }

    private const int MaxHashcashAttempts = 3;

    private static string GenerateHashcashToken(string challenge)
    {
      var parts = challenge.Split(':');
      if (parts.Length < 4)
      {
        throw new ArgumentException("Invalid challenge format");
      }

      var version = int.Parse(parts[0]);
      if (version != 1)
      {
        throw new ArgumentException("Hashcash challenge is not version 1");
      }

      var easiness = int.Parse(parts[1]);
      var tokenStr = parts[3];

      var baseVal = ((easiness & 63) << 1) + 1;
      var shifts = (easiness >> 6) * 7 + 3;
      var threshold = baseVal << shifts;

      var token = tokenStr.FromBase64();

      var iterations = 262144;
      var chunkSize = 48;
      var prefixSize = 4;
      var totalSize = prefixSize + iterations * chunkSize;

      var buffer = new byte[totalSize];

      for (var i = 0; i < iterations; i++)
      {
        for (var j = 0; j < chunkSize; j++)
        {
          buffer[prefixSize + i * chunkSize + j] = token[j];
        }
      }

      using (var sha256 = SHA256.Create())
      {
        while (true)
        {
          var hash = sha256.ComputeHash(buffer);

          // First 4 bytes of the hash as a big-endian unsigned integer (independent of host endianness)
          var hashPrefix = ((uint)hash[0] << 24) | ((uint)hash[1] << 16) | ((uint)hash[2] << 8) | hash[3];

          if (hashPrefix <= threshold)
          {
            var prefix = SubArray(buffer, 0, 4).ToBase64();
            return $"1:{tokenStr}:{prefix}";
          }

          var j = 0;
          while (true)
          {
            buffer[j]++;
            if (buffer[j++] != 0)
            {
              break;
            }
          }
        }
      }
    }

    private static byte[] SubArray(byte[] data, int index, int length)
    {
      var result = new byte[length];
      for (var i = 0; i < length; i++)
      {
        result[i] = data[index + i];
      }

      return result;
    }
  }
}
