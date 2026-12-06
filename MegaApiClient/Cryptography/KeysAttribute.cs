namespace CG.Web.MegaApiClient.Cryptography
{
  using System;
  using System.Collections.Generic;
  using System.Linq;

  /// <summary>
  /// The ^!keys user attribute where Mega stores the keys of the account (and the share keys).
  /// Only the share keys are interpreted, everything else is kept untouched.
  /// </summary>
  internal class KeysAttribute
  {
    private const byte ContainerVersion = 20;
    private const int HeaderSize = 2;

    private const byte GenerationTag = 4;
    private const byte ShareKeysTag = 48;

    private const int HandleSize = 6;
    private const int KeySize = 16;
    private const int ShareKeySize = HandleSize + KeySize + 1;

    private static readonly byte[] s_keyDerivationInfo = { 1 };

    private readonly List<KeyValuePair<byte, byte[]>> _records;

    private KeysAttribute(List<KeyValuePair<byte, byte[]>> records)
    {
      _records = records;

      var generation = GetRecord(GenerationTag);
      if (generation == null || generation.Length != 4)
      {
        throw new NotSupportedException("Invalid ^!keys attribute (generation not found)");
      }

      Generation = ((uint)generation[0] << 24) | ((uint)generation[1] << 16) | ((uint)generation[2] << 8) | generation[3];
      ShareKeys = ParseShareKeys(GetRecord(ShareKeysTag) ?? new byte[0]);
    }

    public uint Generation { get; set; }

    public List<ShareKey> ShareKeys { get; }

    public static KeysAttribute Parse(byte[] container, byte[] masterKey)
    {
      if (container == null
        || container.Length < HeaderSize + AesGcmCipher.IvSize + AesGcmCipher.TagSize
        || container[0] != ContainerVersion)
      {
        throw new NotSupportedException("Unsupported ^!keys attribute");
      }

      var iv = container.CopySubArray(AesGcmCipher.IvSize, HeaderSize);
      var encryptedData = container.CopySubArray(container.Length - HeaderSize - AesGcmCipher.IvSize, HeaderSize + AesGcmCipher.IvSize);
      var data = AesGcmCipher.Decrypt(DeriveKey(masterKey), iv, encryptedData);

      // Records are stored as: tag (1 byte) | length (3 bytes) | value
      var records = new List<KeyValuePair<byte, byte[]>>();
      var offset = 0;
      while (offset < data.Length)
      {
        if (offset + 4 > data.Length)
        {
          throw new NotSupportedException("Invalid ^!keys attribute (truncated record)");
        }

        var tag = data[offset];
        var length = (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
        offset += 4;
        if (offset + length > data.Length)
        {
          throw new NotSupportedException("Invalid ^!keys attribute (truncated record)");
        }

        records.Add(new KeyValuePair<byte, byte[]>(tag, data.CopySubArray(length, offset)));
        offset += length;
      }

      return new KeysAttribute(records);
    }

    public byte[] Serialize(byte[] masterKey)
    {
      var generation = new[] { (byte)(Generation >> 24), (byte)(Generation >> 16), (byte)(Generation >> 8), (byte)Generation };
      var shareKeys = ShareKeys.SelectMany(x => x.Serialize()).ToArray();

      var records = _records
        .Select(x => new KeyValuePair<byte, byte[]>(x.Key, x.Key == GenerationTag ? generation : x.Key == ShareKeysTag ? shareKeys : x.Value))
        .ToList();
      if (records.All(x => x.Key != ShareKeysTag))
      {
        records.Add(new KeyValuePair<byte, byte[]>(ShareKeysTag, shareKeys));
      }

      var data = new List<byte>();
      foreach (var record in records)
      {
        data.Add(record.Key);
        data.Add((byte)(record.Value.Length >> 16));
        data.Add((byte)(record.Value.Length >> 8));
        data.Add((byte)record.Value.Length);
        data.AddRange(record.Value);
      }

      var iv = Crypto.CreateAesKey().CopySubArray(AesGcmCipher.IvSize);

      var encryptedData = AesGcmCipher.Encrypt(DeriveKey(masterKey), iv, data.ToArray());

      var container = new byte[HeaderSize + iv.Length + encryptedData.Length];
      container[0] = ContainerVersion;
      Array.Copy(iv, 0, container, HeaderSize, iv.Length);
      Array.Copy(encryptedData, 0, container, HeaderSize + iv.Length, encryptedData.Length);

      return container;
    }

    private static byte[] DeriveKey(byte[] masterKey)
    {
      return Crypto.DeriveKey(masterKey, null, s_keyDerivationInfo, KeySize);
    }

    private static List<ShareKey> ParseShareKeys(byte[] data)
    {
      if (data.Length % ShareKeySize != 0)
      {
        throw new NotSupportedException("Invalid ^!keys attribute (share keys)");
      }

      var shareKeys = new List<ShareKey>();
      for (var offset = 0; offset < data.Length; offset += ShareKeySize)
      {
        shareKeys.Add(new ShareKey(
          data.CopySubArray(HandleSize, offset).ToBase64(),
          data.CopySubArray(KeySize, offset + HandleSize),
          data[offset + HandleSize + KeySize]));
      }

      return shareKeys;
    }

    private byte[] GetRecord(byte tag)
    {
      return _records.FirstOrDefault(x => x.Key == tag).Value;
    }

    internal class ShareKey
    {
      public const byte TrustedFlag = 0x01;
      public const byte InUseFlag = 0x02;

      public ShareKey(string nodeId, byte[] key, byte flags)
      {
        NodeId = nodeId;
        Key = key;
        Flags = flags;
      }

      public string NodeId { get; }

      public byte[] Key { get; }

      public byte Flags { get; set; }

      public IEnumerable<byte> Serialize()
      {
        return NodeId.FromBase64().Concat(Key).Concat(new[] { Flags });
      }
    }
  }
}
