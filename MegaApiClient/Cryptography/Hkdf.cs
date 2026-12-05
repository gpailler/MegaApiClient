namespace CG.Web.MegaApiClient.Cryptography
{
  using System;
  using System.Security.Cryptography;

  /// <summary>
  /// HKDF-SHA256 key derivation (RFC 5869).
  /// HKDF is not available in the oldest frameworks supported by the library.
  /// </summary>
  internal static class Hkdf
  {
    private const int HashLength = 32;

    public static byte[] DeriveKey(byte[] inputKeyMaterial, byte[] salt, byte[] info, int length)
    {
      if (length < 0 || length > 255 * HashLength)
      {
        throw new ArgumentOutOfRangeException(nameof(length));
      }

      info = info ?? new byte[0];

      // Extract
      byte[] pseudoRandomKey;
      using (var hmac = new HMACSHA256(salt == null || salt.Length == 0 ? new byte[HashLength] : salt))
      {
        pseudoRandomKey = hmac.ComputeHash(inputKeyMaterial);
      }

      // Expand
      var result = new byte[length];
      var previousBlock = new byte[0];
      using (var hmac = new HMACSHA256(pseudoRandomKey))
      {
        byte counter = 0;
        for (var offset = 0; offset < length; offset += HashLength)
        {
          var input = new byte[previousBlock.Length + info.Length + 1];
          Array.Copy(previousBlock, 0, input, 0, previousBlock.Length);
          Array.Copy(info, 0, input, previousBlock.Length, info.Length);
          input[input.Length - 1] = ++counter;

          previousBlock = hmac.ComputeHash(input);
          Array.Copy(previousBlock, 0, result, offset, Math.Min(HashLength, length - offset));
        }
      }

      return result;
    }
  }
}
