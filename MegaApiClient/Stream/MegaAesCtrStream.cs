namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.IO;
  using System.Linq;
  using System.Security.Cryptography;
  using System.Threading;
  using System.Threading.Tasks;

  using Cryptography;

  internal class MegaAesCtrStreamCrypter : MegaAesCtrStream
  {
    public MegaAesCtrStreamCrypter(Stream stream)
      : base(stream, stream.Length, Mode.Crypt, Crypto.CreateAesKey(), Crypto.CreateAesKey().CopySubArray(8))
    {
    }

    public new byte[] FileKey => base.FileKey;

    public new byte[] Iv => base.Iv;

    public new byte[] MetaMac
    {
      get
      {
        if (_position != StreamLength)
        {
          throw new NotSupportedException("Stream must be fully read to obtain computed FileMac");
        }

        return base.MetaMac;
      }
    }
  }

  internal class MegaAesCtrStreamDecrypter : MegaAesCtrStream
  {
    private readonly byte[] _expectedMetaMac;

    public MegaAesCtrStreamDecrypter(Stream stream, long streamLength, byte[]? fileKey, byte[]? iv, byte[]? expectedMetaMac)
      : base(stream, streamLength, Mode.Decrypt, fileKey, iv)
    {
      if (expectedMetaMac == null || expectedMetaMac.Length != 8)
      {
        throw new ArgumentException("Invalid expectedMetaMac");
      }

      _expectedMetaMac = expectedMetaMac;
    }

    protected override void OnStreamRead()
    {
      if (!_expectedMetaMac.SequenceEqual(MetaMac))
      {
        throw new DownloadException();
      }
    }
  }

  internal abstract class MegaAesCtrStream : Stream
  {
    protected readonly byte[] FileKey;
    protected readonly byte[] Iv;
    protected readonly long StreamLength;
    protected readonly byte[] MetaMac = new byte[8];
    protected long _position = 0;

    // The stream is read by slices to keep a regular progression when it reports it
    private const int MaxReadSize = Options.DefaultBufferSize;

    private readonly Stream _stream;
    private readonly Mode _mode;
    private readonly HashSet<long> _chunksPositionsCache;
    private readonly byte[] _counter = new byte[8];
    private readonly ICryptoTransform _encryptor;
    private long _currentCounter = 0; // Represents the next counter value to use.
    private byte[] _currentChunkMac = new byte[16];
    private byte[] _fileMac = new byte[16];

    protected MegaAesCtrStream(Stream stream, long streamLength, Mode mode, byte[]? fileKey, byte[]? iv)
    {
      if (fileKey == null || fileKey.Length != 16)
      {
        throw new ArgumentException("Invalid fileKey");
      }

      if (iv == null || iv.Length != 8)
      {
        throw new ArgumentException("Invalid Iv");
      }

      _stream = stream ?? throw new ArgumentNullException(nameof(stream));
      StreamLength = streamLength;
      _mode = mode;
      FileKey = fileKey;
      Iv = iv;

      ChunksPositions = GetChunksPositions(StreamLength).ToArray();
      _chunksPositionsCache = new HashSet<long>(ChunksPositions);

      _encryptor = Crypto.CreateAesEncryptor(FileKey);
    }

    protected override void Dispose(bool disposing)
    {
      base.Dispose(disposing);
      _encryptor.Dispose();

      // The stream to encrypt belongs to the caller, the stream to decrypt was opened by the library
      if (disposing && _mode == Mode.Decrypt)
      {
        _stream.Dispose();
      }
    }

    protected enum Mode
    {
      Crypt,
      Decrypt
    }

    public long[] ChunksPositions { get; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => StreamLength;

    public override long Position
    {
      get => _position;

      set
      {
        if (_position != value)
        {
          throw new NotSupportedException("Seek is not supported");
        }
      }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
      count = GetReadCount(count);

      // The data is read in the output buffer and processed in place
      var inputLength = 0;
      int read;
      while (inputLength < count && (read = _stream.Read(buffer, offset + inputLength, Math.Min(count - inputLength, MaxReadSize))) > 0)
      {
        inputLength += read;
      }

      return Process(buffer, offset, count, inputLength);
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
      count = GetReadCount(count);

      // The data is read in the output buffer and processed in place
      var inputLength = 0;
      int read;
      while (inputLength < count && (read = await _stream.ReadAsync(buffer, offset + inputLength, Math.Min(count - inputLength, MaxReadSize), cancellationToken).ConfigureAwait(false)) > 0)
      {
        inputLength += read;
      }

      return Process(buffer, offset, count, inputLength);
    }

    private int GetReadCount(int count)
    {
      if (_position + count < StreamLength && count < 16)
      {
        throw new NotSupportedException($"Invalid '{nameof(count)}' argument. Minimal read operation must be greater than 16 bytes (except for last read operation).");
      }

      // Validate count boundaries
      return (_position + count < StreamLength)
        ? count - (count % 16) // Make count divisible by 16 for partial reads (as the minimal block is 16)
        : (int)(StreamLength - _position);
    }

    private int Process(byte[] buffer, int offset, int count, int inputLength)
    {
      if (count == 0)
      {
        return 0;
      }

      // Missing data (the stream is shorter than expected) is processed as zeros
      Array.Clear(buffer, offset + inputLength, count - inputLength);

      for (var pos = _position; pos < _position + count; pos += 16)
      {
        // We are on a chunk bondary
        if (_chunksPositionsCache.Contains(pos))
        {
          if (pos != 0)
          {
            // Compute the current chunk mac data on each chunk bondary
            ComputeChunk(_encryptor);
          }

          // Init chunk mac with Iv values
          for (var i = 0; i < 8; i++)
          {
            _currentChunkMac[i] = Iv[i];
            _currentChunkMac[i + 8] = Iv[i];
          }
        }

        IncrementCounter();

        // Merge Iv and counter
        var ivCounter = new byte[16];
        Array.Copy(Iv, ivCounter, 8);
        Array.Copy(_counter, 0, ivCounter, 8, 8);

        var encryptedIvCounter = Crypto.EncryptAes(ivCounter, _encryptor);

        // Iterate each AES 16 bytes block
        var blockOffset = (int)(pos - _position);
        var blockLength = Math.Min(16, inputLength - blockOffset);
        for (var blockPos = 0; blockPos < blockLength; blockPos++)
        {
          var bufferPos = offset + blockOffset + blockPos;
          var input = buffer[bufferPos];
          var output = (byte)(encryptedIvCounter[blockPos] ^ input);
          buffer[bufferPos] = output;
          _currentChunkMac[blockPos] ^= (_mode == Mode.Crypt) ? input : output;
        }

        // Crypt to current chunk mac
        _currentChunkMac = Crypto.EncryptAes(_currentChunkMac, _encryptor);
      }

      _position += count;

      // When stream is fully processed, we compute the last chunk
      if (_position == StreamLength)
      {
        ComputeChunk(_encryptor);

        // Compute Meta MAC
        for (var i = 0; i < 4; i++)
        {
          MetaMac[i] = (byte)(_fileMac[i] ^ _fileMac[i + 4]);
          MetaMac[i + 4] = (byte)(_fileMac[i + 8] ^ _fileMac[i + 12]);
        }

        OnStreamRead();
      }

      return count;
    }

    public override void Flush()
    {
      throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
      throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
      throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
      throw new NotSupportedException();
    }

    protected virtual void OnStreamRead()
    {
    }

    private void IncrementCounter()
    {
      if ((_currentCounter & 0xFF) != 0xFF && (_currentCounter & 0xFF) != 0x00)
      {
        // Fast path - no wrapping.
        _counter[7]++;
      }
      else
      {
        var counter = BitConverter.GetBytes(_currentCounter);
        if (BitConverter.IsLittleEndian)
        {
          Array.Reverse(counter);
        }

        Array.Copy(counter, _counter, 8);
      }

      _currentCounter++;
    }

    private void ComputeChunk(ICryptoTransform encryptor)
    {
      for (var i = 0; i < 16; i++)
      {
        _fileMac[i] ^= _currentChunkMac[i];
      }

      _fileMac = Crypto.EncryptAes(_fileMac, encryptor);
    }

    private static IEnumerable<long> GetChunksPositions(long size)
    {
      yield return 0;

      long chunkStartPosition = 0;
      for (var idx = 1; (idx <= 8) && (chunkStartPosition < (size - (idx * 131072))); idx++)
      {
        chunkStartPosition += idx * 131072;
        yield return chunkStartPosition;
      }

      while ((chunkStartPosition + 1048576) < size)
      {
        chunkStartPosition += 1048576;
        yield return chunkStartPosition;
      }
    }
  }
}
