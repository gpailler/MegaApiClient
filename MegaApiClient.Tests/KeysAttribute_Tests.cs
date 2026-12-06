namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Security.Cryptography;
  using CG.Web.MegaApiClient.Cryptography;
  using Xunit;

  public class KeysAttributeTests
  {
    private static readonly Random s_random = new Random();

    [Theory]
    [InlineData(0, 0, 16)]
    [InlineData(16, 0, 16)]
    [InlineData(16, 1, 16)]
    [InlineData(16, 10, 42)]
    [InlineData(32, 32, 100)]
    public void ManagedHkdf_DeriveKey_MatchesFrameworkImplementation(int saltLength, int infoLength, int length)
    {
      var key = GetRandomBytes(16);
      var salt = GetRandomBytes(saltLength);
      var info = GetRandomBytes(infoLength);

      var result = ManagedHkdf.DeriveKey(key, salt, info, length);

      Assert.Equal(HKDF.DeriveKey(HashAlgorithmName.SHA256, key, length, salt, info), result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(1000)]
    public void ManagedAesGcm_Encrypt_MatchesFrameworkImplementation(int length)
    {
      var key = GetRandomBytes(16);
      var iv = GetRandomBytes(AesGcmCipher.IvSize);
      var data = GetRandomBytes(length);

      var result = ManagedAesGcm.Encrypt(key, iv, data);

      var expectedCiphertext = new byte[length];
      var expectedTag = new byte[AesGcmCipher.TagSize];
      using var aesGcm = new AesGcm(key, AesGcmCipher.TagSize);
      aesGcm.Encrypt(iv, data, expectedCiphertext, expectedTag);
      Assert.Equal(expectedCiphertext.Concat(expectedTag), result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(1000)]
    public void ManagedAesGcm_Decrypt_MatchesFrameworkImplementation(int length)
    {
      var key = GetRandomBytes(16);
      var iv = GetRandomBytes(AesGcmCipher.IvSize);
      var data = GetRandomBytes(length);
      var ciphertext = new byte[length];
      var tag = new byte[AesGcmCipher.TagSize];
      using var aesGcm = new AesGcm(key, AesGcmCipher.TagSize);
      aesGcm.Encrypt(iv, data, ciphertext, tag);

      var result = ManagedAesGcm.Decrypt(key, iv, ciphertext.Concat(tag).ToArray());

      Assert.Equal(data, result);
    }

    [Fact]
    public void ManagedAesGcm_DecryptAlteredData_Throws()
    {
      var key = GetRandomBytes(16);
      var iv = GetRandomBytes(AesGcmCipher.IvSize);
      var encryptedData = ManagedAesGcm.Encrypt(key, iv, GetRandomBytes(50));
      encryptedData[10] ^= 1;

      Assert.Throws<CryptographicException>(() => ManagedAesGcm.Decrypt(key, iv, encryptedData));
    }

    [Fact]
    public void Pbkdf2_GetBytes_MatchesFrameworkImplementation()
    {
      var password = GetRandomBytes(20);
      var salt = GetRandomBytes(16);

      using var hmac = new HMACSHA512();
      var result = new Medo.Security.Cryptography.Pbkdf2(hmac, password, salt, 1000).GetBytes(32);

      Assert.Equal(Rfc2898DeriveBytes.Pbkdf2(password, salt, 1000, HashAlgorithmName.SHA512, 32), result);
    }

    [Fact]
    public void Parse_ValidAttribute_ReturnsShareKeys()
    {
      var masterKey = GetRandomBytes(16);
      var shareKey1 = GetRandomBytes(16);
      var shareKey2 = GetRandomBytes(16);
      var shareKeys = "Qy51yRAR".FromBase64().Concat(shareKey1).Concat(new byte[] { 3 })
        .Concat("s7wREBCK".FromBase64()).Concat(shareKey2).Concat(new byte[] { 1 });
      var container = CreateContainer(masterKey, (1, new byte[] { 1 }), (4, new byte[] { 0, 0, 1, 2 }), (48, shareKeys.ToArray()));

      var keysAttribute = KeysAttribute.Parse(container, masterKey);

      Assert.Equal(258u, keysAttribute.Generation);
      Assert.Equal(2, keysAttribute.ShareKeys.Count);
      Assert.Equal("Qy51yRAR", keysAttribute.ShareKeys[0].NodeId);
      Assert.Equal(shareKey1, keysAttribute.ShareKeys[0].Key);
      Assert.Equal(3, keysAttribute.ShareKeys[0].Flags);
      Assert.Equal("s7wREBCK", keysAttribute.ShareKeys[1].NodeId);
      Assert.Equal(shareKey2, keysAttribute.ShareKeys[1].Key);
      Assert.Equal(1, keysAttribute.ShareKeys[1].Flags);
    }

    [Fact]
    public void Parse_InvalidMasterKey_Throws()
    {
      var container = CreateContainer(GetRandomBytes(16), (4, new byte[4]));

      Assert.ThrowsAny<CryptographicException>(() => KeysAttribute.Parse(container, GetRandomBytes(16)));
    }

    [Fact]
    public void Parse_UnsupportedContainer_Throws()
    {
      var masterKey = GetRandomBytes(16);
      var container = CreateContainer(masterKey, (4, new byte[4]));
      container[0] = 21;

      Assert.Throws<NotSupportedException>(() => KeysAttribute.Parse(container, masterKey));
    }

    [Fact]
    public void Serialize_UpdatedShareKeys_KeepsOtherRecordsUntouched()
    {
      var masterKey = GetRandomBytes(16);
      var records = new (byte Tag, byte[] Value)[]
      {
        (1, new byte[] { 1 }),
        (2, GetRandomBytes(4)),
        (3, GetRandomBytes(8)),
        (4, new byte[] { 0, 0, 0, 7 }),
        (16, GetRandomBytes(32)),
        (48, "Qy51yRAR".FromBase64().Concat(GetRandomBytes(16)).Concat(new byte[] { 0x83 }).ToArray()),
        (200, GetRandomBytes(70000)), // Unknown record
        (96, new byte[0]),
      };
      var keysAttribute = KeysAttribute.Parse(CreateContainer(masterKey, records), masterKey);
      var newShareKey = GetRandomBytes(16);

      keysAttribute.Generation++;
      keysAttribute.ShareKeys.Add(new KeysAttribute.ShareKey("s7wREBCK", newShareKey, KeysAttribute.ShareKey.TrustedFlag));
      var result = ReadContainer(keysAttribute.Serialize(masterKey), masterKey);

      Assert.Equal(records.Select(x => x.Tag), result.Select(x => x.Tag));
      foreach (var (tag, value) in records.Where(x => x.Tag != 4 && x.Tag != 48))
      {
        Assert.Equal(value, result.Single(x => x.Tag == tag).Value);
      }

      Assert.Equal(new byte[] { 0, 0, 0, 8 }, result.Single(x => x.Tag == 4).Value);
      Assert.Equal(
        records.Single(x => x.Tag == 48).Value.Concat("s7wREBCK".FromBase64()).Concat(newShareKey).Concat(new byte[] { 1 }),
        result.Single(x => x.Tag == 48).Value);
    }

    [Fact]
    public void Serialize_NoShareKeysRecord_AddsRecord()
    {
      var masterKey = GetRandomBytes(16);
      var keysAttribute = KeysAttribute.Parse(CreateContainer(masterKey, (4, new byte[4])), masterKey);
      var shareKey = GetRandomBytes(16);

      keysAttribute.ShareKeys.Add(new KeysAttribute.ShareKey("s7wREBCK", shareKey, 1));
      var result = ReadContainer(keysAttribute.Serialize(masterKey), masterKey);

      Assert.Equal(new byte[] { 4, 48 }, result.Select(x => x.Tag));
      Assert.Equal("s7wREBCK".FromBase64().Concat(shareKey).Concat(new byte[] { 1 }), result[1].Value);
    }

    [Fact]
    public void Serialize_CalledTwice_UsesDifferentIv()
    {
      var masterKey = GetRandomBytes(16);
      var keysAttribute = KeysAttribute.Parse(CreateContainer(masterKey, (4, new byte[4])), masterKey);

      Assert.NotEqual(keysAttribute.Serialize(masterKey), keysAttribute.Serialize(masterKey));
    }

    private static byte[] GetRandomBytes(int length)
    {
      var data = new byte[length];
      s_random.NextBytes(data);

      return data;
    }

    private static byte[] GetKey(byte[] masterKey)
    {
      return HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 16, null, new byte[] { 1 });
    }

    // The container is built and read with the framework implementations
    private static byte[] CreateContainer(byte[] masterKey, params (byte Tag, byte[] Value)[] records)
    {
      var data = new List<byte>();
      foreach (var (tag, value) in records)
      {
        data.Add(tag);
        data.AddRange(new[] { (byte)(value.Length >> 16), (byte)(value.Length >> 8), (byte)value.Length });
        data.AddRange(value);
      }

      var iv = GetRandomBytes(12);
      var ciphertext = new byte[data.Count];
      var tag2 = new byte[16];
      using var aesGcm = new AesGcm(GetKey(masterKey), 16);
      aesGcm.Encrypt(iv, data.ToArray(), ciphertext, tag2);

      return new byte[] { 20, 0 }.Concat(iv).Concat(ciphertext).Concat(tag2).ToArray();
    }

    private static List<(byte Tag, byte[] Value)> ReadContainer(byte[] container, byte[] masterKey)
    {
      Assert.Equal(new byte[] { 20, 0 }, container.Take(2));
      var data = new byte[container.Length - 2 - 12 - 16];
      using var aesGcm = new AesGcm(GetKey(masterKey), 16);
      aesGcm.Decrypt(container.AsSpan(2, 12), container.AsSpan(14, data.Length), container.AsSpan(14 + data.Length), data);

      var records = new List<(byte Tag, byte[] Value)>();
      for (var offset = 0; offset < data.Length;)
      {
        var length = (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
        records.Add((data[offset], data.AsSpan(offset + 4, length).ToArray()));
        offset += 4 + length;
      }

      return records;
    }
  }
}
