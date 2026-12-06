namespace CG.Web.MegaApiClient.Tests
{
  using System.Linq;
  using System.Numerics;
  using System.Security.Cryptography;
  using CG.Web.MegaApiClient.Cryptography;
  using Xunit;

  public class CryptoTests
  {
    [Theory]
    [InlineData(new byte[] { 1 })]
    [InlineData(new byte[] { 0x7F, 0, 1 })]
    [InlineData(new byte[] { 0x80, 0, 1 })]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })]
    public void RsaDecrypt_EncryptedData_ReturnsData(byte[] data)
    {
      using var rsa = RSA.Create(2048);
      var parameters = rsa.ExportParameters(true);
      var encryptedData = BigInteger.ModPow(
        new BigInteger(data, isUnsigned: true, isBigEndian: true),
        new BigInteger(parameters.Exponent, isUnsigned: true, isBigEndian: true),
        new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true)).ToByteArray(isUnsigned: true, isBigEndian: true);

      var result = Crypto.RsaDecrypt(
        ToMPINumber(encryptedData).FromMPINumber(),
        ToMPINumber(parameters.P).FromMPINumber(),
        ToMPINumber(parameters.Q).FromMPINumber(),
        ToMPINumber(parameters.D).FromMPINumber());

      Assert.Equal(data, result);
    }

    private static byte[] ToMPINumber(byte[] data)
    {
      var bitsLength = data.Length * 8;

      return new[] { (byte)(bitsLength >> 8), (byte)bitsLength }.Concat(data).ToArray();
    }
  }
}
