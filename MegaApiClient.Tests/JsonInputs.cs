namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Collections.Generic;
  using System.Dynamic;
  using System.Globalization;
  using System.Linq;
  using System.Text.Json;
  using System.Text.RegularExpressions;

  /// <summary>
  /// Converts the JSON inputs of the tests to plain .NET objects
  /// (objects are expandos, numbers are longs and ISO 8601 strings are dates)
  /// </summary>
  internal static class JsonInputs
  {
    private static readonly Regex s_dateRegex = new Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}");

    public static object Parse(string json)
    {
      using var document = JsonDocument.Parse(json);

      return ToObject(document.RootElement);
    }

    private static object ToObject(JsonElement element)
    {
      switch (element.ValueKind)
      {
        case JsonValueKind.Object:
          IDictionary<string, object> expando = new ExpandoObject();
          foreach (var property in element.EnumerateObject())
          {
            expando[property.Name] = ToObject(property.Value);
          }

          return expando;

        case JsonValueKind.Array:
          return element.EnumerateArray().Select(ToObject).ToList();

        case JsonValueKind.String:
          var value = element.GetString();
          return s_dateRegex.IsMatch(value)
            ? DateTimeOffset.Parse(value, CultureInfo.InvariantCulture).LocalDateTime
            : value;

        case JsonValueKind.Number:
          return element.TryGetInt64(out var number) ? (object)number : element.GetDouble();

        case JsonValueKind.True:
        case JsonValueKind.False:
          return element.GetBoolean();

        default:
          return null;
      }
    }
  }
}
