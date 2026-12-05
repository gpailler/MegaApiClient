namespace CG.Web.MegaApiClient
{
  using System;
  using System.Linq;
  using System.Text.Json.Serialization;

  public partial class MegaApiClient : IMegaApiClient
  {
    private readonly Options _options;
    private readonly IWebClient _webClient;
    private string? _sessionId;
    private byte[]? _masterKey;
    private bool _authenticatedLogin;

    /// <summary>
    /// Instantiate a new <see cref="MegaApiClient" /> object with default <see cref="Options"/> and default <see cref="IWebClient"/>
    /// </summary>
    public MegaApiClient()
        : this(new Options(), new WebClient())
    {
    }

    /// <summary>
    /// Instantiate a new <see cref="MegaApiClient" /> object with custom <see cref="Options" /> and default <see cref="IWebClient"/>
    /// </summary>
    public MegaApiClient(Options options)
        : this(options, new WebClient())
    {
    }

    /// <summary>
    /// Instantiate a new <see cref="MegaApiClient" /> object with default <see cref="Options" /> and custom <see cref="IWebClient"/>
    /// </summary>
    public MegaApiClient(IWebClient webClient)
        : this(new Options(), webClient)
    {
    }

    /// <summary>
    /// Instantiate a new <see cref="MegaApiClient" /> object with custom <see cref="Options"/> and custom <see cref="IWebClient" />
    /// </summary>
    public MegaApiClient(Options options, IWebClient webClient)
    {
      _options = options ?? throw new ArgumentNullException(nameof(options));
      _webClient = webClient ?? throw new ArgumentNullException(nameof(webClient));
      _webClient.BufferSize = options.BufferSize;
    }

    public event EventHandler<ApiRequestFailedEventArgs>? ApiRequestFailed;

    public bool IsLoggedIn => _sessionId != null;

    private void EnsureLoggedIn()
    {
      if (_sessionId == null)
      {
        throw new NotSupportedException("Not logged in");
      }
    }

    private void EnsureLoggedOut()
    {
      if (_sessionId != null)
      {
        throw new NotSupportedException("Already logged in");
      }
    }

    public class AuthInfos
    {
      [JsonConstructor]
      public AuthInfos(string email, string hash, byte[] passwordAesKey, string? mfaKey = null)
      {
        Email = email;
        Hash = hash;
        PasswordAesKey = passwordAesKey;
        MFAKey = mfaKey;
      }

      public string Email { get; }

      public string Hash { get; }

      public byte[] PasswordAesKey { get; }

      public string? MFAKey { get; }
    }

    public class LogonSessionToken : IEquatable<LogonSessionToken>
    {
      public string SessionId { get; }

      public byte[] MasterKey { get; }

      [JsonConstructor]
      public LogonSessionToken(string sessionId, byte[] masterKey)
      {
        SessionId = sessionId;
        MasterKey = masterKey;
      }

      public bool Equals(LogonSessionToken? other)
      {
        if (other == null)
        {
          return false;
        }

        if (SessionId == null || other.SessionId == null || string.CompareOrdinal(SessionId, other.SessionId) != 0)
        {
          return false;
        }

        if (MasterKey == null || other.MasterKey == null || !Enumerable.SequenceEqual(MasterKey, other.MasterKey))
        {
          return false;
        }

        return true;
      }
    }
  }
}
