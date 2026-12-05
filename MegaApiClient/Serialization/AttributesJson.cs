namespace CG.Web.MegaApiClient.Serialization
{
  using System.Globalization;
  using System.Text;
  using System.Text.Json;

  /// <summary>
  /// JSON of the attributes of a node, shared with the other Mega clients:
  /// the escaping rules of System.Text.Json are stricter than the ones they use
  /// </summary>
  internal static class AttributesJson
  {
    /// <summary>
    /// System.Text.Json escapes characters which are valid in a JSON string (emoji, ideographic space...)
    /// They are written unescaped, as the other Mega clients do
    /// </summary>
    public static string Serialize(Attributes attributes)
    {
      var json = JsonSerializer.Serialize(attributes, MegaJsonContext.Instance.Attributes);
      var result = new StringBuilder(json.Length);
      for (var i = 0; i < json.Length; i++)
      {
        if (json[i] != '\\')
        {
          result.Append(json[i]);
          continue;
        }

        // A backslash is always followed by the escaped character
        var escaped = json[i + 1];
        if (escaped == 'u')
        {
          var character = (char)ushort.Parse(json.Substring(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
          if (!MustBeEscaped(character))
          {
            result.Append(character);
            i += 5;
            continue;
          }
        }

        result.Append('\\').Append(escaped);
        i++;
      }

      return result.ToString();
    }

    /// <summary>
    /// Some Mega clients do not escape the control characters (tab, line feed...) of a name
    /// and System.Text.Json rejects them
    /// </summary>
    public static Attributes? Deserialize(string json)
    {
      return JsonSerializer.Deserialize(EscapeControlCharacters(json), MegaJsonContext.Instance.Attributes);
    }

    private static bool MustBeEscaped(char character)
    {
      // The line separators are escaped as the previous serializer did
      return character < 0x20
        || character == 0x22
        || character == 0x5C
        || character == 0x85
        || character == 0x2028
        || character == 0x2029;
    }

    private static string EscapeControlCharacters(string json)
    {
      StringBuilder? result = null;
      var inString = false;
      for (var i = 0; i < json.Length; i++)
      {
        var character = json[i];
        if (inString && character < ' ')
        {
          result ??= new StringBuilder(json, 0, i, json.Length + 16);
          result.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
          continue;
        }

        if (character == '"')
        {
          inString = !inString;
        }
        else if (character == '\\' && inString && i + 1 < json.Length)
        {
          // Escaped character (it may be a quote)
          result?.Append(character);
          character = json[++i];
        }

        result?.Append(character);
      }

      return result?.ToString() ?? json;
    }
  }
}
