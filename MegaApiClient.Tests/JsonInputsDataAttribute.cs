namespace CG.Web.MegaApiClient.Tests
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Reflection;
  using System.Threading.Tasks;
  using Context;
  using Xunit;
  using Xunit.Sdk;
  using Xunit.v3;

  public class JsonInputsDataAttribute : DataAttribute
  {
    private static readonly object s_jsonData;

    private readonly string[] _jsonPropertyNames;
    private readonly object[] _constantArguments;

    static JsonInputsDataAttribute()
    {
      s_jsonData = JsonInputs.Parse(AuthenticatedTestContext.InputsJson);
    }

    public JsonInputsDataAttribute(string jsonPropertyName)
      : this(null, new[] { jsonPropertyName })
    {
    }

    public JsonInputsDataAttribute(params string[] jsonPropertyNames)
      : this(null, jsonPropertyNames)
    {
    }

    public JsonInputsDataAttribute(object[] constantArguments, string[] jsonPropertyNames)
    {
      _constantArguments = constantArguments ?? Array.Empty<object>();
      _jsonPropertyNames = jsonPropertyNames;
    }

    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
    {
      var data = _constantArguments.Concat(_jsonPropertyNames.Select(x => x == null ? null : x == string.Empty ? string.Empty : GetValue(x)));

      return new ValueTask<IReadOnlyCollection<ITheoryDataRow>>(new[] { ConvertDataRow(data.ToArray()) });
    }

    public override bool SupportsDiscoveryEnumeration()
    {
      return true;
    }

    private static object GetValue(string jsonPropertyName)
    {
      var value = s_jsonData;
      var parts = jsonPropertyName.Split('.');
      foreach (var part in parts)
      {
        if (!(value is IDictionary<string, object> properties) || !properties.TryGetValue(part, out value) || value == null)
        {
          throw new ArgumentException($"Property '{jsonPropertyName}' not found in JSON file.");
        }
      }

      return value;
    }
  }
}
