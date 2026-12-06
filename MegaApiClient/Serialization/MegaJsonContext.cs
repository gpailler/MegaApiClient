namespace CG.Web.MegaApiClient.Serialization
{
  using System.Text.Encodings.Web;
  using System.Text.Json;
  using System.Text.Json.Serialization;

  /// <summary>
  /// Serialization metadata generated at compile time (no reflection is needed at run time)
  /// </summary>
  [JsonSerializable(typeof(AccountInformationRequest))]
  [JsonSerializable(typeof(AnonymousLoginRequest))]
  [JsonSerializable(typeof(CreateNodeRequest))]
  [JsonSerializable(typeof(DeleteRequest))]
  [JsonSerializable(typeof(DownloadFileAttributeRequest))]
  [JsonSerializable(typeof(DownloadUrlRequest))]
  [JsonSerializable(typeof(DownloadUrlRequestFromId))]
  [JsonSerializable(typeof(GetDownloadLinkRequest))]
  [JsonSerializable(typeof(GetNodesRequest))]
  [JsonSerializable(typeof(GetUserDataRequest))]
  [JsonSerializable(typeof(LoginRequest))]
  [JsonSerializable(typeof(LogoutRequest))]
  [JsonSerializable(typeof(MoveRequest))]
  [JsonSerializable(typeof(PreLoginRequest))]
  [JsonSerializable(typeof(RenameRequest))]
  [JsonSerializable(typeof(SessionHistoryRequest))]
  [JsonSerializable(typeof(ShareNodeRequest))]
  [JsonSerializable(typeof(UpdateKeysAttributeRequest))]
  [JsonSerializable(typeof(UploadUrlRequest))]
  [JsonSerializable(typeof(AccountInformationResponse))]
  [JsonSerializable(typeof(DownloadFileAttributeResponse))]
  [JsonSerializable(typeof(DownloadUrlResponse))]
  [JsonSerializable(typeof(GetNodesResponseData))]
  [JsonSerializable(typeof(GetUserDataResponse))]
  [JsonSerializable(typeof(LoginResponse))]
  [JsonSerializable(typeof(PreLoginResponse))]
  [JsonSerializable(typeof(SessionHistoryResponse))]
  [JsonSerializable(typeof(UpdateKeysAttributeResponse))]
  [JsonSerializable(typeof(UploadUrlResponse))]
  [JsonSerializable(typeof(Attributes))]
  internal partial class MegaJsonContext : JsonSerializerContext
  {
    // The characters are escaped as little as the serializer allows (see AttributesJson for the names
    // of the nodes) and the numbers sent as strings are accepted
    public static MegaJsonContext Instance { get; } = new MegaJsonContext(new JsonSerializerOptions
    {
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
      NumberHandling = JsonNumberHandling.AllowReadingFromString
    });
  }
}
