namespace CG.Web.MegaApiClient.Cryptography
{
  using System;
  using System.Security.Cryptography;

  /// <summary>
  /// AES-GCM authenticated encryption (NIST SP 800-38D) with a 96 bits IV, a 128 bits tag
  /// and no additional authenticated data. The tag is appended to the ciphertext.
  /// AES-GCM is not available in .NET Standard 2.0, nor on some platforms with .NET 8.
  /// </summary>
  internal static class ManagedAesGcm
  {
    private const int IvSize = AesGcmCipher.IvSize;
    private const int TagSize = AesGcmCipher.TagSize;
    private const int BlockSize = 16;

    public static byte[] Encrypt(byte[] key, byte[] iv, byte[] plaintext)
    {
      CheckIv(iv);

      using (var encryptor = Crypto.CreateAesEncryptor(key))
      {
        var ciphertext = ApplyKeyStream(encryptor, iv, plaintext, plaintext.Length);
        var tag = ComputeTag(encryptor, iv, ciphertext, ciphertext.Length);

        var result = new byte[ciphertext.Length + TagSize];
        Array.Copy(ciphertext, 0, result, 0, ciphertext.Length);
        Array.Copy(tag, 0, result, ciphertext.Length, TagSize);

        return result;
      }
    }

    public static byte[] Decrypt(byte[] key, byte[] iv, byte[] ciphertextAndTag)
    {
      CheckIv(iv);
      if (ciphertextAndTag.Length < TagSize)
      {
        throw new CryptographicException("Invalid AES-GCM data");
      }

      var ciphertextLength = ciphertextAndTag.Length - TagSize;
      using (var encryptor = Crypto.CreateAesEncryptor(key))
      {
        var expectedTag = ComputeTag(encryptor, iv, ciphertextAndTag, ciphertextLength);

        // Constant time comparison
        var difference = 0;
        for (var i = 0; i < TagSize; i++)
        {
          difference |= expectedTag[i] ^ ciphertextAndTag[ciphertextLength + i];
        }

        if (difference != 0)
        {
          throw new CryptographicException("AES-GCM authentication failed");
        }

        return ApplyKeyStream(encryptor, iv, ciphertextAndTag, ciphertextLength);
      }
    }

    private static void CheckIv(byte[] iv)
    {
      if (iv == null || iv.Length != IvSize)
      {
        throw new ArgumentException("AES-GCM IV must be 96 bits long", nameof(iv));
      }
    }

    private static byte[] CreateCounterBlock(byte[] iv)
    {
      var counterBlock = new byte[BlockSize];
      Array.Copy(iv, 0, counterBlock, 0, IvSize);
      counterBlock[BlockSize - 1] = 1;

      return counterBlock;
    }

    private static byte[] ApplyKeyStream(ICryptoTransform encryptor, byte[] iv, byte[] input, int length)
    {
      var counterBlock = CreateCounterBlock(iv);
      var output = new byte[length];
      for (var offset = 0; offset < length; offset += BlockSize)
      {
        // Increment the 32 bits counter
        for (var i = BlockSize - 1; i >= IvSize && ++counterBlock[i] == 0; i--)
        {
        }

        var keyStream = Crypto.EncryptAes(counterBlock, encryptor);
        var count = Math.Min(BlockSize, length - offset);
        for (var i = 0; i < count; i++)
        {
          output[offset + i] = (byte)(input[offset + i] ^ keyStream[i]);
        }
      }

      return output;
    }

    private static byte[] ComputeTag(ICryptoTransform encryptor, byte[] iv, byte[] ciphertext, int length)
    {
      var hashKey = Crypto.EncryptAes(new byte[BlockSize], encryptor);

      // GHASH of the ciphertext followed by the lengths block
      var hash = new byte[BlockSize];
      for (var offset = 0; offset < length; offset += BlockSize)
      {
        var count = Math.Min(BlockSize, length - offset);
        for (var i = 0; i < count; i++)
        {
          hash[i] ^= ciphertext[offset + i];
        }

        hash = Multiply(hash, hashKey);
      }

      var bitsLength = (ulong)length * 8;
      for (var i = 0; i < 8; i++)
      {
        hash[BlockSize - 1 - i] ^= (byte)(bitsLength >> (8 * i));
      }

      hash = Multiply(hash, hashKey);

      var mask = Crypto.EncryptAes(CreateCounterBlock(iv), encryptor);
      for (var i = 0; i < BlockSize; i++)
      {
        hash[i] ^= mask[i];
      }

      return hash;
    }

    /// <summary>
    /// Multiplication in GF(2^128)
    /// </summary>
    private static byte[] Multiply(byte[] x, byte[] y)
    {
      var result = new byte[BlockSize];
      var v = (byte[])y.Clone();
      for (var bit = 0; bit < BlockSize * 8; bit++)
      {
        if ((x[bit / 8] & (0x80 >> (bit % 8))) != 0)
        {
          for (var i = 0; i < BlockSize; i++)
          {
            result[i] ^= v[i];
          }
        }

        var carry = (v[BlockSize - 1] & 1) != 0;
        for (var i = BlockSize - 1; i > 0; i--)
        {
          v[i] = (byte)((v[i] >> 1) | (v[i - 1] << 7));
        }

        v[0] >>= 1;
        if (carry)
        {
          v[0] ^= 0xE1;
        }
      }

      return result;
    }
  }
}
