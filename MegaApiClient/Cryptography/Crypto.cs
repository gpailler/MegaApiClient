namespace CG.Web.MegaApiClient.Cryptography
{
  using System;
  using System.Numerics;
  using System.Security.Cryptography;

  using CG.Web.MegaApiClient.Serialization;

  using System.Text.Json;

  internal class Crypto
  {
    private static readonly Aes s_aesCbc;
    private static readonly bool s_isKnownReusable;
    private static readonly byte[] s_defaultIv = new byte[16];

    static Crypto()
    {
      s_aesCbc = Aes.Create();
      s_aesCbc.Padding = PaddingMode.None;
      s_aesCbc.Mode = CipherMode.CBC;

      using (var transform = s_aesCbc.CreateEncryptor(new byte[16], s_defaultIv))
      {
        s_isKnownReusable = transform.CanReuseTransform;
      }
    }

    #region Key

    public static byte[] DecryptKey(byte[] data, byte[] key)
    {
      var result = new byte[data.Length];

      for (var idx = 0; idx < data.Length; idx += 16)
      {
        var block = data.CopySubArray(16, idx);
        var decryptedBlock = DecryptAes(block, key);
        Array.Copy(decryptedBlock, 0, result, idx, 16);
      }

      return result;
    }

    public static byte[] EncryptKey(byte[] data, byte[] key)
    {
      var result = new byte[data.Length];
      using (var encryptor = CreateAesEncryptor(key))
      {
        for (var idx = 0; idx < data.Length; idx += 16)
        {
          var block = data.CopySubArray(16, idx);
          var encryptedBlock = EncryptAes(block, encryptor);
          Array.Copy(encryptedBlock, 0, result, idx, 16);
        }
      }

      return result;
    }

    public static void GetPartsFromDecryptedKey(byte[] decryptedKey, out byte[] iv, out byte[] metaMac, out byte[] fileKey)
    {
      // Extract Iv and MetaMac
      iv = new byte[8];
      metaMac = new byte[8];
      Array.Copy(decryptedKey, 16, iv, 0, 8);
      Array.Copy(decryptedKey, 24, metaMac, 0, 8);

      // For files, key is 256 bits long. Compute the key to retrieve 128 AES key
      fileKey = new byte[16];
      for (var idx = 0; idx < 16; idx++)
      {
        fileKey[idx] = (byte)(decryptedKey[idx] ^ decryptedKey[idx + 16]);
      }
    }

    #endregion

    #region Aes

    public static byte[] DecryptAes(byte[] data, byte[] key)
    {
      using (var decryptor = s_aesCbc.CreateDecryptor(key, s_defaultIv))
      {
        return decryptor.TransformFinalBlock(data, 0, data.Length);
      }
    }

    public static ICryptoTransform CreateAesEncryptor(byte[] key)
    {
      return new CachedCryptoTransform(() => s_aesCbc.CreateEncryptor(key, s_defaultIv), s_isKnownReusable);
    }

    public static byte[] EncryptAes(byte[] data, ICryptoTransform encryptor)
    {
      return encryptor.TransformFinalBlock(data, 0, data.Length);
    }

    public static byte[] EncryptAes(byte[] data, byte[] key)
    {
      using (var encryptor = CreateAesEncryptor(key))
      {
        return encryptor.TransformFinalBlock(data, 0, data.Length);
      }
    }

    public static byte[] CreateAesKey()
    {
      using (var aes = Aes.Create())
      {
        aes.Mode = CipherMode.CBC;
        aes.KeySize = 128;
        aes.Padding = PaddingMode.None;
        aes.GenerateKey();
        return aes.Key;
      }
    }

    #endregion

    #region Attributes

    public static byte[] EncryptAttributes(Attributes attributes, byte[] nodeKey)
    {
      var data = "MEGA" + AttributesJson.Serialize(attributes);
      var dataBytes = data.ToBytes();
      dataBytes = dataBytes.CopySubArray(dataBytes.Length + 16 - (dataBytes.Length % 16));

      return EncryptAes(dataBytes, nodeKey);
    }

    public static Attributes? DecryptAttributes(byte[] attributes, byte[] nodeKey)
    {
      var decryptedAttributes = DecryptAes(attributes, nodeKey);

      // Remove MEGA prefix
      try
      {
        var json = decryptedAttributes.ToUTF8String().Substring(4);
        var nullTerminationIndex = json.IndexOf('\0');
        if (nullTerminationIndex != -1)
        {
          json = json.Substring(0, nullTerminationIndex);
        }

        return AttributesJson.Deserialize(json);
      }
      catch (Exception ex)
      {
        return new Attributes(string.Format("Attribute deserialization failed: {0}", ex.Message));
      }
    }

    #endregion

    #region Key derivation

    /// <summary>
    /// HKDF-SHA256 key derivation (RFC 5869)
    /// </summary>
    public static byte[] DeriveKey(byte[] inputKeyMaterial, byte[]? salt, byte[] info, int length)
    {
#if NET8_0_OR_GREATER
      return HKDF.DeriveKey(HashAlgorithmName.SHA256, inputKeyMaterial, length, salt, info);
#else
      return ManagedHkdf.DeriveKey(inputKeyMaterial, salt, info, length);
#endif
    }

    public static byte[] DeriveKeyFromPassword(byte[] password, byte[] salt, int iterations, int length)
    {
#if NET8_0_OR_GREATER
      return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, length);
#else
      using (var hmac = new HMACSHA512())
      {
        return new Medo.Security.Cryptography.Pbkdf2(hmac, password, salt, iterations).GetBytes(length);
      }
#endif
    }

    #endregion

    #region Rsa

    public static BigInteger[] GetRsaPrivateKeyComponents(byte[] encodedRsaPrivateKey, byte[] masterKey)
    {
      // We need to add padding to obtain multiple of 16
      encodedRsaPrivateKey = encodedRsaPrivateKey.CopySubArray(encodedRsaPrivateKey.Length + (16 - encodedRsaPrivateKey.Length % 16));
      var rsaPrivateKey = DecryptKey(encodedRsaPrivateKey, masterKey);

      // rsaPrivateKeyComponents[0] => First factor p
      // rsaPrivateKeyComponents[1] => Second factor q
      // rsaPrivateKeyComponents[2] => Private exponent d
      var rsaPrivateKeyComponents = new BigInteger[4];
      for (var i = 0; i < 4; i++)
      {
        rsaPrivateKeyComponents[i] = rsaPrivateKey.FromMPINumber();

        // Remove already retrieved part
        var dataLength = ((rsaPrivateKey[0] * 256 + rsaPrivateKey[1] + 7) / 8);
        rsaPrivateKey = rsaPrivateKey.CopySubArray(rsaPrivateKey.Length - dataLength - 2, dataLength + 2);
      }

      return rsaPrivateKeyComponents;
    }

    public static byte[] RsaDecrypt(BigInteger data, BigInteger p, BigInteger q, BigInteger d)
    {
      // System.Numerics.BigInteger is little-endian and may add a zero byte for the sign
      var result = BigInteger.ModPow(data, d, p * q).ToByteArray();
      var length = result.Length > 1 && result[result.Length - 1] == 0 ? result.Length - 1 : result.Length;
      Array.Resize(ref result, length);
      Array.Reverse(result);

      return result;
    }

    #endregion
  }
}
