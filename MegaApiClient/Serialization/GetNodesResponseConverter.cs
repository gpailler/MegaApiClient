namespace CG.Web.MegaApiClient.Serialization
{
  using System;
  using System.Collections.Generic;
  using Newtonsoft.Json;
  using Newtonsoft.Json.Linq;

  internal class GetNodesResponseConverter : JsonConverter
  {
    private readonly byte[] _masterKey;
    private readonly IEnumerable<SharedKey> _additionalSharedKeys;
    private readonly bool _folderLink;

    /// <param name="masterKey">Master key of the account, or key of the folder link</param>
    /// <param name="additionalSharedKeys">Share keys not returned with the nodes (or null)</param>
    /// <param name="folderLink">The nodes are those of a folder link</param>
    public GetNodesResponseConverter(byte[] masterKey, IEnumerable<SharedKey> additionalSharedKeys = null, bool folderLink = false)
    {
      _masterKey = masterKey;
      _additionalSharedKeys = additionalSharedKeys;
      _folderLink = folderLink;
    }

    public override bool CanConvert(Type objectType)
    {
      return typeof(GetNodesResponse) == objectType;
    }

    public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
    {
      if (reader.TokenType == JsonToken.Null)
      {
        return null;
      }

      var jObject = JObject.Load(reader);

      var target = new GetNodesResponse(_masterKey, _additionalSharedKeys, _folderLink);

      var jObjectReader = jObject.CreateReader();
      jObjectReader.Culture = reader.Culture;
      jObjectReader.DateFormatString = reader.DateFormatString;
      jObjectReader.DateParseHandling = reader.DateParseHandling;
      jObjectReader.DateTimeZoneHandling = reader.DateTimeZoneHandling;
      jObjectReader.FloatParseHandling = reader.FloatParseHandling;
      jObjectReader.MaxDepth = reader.MaxDepth;
      jObjectReader.SupportMultipleContent = reader.SupportMultipleContent;
      serializer.Populate(jObjectReader, target);

      return target;
    }

    public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
    {
      throw new NotSupportedException();
    }
  }
}
