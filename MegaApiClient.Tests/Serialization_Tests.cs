namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Linq;
  using System.Text.Json;
  using CG.Web.MegaApiClient.Serialization;
  using Xunit;

  public class SerializationTests
  {
    public static TheoryData<Type> RequestTypes()
    {
      var types = typeof(RequestBase).Assembly
        .GetTypes()
        .Where(x => typeof(RequestBase).IsAssignableFrom(x) && !x.IsAbstract);

      return new TheoryData<Type>(types);
    }

    [Theory]
    [MemberData(nameof(RequestTypes))]
    public void Request_Type_IsKnownByTheSerializer(Type requestType)
    {
      Assert.NotNull(MegaJsonContext.Instance.GetTypeInfo(requestType));
    }

    [Fact]
    public void Request_ConstantProperties_AreSerialized()
    {
      Assert.Equal("{\"a\":\"uq\",\"strg\":1,\"xfer\":0,\"pro\":0}", Serialize(new AccountInformationRequest()));
      Assert.Equal("{\"a\":\"usl\",\"x\":1}", Serialize(new SessionHistoryRequest()));
      Assert.Equal("{\"a\":\"g\",\"g\":1,\"p\":\"id\"}", Serialize(new DownloadUrlRequestFromId("id")));
      Assert.Equal("{\"a\":\"ufa\",\"ssl\":2,\"r\":1,\"fah\":\"handle\"}", Serialize(new DownloadFileAttributeRequest("handle")));
    }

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

    private static string Serialize(RequestBase request)
    {
      return JsonSerializer.Serialize(request, request.GetType(), MegaJsonContext.Instance);
    }
  }
}
