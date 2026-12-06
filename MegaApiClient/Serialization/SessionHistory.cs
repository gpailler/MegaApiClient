
namespace CG.Web.MegaApiClient.Serialization
{
  using System;
  using System.Collections.ObjectModel;
  using System.Linq;
  using System.Net;
  using System.Text.Json;
  using System.Text.Json.Serialization;

  internal class SessionHistoryRequest : RequestBase
  {
    public SessionHistoryRequest()
      : base("usl")
    {
    }

    [JsonPropertyName("x")]
    public int LoadSessionIds { get; } = 1;
  }

  [JsonConverter(typeof(SessionHistoryConverter))]
  internal class SessionHistoryResponse : Collection<ISession>
  {
    internal class SessionHistoryConverter : JsonConverter<SessionHistoryResponse>
    {
      public override SessionHistoryResponse Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
      {
        var response = new SessionHistoryResponse();

        using (var document = JsonDocument.ParseValue(ref reader))
        {
          foreach (var sessionArray in document.RootElement.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Array))
          {
            response.Add(new Session(sessionArray));
          }
        }

        return response;
      }

      public override void Write(Utf8JsonWriter writer, SessionHistoryResponse value, JsonSerializerOptions options)
      {
        throw new NotSupportedException();
      }

      private class Session : ISession
      {
        public Session(JsonElement array)
        {
          try
          {
            LoginTime = array[0].GetInt64().ToDateTime();
            LastSeenTime = array[1].GetInt64().ToDateTime();
            Client = array[2].GetString();
            IpAddress = IPAddress.Parse(array[3].GetString()!);
            Country = array[4].GetString();
            SessionId = array[6].GetString();

            if (array[5].GetInt64() == 1)
            {
              Status |= SessionStatus.Current;
            }

            if (array[7].GetInt64() == 1)
            {
              Status |= SessionStatus.Active;
            }

            if (Status == SessionStatus.Undefined)
            {
              Status = SessionStatus.Expired;
            }
          }
          catch (Exception ex)
          {
            Client = "Deserialization error: " + ex.Message;
          }
        }

        public string? Client { get; private set; }

        public IPAddress? IpAddress { get; private set; }

        public string? Country { get; private set; }

        public DateTime LoginTime { get; private set; }

        public DateTime LastSeenTime { get; private set; }

        public SessionStatus Status { get; private set; }

        public string? SessionId { get; private set; }
      }
    }
  }
}
