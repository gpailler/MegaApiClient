namespace CG.Web.MegaApiClient.Tests
{
  using CG.Web.MegaApiClient.Serialization;
  using Xunit;

  public class SerializationTests
  {
    [Fact]
    public void Attributes_NameWithUnicodeCharacters_IsNotEscaped()
    {
      // Ideographic space, non-breaking space, accentuated letter and emoji
      var name = "a" + (char)0x3000 + "b" + (char)0xA0 + (char)0xE9 + char.ConvertFromUtf32(0x1F600) + "<&'+>.txt";

      var json = AttributesJson.Serialize(new Attributes(name));

      Assert.Equal("{\"n\":\"" + name + "\"}", json);
      Assert.Equal(name, AttributesJson.Deserialize(json).Name);
    }

    [Fact]
    public void Attributes_NameWithMandatoryEscapes_IsEscaped()
    {
      var name = "a\"b\\c\td\\u00e9" + (char)0x2028 + (char)1;

      var json = AttributesJson.Serialize(new Attributes(name));

      Assert.Equal("{\"n\":\"a\\\"b\\\\c\\td\\\\u00e9\\u2028\\u0001\"}", json);
      Assert.Equal(name, AttributesJson.Deserialize(json).Name);
    }

    [Fact]
    public void Attributes_NameWithRawControlCharacters_IsDeserialized()
    {
      // Some Mega clients only escape the quotes and the backslashes
      var json = "{ \"n\" :\t\"a\tb\\\"\nc\\\\\",\n\"c\":null}";

      var attributes = AttributesJson.Deserialize(json);

      Assert.Equal("a\tb\"\nc\\", attributes.Name);
    }
  }
}
