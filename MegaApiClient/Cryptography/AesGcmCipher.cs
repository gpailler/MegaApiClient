namespace CG.Web.MegaApiClient.Cryptography
{
  using System;
  using System.Security.Cryptography;

  /// <summary>
  /// AES-GCM authenticated encryption with a 96 bits IV, a 128 bits tag
  /// and no additional authenticated data. The tag is appended to the ciphertext.
  /// The managed implementation is used when the platform does not provide AES-GCM
  /// (.NET Standard 2.0, iOS and tvOS with .NET 8).
  /// </summary>
  internal static class AesGcmCipher
  {
    public const int IvSize = 12;
    public const int TagSize = 16;

    public static byte[] Encrypt(byte[] key, byte[] iv, byte[] plaintext)
    {
#if NET8_0_OR_GREATER
      if (AesGcm.IsSupported)
      {
        var result = new byte[plaintext.Length + TagSize];
        using (var aesGcm = new AesGcm(key, TagSize))
        {
          aesGcm.Encrypt(iv, plaintext, result.AsSpan(0, plaintext.Length), result.AsSpan(plaintext.Length));
        }

        return result;
      }
#endif

      return ManagedAesGcm.Encrypt(key, iv, plaintext);
    }

    public static byte[] Decrypt(byte[] key, byte[] iv, byte[] ciphertextAndTag)
    {
#if NET8_0_OR_GREATER
      if (AesGcm.IsSupported)
      {
        if (ciphertextAndTag.Length < TagSize)
        {
          throw new CryptographicException("Invalid AES-GCM data");
        }

        var ciphertextLength = ciphertextAndTag.Length - TagSize;
        var result = new byte[ciphertextLength];
        using (var aesGcm = new AesGcm(key, TagSize))
        {
          aesGcm.Decrypt(iv, ciphertextAndTag.AsSpan(0, ciphertextLength), ciphertextAndTag.AsSpan(ciphertextLength), result);
        }

        return result;
      }
#endif

      return ManagedAesGcm.Decrypt(key, iv, ciphertextAndTag);
    }
  }
}
