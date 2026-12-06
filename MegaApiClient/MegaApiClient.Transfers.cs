namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.IO;
  using System.Linq;
  using System.Threading;
  using System.Threading.Tasks;
  using CG.Web.MegaApiClient.Cryptography;
  using CG.Web.MegaApiClient.Serialization;

  public partial class MegaApiClient
  {
    private const int FileBufferSize = 4096;
    private const int MaxChunksPackSize = 1024 * 1024 * 1024;

    /// <summary>
    /// Download a specified node and save it to the specified file
    /// </summary>
    /// <param name="node">Node to download (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="outputFile">File to save the node to</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or outputFile is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task DownloadFileAsync(INode node, string outputFile, IProgress<double>? progress = null, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (string.IsNullOrEmpty(outputFile))
      {
        throw new ArgumentNullException("outputFile");
      }

      using (var stream = await DownloadAsync(node, progress, cancellationToken).ConfigureAwait(false))
      {
        await SaveStreamAsync(stream, outputFile, cancellationToken.GetValueOrDefault()).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Download a specified Uri from Mega and save it to the specified file
    /// </summary>
    /// <param name="uri">Uri to download</param>
    /// <param name="outputFile">File to save the Uri to</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri or outputFile is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task DownloadFileAsync(Uri uri, string outputFile, IProgress<double>? progress = null, CancellationToken? cancellationToken = null)
    {
      if (uri == null)
      {
        throw new ArgumentNullException("uri");
      }

      if (string.IsNullOrEmpty(outputFile))
      {
        throw new ArgumentNullException("outputFile");
      }

      using (var stream = await DownloadAsync(uri, progress, cancellationToken).ConfigureAwait(false))
      {
        await SaveStreamAsync(stream, outputFile, cancellationToken.GetValueOrDefault()).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Retrieve a Stream to download and decrypt the specified node
    /// </summary>
    /// <param name="node">Node to download (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task<Stream> DownloadAsync(INode node, IProgress<double>? progress = null, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      EnsureLoggedIn();

      // Retrieve download URL
      var downloadRequest = node is PublicNode publicNode && publicNode.ParentId == null ? (RequestBase)new DownloadUrlRequestFromId(node.Id) : new DownloadUrlRequest(node);

      return await OpenDownloadStreamAsync(downloadRequest, nodeCrypto.Key, nodeCrypto.Iv, nodeCrypto.MetaMac, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieve a Stream to download and decrypt the specified Uri
    /// </summary>
    /// <param name="uri">Uri to download</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task<Stream> DownloadAsync(Uri uri, IProgress<double>? progress = null, CancellationToken? cancellationToken = null)
    {
      if (uri == null)
      {
        throw new ArgumentNullException("uri");
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var id, out var iv, out var metaMac, out var key);

      // Retrieve download URL
      var downloadRequest = new DownloadUrlRequestFromId(id);

      return await OpenDownloadStreamAsync(downloadRequest, key, iv, metaMac, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Upload a file on Mega.co.nz and attach created node to selected parent
    /// </summary>
    /// <param name="filename">File to upload</param>
    /// <param name="parent">Node to attach the uploaded file (all types except <see cref="NodeType.File" /> are supported)</param>
    /// <param name="progress">Progression of the upload (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <returns>Created node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">filename or parent is null</exception>
    /// <exception cref="FileNotFoundException">filename is not found</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> UploadFileAsync(string filename, INode parent, IProgress<double>? progress = null, CancellationToken? cancellationToken = null)
    {
      if (string.IsNullOrEmpty(filename))
      {
        throw new ArgumentNullException("filename");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (!File.Exists(filename))
      {
        throw new FileNotFoundException(filename);
      }

      EnsureLoggedIn();

      var modificationDate = File.GetLastWriteTime(filename);
      using (var fileStream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read, FileBufferSize, useAsync: true))
      {
        return await UploadAsync(fileStream, Path.GetFileName(filename), parent, progress, modificationDate, cancellationToken).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Upload a stream on Mega.co.nz and attach created node to selected parent
    /// </summary>
    /// <param name="stream">Data to upload</param>
    /// <param name="name">Created node name</param>
    /// <param name="parent">Node to attach the uploaded file (all types except <see cref="NodeType.File" /> are supported)</param>
    /// <param name="progress">Progression of the upload (in percent)</param>
    /// <param name="modificationDate">Custom modification date stored in the Node attributes</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <returns>Created node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">stream or name or parent is null</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> UploadAsync(Stream stream, string name, INode parent, IProgress<double>? progress = null, DateTime? modificationDate = null, CancellationToken? cancellationToken = null)
    {
      if (stream == null)
      {
        throw new ArgumentNullException("stream");
      }

      if (string.IsNullOrEmpty(name))
      {
        throw new ArgumentNullException("name");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (parent.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid parent node");
      }

      if (parent is PublicNode)
      {
        throw new ApiException(ApiResultCode.AccessDenied);
      }

      EnsureLoggedIn();

      using (var progressionStream = new ProgressionStream(stream, progress, _options.ReportProgressChunkSize))
      {
        try
        {
          return await UploadCoreAsync(progressionStream, stream, name, parent, modificationDate, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
          // The upload is not complete even if the stream was read to the end
          progressionStream.Abort();
          throw;
        }
      }
    }

    // stream reports the progression of the upload, sourceStream is the stream given by the caller
    private async Task<INode> UploadCoreAsync(Stream stream, Stream sourceStream, string name, INode parent, DateTime? modificationDate, CancellationToken? cancellationToken)
    {
      var token = cancellationToken.GetValueOrDefault();
      if (cancellationToken.HasValue)
      {
        stream = new CancellableStream(stream, token);
      }

      // The encrypted stream is read by blocks of 16 bytes
      var readSize = Math.Max(16, _options.BufferSize - (_options.BufferSize % 16));
      var completionHandle = string.Empty;
      var attempt = 0;
      while (_options.ComputeApiRequestRetryWaitDelay(++attempt, out var retryDelay))
      {
        // Retrieve upload URL
        var uploadRequest = new UploadUrlRequest(stream.Length);
        var uploadResponse = await RequestAsync<UploadUrlResponse>(uploadRequest, token).ConfigureAwait(false);

        var apiResult = ApiResultCode.Ok;
        var isFailureReported = false;
        using (var encryptedStream = new MegaAesCtrStreamCrypter(stream))
        {
          long chunkStartPosition = 0;
          var chunksSizesToUpload = ComputeChunksSizesToUpload(encryptedStream.ChunksPositions, encryptedStream.Length, _options.ChunksPackSize).ToArray();
          Uri? uri = null;
          for (var i = 0; i < chunksSizesToUpload.Length; i++)
          {
            completionHandle = string.Empty;

            var chunkSize = chunksSizesToUpload[i];
            var chunkBuffer = new byte[chunkSize];

            // The chunk is read by slices to report a regular progression
            int read;
            for (var chunkPosition = 0; chunkPosition < chunkSize; chunkPosition += read)
            {
              read = await encryptedStream.ReadAsync(chunkBuffer, chunkPosition, Math.Min(readSize, chunkSize - chunkPosition), token).ConfigureAwait(false);
              if (read == 0)
              {
                break;
              }
            }

            using (var chunkStream = new MemoryStream(chunkBuffer))
            {
              uri = new Uri(uploadResponse.Url + "/" + chunkStartPosition);
              chunkStartPosition += chunkSize;
              try
              {
                completionHandle = await _webClient.PostRequestRawAsync(uri, chunkStream, token).ConfigureAwait(false);
                if (string.IsNullOrEmpty(completionHandle))
                {
                  apiResult = ApiResultCode.Ok;
                  continue;
                }

                if (completionHandle.FromBase64().Length != 27 && long.TryParse(completionHandle, out var retCode))
                {
                  apiResult = (ApiResultCode)retCode;
                  break;
                }
              }
              catch (Exception ex) when (!(ex is OperationCanceledException && token.IsCancellationRequested))
              {
                apiResult = ApiResultCode.RequestFailedRetry;
                ApiRequestFailed?.Invoke(this, new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiResult, ex));
                isFailureReported = true;

                break;
              }
            }
          }

          if (apiResult != ApiResultCode.Ok)
          {
            if (!isFailureReported)
            {
              ApiRequestFailed?.Invoke(this, new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiResult, completionHandle));
            }

            if (apiResult == ApiResultCode.RequestFailedRetry || apiResult == ApiResultCode.RequestFailedPermanetly || apiResult == ApiResultCode.TooManyRequests)
            {
              // Restart upload from the beginning
              await Task.Delay(retryDelay, token).ConfigureAwait(false);

              // Reset steam position
              stream.Seek(0, SeekOrigin.Begin);

              continue;
            }

            throw new ApiException(apiResult);
          }

          // Encrypt attributes (the fingerprint reads the source again: it must not be reported as progression)
          var cryptedAttributes = Crypto.EncryptAttributes(new Attributes(name, sourceStream, modificationDate), encryptedStream.FileKey);

          // Compute the file key
          var fileKey = new byte[32];
          for (var i = 0; i < 8; i++)
          {
            fileKey[i] = (byte)(encryptedStream.FileKey[i] ^ encryptedStream.Iv[i]);
            fileKey[i + 16] = encryptedStream.Iv[i];
          }

          for (var i = 8; i < 16; i++)
          {
            fileKey[i] = (byte)(encryptedStream.FileKey[i] ^ encryptedStream.MetaMac[i - 8]);
            fileKey[i + 16] = encryptedStream.MetaMac[i - 8];
          }

          var encryptedKey = Crypto.EncryptKey(fileKey, _masterKey!);

          var createNodeRequest = CreateNodeRequest.CreateFileNodeRequest(parent, cryptedAttributes.ToBase64(), encryptedKey.ToBase64(), fileKey, completionHandle);
          var createNodeResponse = GetNodesResponse.Deserialize(await RequestAsync(createNodeRequest, token).ConfigureAwait(false), _masterKey!);
          return createNodeResponse.Nodes[0];
        }
      }

      throw new UploadException(completionHandle);
    }

    /// <summary>
    /// Download thumbnail from file attributes (or return null if thumbnail is not available)
    /// </summary>
    /// <param name="node">Node to download the thumbnail from (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="fileAttributeType">File attribute type to retrieve</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or outputFile is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="InvalidOperationException">file attribute data is invalid</exception>
    public async Task<Stream?> DownloadFileAttributeAsync(INode node, FileAttributeType fileAttributeType, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException(nameof(node));
      }

      if (node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      EnsureLoggedIn();

      // A node which cannot be decrypted has no file attribute
      var fileAttribute = node.FileAttributes?.FirstOrDefault(_ => _.Type == fileAttributeType);
      if (fileAttribute == null)
      {
        return null;
      }

      var token = cancellationToken.GetValueOrDefault();
      var downloadRequest = new DownloadFileAttributeRequest(fileAttribute.Handle);
      var downloadResponse = await RequestAsync<DownloadFileAttributeResponse>(downloadRequest, token).ConfigureAwait(false);

      var fileAttributeHandle = fileAttribute.Handle.FromBase64();
      using (var stream = await _webClient.PostRequestRawAsStreamAsync(new Uri(downloadResponse.Url + "/0"), new MemoryStream(fileAttributeHandle), token).ConfigureAwait(false))
      {
        using (var memoryStream = new MemoryStream())
        {
          await stream.CopyToAsync(memoryStream, _options.BufferSize, token).ConfigureAwait(false);
          memoryStream.Position = 0;

          const int DataOffset = 12; // handle (8) + position (4)
          var data = memoryStream.ToArray();
          var dataHandle = data.CopySubArray(8, 0);
          if (!dataHandle.SequenceEqual(fileAttributeHandle))
          {
            throw new InvalidOperationException($"File attribute handle mismatch ({fileAttribute.Handle} requested but {dataHandle.ToBase64()} received)");
          }

          var dataSize = BitConverter.ToUInt32(data.CopySubArray(4, 8), 0);
          if (dataSize != data.Length - DataOffset)
          {
            throw new InvalidOperationException($"File attribute size mismatch ({dataSize} expected but {data.Length - DataOffset} received)");
          }

          data = data.CopySubArray(data.Length - DataOffset, DataOffset);
          Stream resultStream = new MemoryStream(Crypto.DecryptAes(data, nodeCrypto.Key!));
          if (cancellationToken.HasValue)
          {
            resultStream = new CancellableStream(resultStream, token);
          }

          return resultStream;
        }
      }
    }

    private async Task<Stream> OpenDownloadStreamAsync(RequestBase downloadRequest, byte[]? key, byte[]? iv, byte[]? metaMac, IProgress<double>? progress, CancellationToken? cancellationToken)
    {
      var token = cancellationToken.GetValueOrDefault();
      var downloadResponse = await RequestAsync<DownloadUrlResponse>(downloadRequest, token).ConfigureAwait(false);

      var dataStream = await _webClient.GetRequestRawAsync(new Uri(downloadResponse.Url), token).ConfigureAwait(false);

      Stream resultStream;
      try
      {
        resultStream = new MegaAesCtrStreamDecrypter(dataStream, downloadResponse.Size, key, iv, metaMac);
      }
      catch
      {
        dataStream.Dispose();
        throw;
      }

      if (cancellationToken.HasValue)
      {
        resultStream = new CancellableStream(resultStream, token);
      }

      if (progress != null)
      {
        resultStream = new ProgressionStream(resultStream, progress, _options.ReportProgressChunkSize, leaveOpen: false);
      }

      return resultStream;
    }

    private async Task SaveStreamAsync(Stream stream, string outputFile, CancellationToken cancellationToken)
    {
      using (var fs = new FileStream(outputFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read, FileBufferSize, useAsync: true))
      {
        await stream.CopyToAsync(fs, _options.BufferSize, cancellationToken).ConfigureAwait(false);
      }
    }

    internal static IEnumerable<int> ComputeChunksSizesToUpload(long[] chunksPositions, long streamLength, int chunksPackSize)
    {
      // A pack is sent from a single buffer: its size is limited even when everything
      // should be uploaded in a single request
      var packSize = chunksPackSize == -1 ? MaxChunksPackSize : Math.Min(chunksPackSize, MaxChunksPackSize);

      for (var i = 0; i < chunksPositions.Length; i++)
      {
        var currentChunkPosition = chunksPositions[i];
        var nextChunkPosition = i == chunksPositions.Length - 1
          ? streamLength
          : chunksPositions[i + 1];

        // Pack multiple chunks in a single upload
        while (nextChunkPosition - currentChunkPosition < packSize && i < chunksPositions.Length - 1)
        {
          i++;
          nextChunkPosition = i == chunksPositions.Length - 1
            ? streamLength
            : chunksPositions[i + 1];
        }

        yield return (int)(nextChunkPosition - currentChunkPosition);
      }
    }
  }
}
