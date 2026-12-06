namespace CG.Web.MegaApiClient.Tests
{
  using System.Linq;
  using Xunit;

  public class UploadChunksTests
  {
    private const long Megabyte = 1024 * 1024;
    private const long Gigabyte = 1024 * Megabyte;

    [Theory]
    [InlineData(10 * Megabyte, -1, 1)]
    [InlineData(10 * Megabyte, 1024 * 1024, 10)]
    [InlineData(10 * Megabyte, 4 * 1024 * 1024, 3)]
    [InlineData(3 * Gigabyte, -1, 3)]
    [InlineData(3 * Gigabyte, int.MaxValue, 3)]
    public void ComputeChunksSizesToUpload_PacksTheChunks(long streamLength, int chunksPackSize, int expectedUploads)
    {
      var chunksPositions = Enumerable.Range(0, (int)(streamLength / Megabyte)).Select(x => x * Megabyte).ToArray();

      var sizes = MegaApiClient.ComputeChunksSizesToUpload(chunksPositions, streamLength, chunksPackSize).ToArray();

      Assert.Equal(expectedUploads, sizes.Length);
      Assert.All(sizes, x => Assert.True(x > 0));
      Assert.Equal(streamLength, sizes.Sum(x => (long)x));
    }
  }
}
