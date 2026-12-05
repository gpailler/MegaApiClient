namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.Globalization;
  using System.IO;
  using System.Linq;
  using System.Security.Cryptography;
  using System.Text.RegularExpressions;
  using System.Threading;
  using System.Threading.Tasks;
  using CG.Web.MegaApiClient.Cryptography;
  using System.Text.Json;
  using System.Text.Json.Serialization;
  using Serialization;

  public partial class MegaApiClient : IMegaApiClient
  {
    private static readonly Uri s_baseApiUri = new Uri("https://g.api.mega.co.nz/cs");
    private static readonly Uri s_baseUri = new Uri("https://mega.nz");

    private readonly Options _options;
    private readonly IWebClient _webClient;

    private const int FileBufferSize = 4096;

    private readonly SemaphoreSlim _apiRequestSemaphore = new SemaphoreSlim(1, 1);
    private readonly AsyncLocal<object> _apiRequestFailedFlow = new AsyncLocal<object>();
    private volatile object _apiRequestFailedHandlers;

    private Node _trashNode;
    private string _sessionId;
    private byte[] _masterKey;
    private uint _sequenceIndex = (uint)(uint.MaxValue * new Random().NextDouble());
    private bool _authenticatedLogin;

    #region Constructors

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

    #endregion

    #region Public API

    /// <summary>
    /// Generate authentication informations and store them in a serializable object to allow persistence
    /// </summary>
    /// <param name="email">email</param>
    /// <param name="password">password</param>
    /// <returns><see cref="AuthInfos" /> object containing encrypted data</returns>
    /// <exception cref="ArgumentNullException">email or password is null</exception>
    public Task<AuthInfos> GenerateAuthInfosAsync(string email, string password)
    {
      return GenerateAuthInfosAsync(email, password, null);
    }

    /// <summary>
    /// Generate authentication informations and store them in a serializable object to allow persistence
    /// </summary>
    /// <param name="email">email</param>
    /// <param name="password">password</param>
    /// <param name="mfaKey"></param>
    /// <returns><see cref="AuthInfos" /> object containing encrypted data</returns>
    /// <exception cref="ArgumentNullException">email or password is null</exception>
    public async Task<AuthInfos> GenerateAuthInfosAsync(string email, string password, string mfaKey)
    {
      if (string.IsNullOrEmpty(email))
      {
        throw new ArgumentNullException("email");
      }

      if (string.IsNullOrEmpty(password))
      {
        throw new ArgumentNullException("password");
      }

      // Prelogin to retrieve account version
      var preLoginRequest = new PreLoginRequest(email);
      var preLoginResponse = await RequestAsync<PreLoginResponse>(preLoginRequest).ConfigureAwait(false);

      if (preLoginResponse.Version == 2 && !string.IsNullOrEmpty(preLoginResponse.Salt))
      {
        // Mega uses a new way to hash password based on a salt sent by Mega during prelogin
        var saltBytes = preLoginResponse.Salt.FromBase64();
        var passwordBytes = password.ToBytesPassword();
        const int Iterations = 100000;

        var derivedKeyBytes = Crypto.DeriveKeyFromPassword(passwordBytes, saltBytes, Iterations, 32);

        // Derived key contains master key (0-16) and password hash (16-32)
        if (!string.IsNullOrEmpty(mfaKey))
        {
          return new AuthInfos(
            email,
            derivedKeyBytes.Skip(16).ToArray().ToBase64(),
            derivedKeyBytes.Take(16).ToArray(),
            mfaKey);
        }

        return new AuthInfos(
          email,
          derivedKeyBytes.Skip(16).ToArray().ToBase64(),
          derivedKeyBytes.Take(16).ToArray());
      }
      else if (preLoginResponse.Version == 1)
      {
        // Retrieve password as UTF8 byte array
        var passwordBytes = password.ToBytesPassword();

        // Encrypt password to use password as key for the hash
        var passwordAesKey = PrepareKey(passwordBytes);

        // Hash email and password to decrypt master key on Mega servers
        var hash = GenerateHash(email.ToLowerInvariant(), passwordAesKey);
        if (!string.IsNullOrEmpty(mfaKey))
        {
          return new AuthInfos(email, hash, passwordAesKey, mfaKey);
        }

        return new AuthInfos(email, hash, passwordAesKey);
      }
      else
      {
        throw new NotSupportedException("Version of account not supported");
      }
    }

    public event EventHandler<ApiRequestFailedEventArgs> ApiRequestFailed;

    public bool IsLoggedIn => _sessionId != null;

    /// <summary>
    /// Login to Mega.co.nz service using email/password credentials
    /// </summary>
    /// <param name="email">email</param>
    /// <param name="password">password</param>
    /// <param name="mfaKey"></param>
    /// <exception cref="ApiException">Service is not available or credentials are invalid</exception>
    /// <exception cref="ArgumentNullException">email or password is null</exception>
    /// <exception cref="NotSupportedException">Already logged in</exception>
    public async Task<LogonSessionToken> LoginAsync(string email, string password, string mfaKey = null)
    {
      var authInfos = await GenerateAuthInfosAsync(email, password, mfaKey).ConfigureAwait(false);

      return await LoginAsync(authInfos).ConfigureAwait(false);
    }

    /// <summary>
    /// Login to Mega.co.nz service using hashed credentials
    /// </summary>
    /// <param name="authInfos">Authentication informations generated by <see cref="GenerateAuthInfosAsync(string, string, string)"/> method</param>
    /// <exception cref="ApiException">Service is not available or authInfos is invalid</exception>
    /// <exception cref="ArgumentNullException">authInfos is null</exception>
    /// <exception cref="NotSupportedException">Already logged in</exception>
    public async Task<LogonSessionToken> LoginAsync(AuthInfos authInfos)
    {
      if (authInfos == null)
      {
        throw new ArgumentNullException("authInfos");
      }

      EnsureLoggedOut();
      _authenticatedLogin = true;

      // Request Mega Api
      LoginRequest request;
      if (!string.IsNullOrEmpty(authInfos.MFAKey))
      {
        request = new LoginRequest(authInfos.Email, authInfos.Hash, authInfos.MFAKey);
      }
      else
      {
        request = new LoginRequest(authInfos.Email, authInfos.Hash);
      }

      var response = await RequestAsync<LoginResponse>(request).ConfigureAwait(false);

      // Decrypt master key using our password key
      var cryptedMasterKey = response.MasterKey.FromBase64();
      _masterKey = Crypto.DecryptKey(cryptedMasterKey, authInfos.PasswordAesKey);

      // Decrypt RSA private key using decrypted master key
      var cryptedRsaPrivateKey = response.PrivateKey.FromBase64();
      var rsaPrivateKeyComponents = Crypto.GetRsaPrivateKeyComponents(cryptedRsaPrivateKey, _masterKey);

      // Decrypt session id
      var encryptedSid = response.SessionId.FromBase64();
      var sid = Crypto.RsaDecrypt(encryptedSid.FromMPINumber(), rsaPrivateKeyComponents[0], rsaPrivateKeyComponents[1], rsaPrivateKeyComponents[2]);

      // Session id contains only the first 43 bytes
      _sessionId = sid.Take(43).ToArray().ToBase64();

      return new LogonSessionToken(_sessionId, _masterKey);
    }

    /// <summary>
    /// Login to Mega.co.nz service using a session token returned by a previous login
    /// </summary>
    /// <param name="logonSessionToken">Session token</param>
    /// <exception cref="NotSupportedException">Already logged in</exception>
    public Task LoginAsync(LogonSessionToken logonSessionToken)
    {
      EnsureLoggedOut();
      _authenticatedLogin = true;

      _sessionId = logonSessionToken.SessionId;
      _masterKey = logonSessionToken.MasterKey;

      return Task.CompletedTask;
    }

    /// <summary>
    /// Login anonymously to Mega.co.nz service
    /// </summary>
    /// <exception cref="ApiException">Throws if service is not available</exception>
    public Task LoginAsync()
    {
      return LoginAnonymousAsync();
    }

    /// <summary>
    /// Login anonymously to Mega.co.nz service
    /// </summary>
    /// <exception cref="ApiException">Throws if service is not available</exception>
    public async Task LoginAnonymousAsync()
    {
      EnsureLoggedOut();
      _authenticatedLogin = false;

      var random = new Random();

      // Generate random master key
      _masterKey = new byte[16];
      random.NextBytes(_masterKey);

      // Generate a random password used to encrypt the master key
      var passwordAesKey = new byte[16];
      random.NextBytes(passwordAesKey);

      // Generate a random session challenge
      var sessionChallenge = new byte[16];
      random.NextBytes(sessionChallenge);

      var encryptedMasterKey = Crypto.EncryptAes(_masterKey, passwordAesKey);

      // Encrypt the session challenge with our generated master key
      var encryptedSessionChallenge = Crypto.EncryptAes(sessionChallenge, _masterKey);
      var encryptedSession = new byte[32];
      Array.Copy(sessionChallenge, 0, encryptedSession, 0, 16);
      Array.Copy(encryptedSessionChallenge, 0, encryptedSession, 16, encryptedSessionChallenge.Length);

      // Request Mega Api to obtain a temporary user handle
      var request = new AnonymousLoginRequest(encryptedMasterKey.ToBase64(), encryptedSession.ToBase64());
      var userHandle = await RequestAsync(request).ConfigureAwait(false);

      // Request Mega Api to retrieve our temporary session id
      var request2 = new LoginRequest(userHandle, null);
      var response2 = await RequestAsync<LoginResponse>(request2).ConfigureAwait(false);

      _sessionId = response2.TemporarySessionId;
    }

    /// <summary>
    /// Logout from Mega.co.nz service
    /// </summary>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    public async Task LogoutAsync()
    {
      EnsureLoggedIn();

      if (_authenticatedLogin == true)
      {
        await RequestAsync(new LogoutRequest()).ConfigureAwait(false);
      }

      // Reset values retrieved by Login methods
      _masterKey = null;
      _sessionId = null;
      ResetKeysAttribute();
    }

    /// <summary>
    /// Retrieve recovery key
    /// </summary>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    public Task<string> GetRecoveryKeyAsync()
    {
      EnsureLoggedIn();

      if (!_authenticatedLogin)
      {
        throw new NotSupportedException("Anonymous login is not supported");
      }

      return Task.FromResult(_masterKey.ToBase64());
    }

    /// <summary>
    /// Retrieve account (quota) information
    /// </summary>
    /// <returns>An object containing account information</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    public async Task<IAccountInformation> GetAccountInformationAsync()
    {
      EnsureLoggedIn();

      var request = new AccountInformationRequest();
      return await RequestAsync<AccountInformationResponse>(request).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieve session history
    /// </summary>
    /// <returns>A collection of sessions</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    public async Task<IEnumerable<ISession>> GetSessionsHistoryAsync()
    {
      EnsureLoggedIn();

      var request = new SessionHistoryRequest();
      return await RequestAsync<SessionHistoryResponse>(request).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieve all filesystem nodes
    /// </summary>
    /// <returns>Flat representation of all the filesystem nodes</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    public async Task<IEnumerable<INode>> GetNodesAsync()
    {
      EnsureLoggedIn();

      var response = await GetNodesWithShareKeysAsync().ConfigureAwait(false);

      var nodes = response.Nodes;
      if (_trashNode == null)
      {
        _trashNode = nodes.First(n => n.Type == NodeType.Trash);
      }

      return nodes.Distinct().OfType<INode>();
    }

    /// <summary>
    /// Retrieve children nodes of a parent node
    /// </summary>
    /// <returns>Flat representation of children nodes</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">Parent node is null</exception>
    public async Task<IEnumerable<INode>> GetNodesAsync(INode parent)
    {
      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.Where(n => n.ParentId == parent.Id);
    }

    /// <summary>
    /// Delete a node from the filesytem
    /// </summary>
    /// <remarks>
    /// You can only delete <see cref="NodeType.Directory" /> or <see cref="NodeType.File" /> node
    /// </remarks>
    /// <param name="node">Node to delete</param>
    /// <param name="moveToTrash">Moved to trash if true, Permanently deleted if false</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not a directory or a file</exception>
    public async Task DeleteAsync(INode node, bool moveToTrash = true)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      EnsureLoggedIn();

      if (moveToTrash)
      {
        await MoveAsync(node, _trashNode).ConfigureAwait(false);
      }
      else
      {
        await RequestAsync(new DeleteRequest(node)).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Create a folder on the filesytem
    /// </summary>
    /// <param name="name">Folder name</param>
    /// <param name="parent">Parent node to attach created folder</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">name or parent is null</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types are allowed expect <see cref="NodeType.File" />)</exception>
    public async Task<INode> CreateFolderAsync(string name, INode parent)
    {
      if (string.IsNullOrEmpty(name))
      {
        throw new ArgumentNullException("name");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (parent.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid parent node");
      }

      EnsureLoggedIn();

      var key = Crypto.CreateAesKey();
      var attributes = Crypto.EncryptAttributes(new Attributes(name), key);
      var encryptedKey = Crypto.EncryptAes(key, _masterKey);

      var request = CreateNodeRequest.CreateFolderNodeRequest(parent, attributes.ToBase64(), encryptedKey.ToBase64(), key);
      var response = GetNodesResponse.Deserialize(await RequestAsync(request).ConfigureAwait(false), _masterKey);
      return response.Nodes[0];
    }

    /// <summary>
    /// Retrieve an url to download specified node
    /// </summary>
    /// <param name="node">Node to retrieve the download link (only <see cref="NodeType.File" /> or <see cref="NodeType.Directory" /> can be downloaded)</param>
    /// <returns>Download link to retrieve the node with associated key</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> or <see cref="NodeType.Directory" /> can be downloaded)</exception>
    public async Task<Uri> GetDownloadLinkAsync(INode node)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.File && node.Type != NodeType.Directory)
      {
        throw new ArgumentException("Invalid node");
      }

      EnsureLoggedIn();

      byte[] shareKey = null;
      if (node.Type == NodeType.Directory)
      {
        // Request an export share on the node or we will receive an AccessDenied
        shareKey = await ShareNodeAsync(node).ConfigureAwait(false) ?? throw new InvalidOperationException("The share key of the node is not available");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      var request = new GetDownloadLinkRequest(node);
      var response = await RequestAsync<string>(request).ConfigureAwait(false);

      return new Uri(s_baseUri, string.Format(
          "/{0}/{1}#{2}",
          node.Type == NodeType.Directory ? "folder" : "file",
          response,
          (shareKey ?? nodeCrypto.FullKey).ToBase64()));
    }

    /// <summary>
    /// Download a specified node and save it to the specified file
    /// </summary>
    /// <param name="node">Node to download (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="outputFile">File to save the node to</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or outputFile is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task DownloadFileAsync(INode node, string outputFile, IProgress<double> progress = null, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (string.IsNullOrEmpty(outputFile))
      {
        throw new ArgumentNullException("outputFile");
      }

      using (var stream = await DownloadAsync(node, null, cancellationToken).ConfigureAwait(false))
      using (var progressionStream = new ProgressionStream(stream, progress, _options.ReportProgressChunkSize))
      {
        await SaveStreamAsync(progressionStream, outputFile, cancellationToken.GetValueOrDefault()).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Download a specified Uri from Mega and save it to the specified file
    /// </summary>
    /// <param name="uri">Uri to download</param>
    /// <param name="outputFile">File to save the Uri to</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri or outputFile is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task DownloadFileAsync(Uri uri, string outputFile, IProgress<double> progress = null, CancellationToken? cancellationToken = null)
    {
      if (uri == null)
      {
        throw new ArgumentNullException("uri");
      }

      if (string.IsNullOrEmpty(outputFile))
      {
        throw new ArgumentNullException("outputFile");
      }

      using (var stream = await DownloadAsync(uri, null, cancellationToken).ConfigureAwait(false))
      using (var progressionStream = new ProgressionStream(stream, progress, _options.ReportProgressChunkSize))
      {
        await SaveStreamAsync(progressionStream, outputFile, cancellationToken.GetValueOrDefault()).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Retrieve a Stream to download and decrypt the specified node
    /// </summary>
    /// <param name="node">Node to download (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task<Stream> DownloadAsync(INode node, IProgress<double> progress = null, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      EnsureLoggedIn();

      // Retrieve download URL
      var downloadRequest = node is PublicNode publicNode && publicNode.ParentId == null ? (RequestBase)new DownloadUrlRequestFromId(node.Id) : new DownloadUrlRequest(node);

      return await OpenDownloadStreamAsync(downloadRequest, nodeCrypto.Key, nodeCrypto.Iv, nodeCrypto.MetaMac, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieve a Stream to download and decrypt the specified Uri
    /// </summary>
    /// <param name="uri">Uri to download</param>
    /// <param name="progress">Progression of the download (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    /// <exception cref="DownloadException">Checksum is invalid. Downloaded data are corrupted</exception>
    public async Task<Stream> DownloadAsync(Uri uri, IProgress<double> progress = null, CancellationToken? cancellationToken = null)
    {
      if (uri == null)
      {
        throw new ArgumentNullException("uri");
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var id, out var iv, out var metaMac, out var key);

      // Retrieve download URL
      var downloadRequest = new DownloadUrlRequestFromId(id);

      return await OpenDownloadStreamAsync(downloadRequest, key, iv, metaMac, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieve public properties of a file from a specified Uri
    /// </summary>
    /// <param name="uri">Uri to retrive properties</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    public async Task<INode> GetNodeFromLinkAsync(Uri uri)
    {
      if (uri == null)
      {
        throw new ArgumentNullException(nameof(uri));
      }

      if (uri.AbsolutePath.StartsWith("/file/") == false)
      {
        throw new ArgumentException("Uri must be a valid file share starting with /file/. Use GetNodesFromLink() for folder share", nameof(uri));
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var id, out var iv, out var metaMac, out var key);

      // Retrieve attributes
      var downloadRequest = new DownloadUrlRequestFromId(id);
      var downloadResponse = await RequestAsync<DownloadUrlResponse>(downloadRequest).ConfigureAwait(false);

      return new PublicNode(new Node(id, downloadResponse, key, iv, metaMac), null);
    }

    /// <summary>
    /// Retrieve list of nodes from a specified Uri
    /// </summary>
    /// <param name="uri">Uri</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">uri is null</exception>
    /// <exception cref="ArgumentException">Uri is not valid (id and key are required)</exception>
    public async Task<IEnumerable<INode>> GetNodesFromLinkAsync(Uri uri)
    {
      if (uri == null)
      {
        throw new ArgumentNullException(nameof(uri));
      }

      if (uri.AbsolutePath.StartsWith("/folder/") == false)
      {
        throw new ArgumentException("Uri must be a valid folder share starting with /folder/. Use GetNodeFromLink() for file share", nameof(uri));
      }

      EnsureLoggedIn();

      GetPartsFromUri(uri, out var shareId, out _, out _, out var key);

      // Retrieve attributes
      var getNodesRequest = new GetNodesRequest(shareId);
      var json = await RequestAsync(getNodesRequest).ConfigureAwait(false);
      var getNodesResponse = GetNodesResponse.Deserialize(json, key, folderLink: true);

      return getNodesResponse.Nodes.Select(x => new PublicNode(x, shareId)).OfType<INode>();
    }

    /// <summary>
    /// Upload a file on Mega.co.nz and attach created node to selected parent
    /// </summary>
    /// <param name="filename">File to upload</param>
    /// <param name="parent">Node to attach the uploaded file (all types except <see cref="NodeType.File" /> are supported)</param>
    /// <param name="progress">Progression of the upload (in percent)</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <returns>Created node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">filename or parent is null</exception>
    /// <exception cref="FileNotFoundException">filename is not found</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> UploadFileAsync(string filename, INode parent, IProgress<double> progress = null, CancellationToken? cancellationToken = null)
    {
      if (string.IsNullOrEmpty(filename))
      {
        throw new ArgumentNullException("filename");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (!File.Exists(filename))
      {
        throw new FileNotFoundException(filename);
      }

      EnsureLoggedIn();

      var modificationDate = File.GetLastWriteTime(filename);
      using (var fileStream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read, FileBufferSize, useAsync: true))
      {
        return await UploadAsync(fileStream, Path.GetFileName(filename), parent, progress, modificationDate, cancellationToken).ConfigureAwait(false);
      }
    }

    /// <summary>
    /// Upload a stream on Mega.co.nz and attach created node to selected parent
    /// </summary>
    /// <param name="stream">Data to upload</param>
    /// <param name="name">Created node name</param>
    /// <param name="parent">Node to attach the uploaded file (all types except <see cref="NodeType.File" /> are supported)</param>
    /// <param name="progress">Progression of the upload (in percent)</param>
    /// <param name="modificationDate">Custom modification date stored in the Node attributes</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <returns>Created node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">stream or name or parent is null</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> UploadAsync(Stream stream, string name, INode parent, IProgress<double> progress = null, DateTime? modificationDate = null, CancellationToken? cancellationToken = null)
    {
      if (stream == null)
      {
        throw new ArgumentNullException("stream");
      }

      if (string.IsNullOrEmpty(name))
      {
        throw new ArgumentNullException("name");
      }

      if (parent == null)
      {
        throw new ArgumentNullException("parent");
      }

      if (parent.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid parent node");
      }

      if (parent is PublicNode)
      {
        throw new ApiException(ApiResultCode.AccessDenied);
      }

      EnsureLoggedIn();

      using (var progressionStream = new ProgressionStream(stream, progress, _options.ReportProgressChunkSize))
      {
        return await UploadCoreAsync(progressionStream, name, parent, modificationDate, cancellationToken).ConfigureAwait(false);
      }
    }

    private async Task<INode> UploadCoreAsync(Stream stream, string name, INode parent, DateTime? modificationDate, CancellationToken? cancellationToken)
    {
      var token = cancellationToken.GetValueOrDefault();
      if (cancellationToken.HasValue)
      {
        stream = new CancellableStream(stream, token);
      }

      var completionHandle = string.Empty;
      var attempt = 0;
      while (_options.ComputeApiRequestRetryWaitDelay(++attempt, out var retryDelay))
      {
        // Retrieve upload URL
        var uploadRequest = new UploadUrlRequest(stream.Length);
        var uploadResponse = await RequestAsync<UploadUrlResponse>(uploadRequest, token).ConfigureAwait(false);

        var apiResult = ApiResultCode.Ok;
        using (var encryptedStream = new MegaAesCtrStreamCrypter(stream))
        {
          long chunkStartPosition = 0;
          var chunksSizesToUpload = ComputeChunksSizesToUpload(encryptedStream.ChunksPositions, encryptedStream.Length).ToArray();
          Uri uri = null;
          for (var i = 0; i < chunksSizesToUpload.Length; i++)
          {
            completionHandle = string.Empty;

            var chunkSize = chunksSizesToUpload[i];
            var chunkBuffer = new byte[chunkSize];
            await encryptedStream.ReadAsync(chunkBuffer, 0, chunkSize, token).ConfigureAwait(false);

            using (var chunkStream = new MemoryStream(chunkBuffer))
            {
              uri = new Uri(uploadResponse.Url + "/" + chunkStartPosition);
              chunkStartPosition += chunkSize;
              try
              {
                completionHandle = await _webClient.PostRequestRawAsync(uri, chunkStream, token).ConfigureAwait(false);
                if (string.IsNullOrEmpty(completionHandle))
                {
                  apiResult = ApiResultCode.Ok;
                  continue;
                }

                if (completionHandle.FromBase64().Length != 27 && long.TryParse(completionHandle, out var retCode))
                {
                  apiResult = (ApiResultCode)retCode;
                  break;
                }
              }
              catch (Exception ex) when (!(ex is OperationCanceledException && token.IsCancellationRequested))
              {
                apiResult = ApiResultCode.RequestFailedRetry;
                ApiRequestFailed?.Invoke(this, new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiResult, ex));

                break;
              }
            }
          }

          if (apiResult != ApiResultCode.Ok)
          {
            ApiRequestFailed?.Invoke(this, new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiResult, completionHandle));

            if (apiResult == ApiResultCode.RequestFailedRetry || apiResult == ApiResultCode.RequestFailedPermanetly || apiResult == ApiResultCode.TooManyRequests)
            {
              // Restart upload from the beginning
              await Task.Delay(retryDelay, token).ConfigureAwait(false);

              // Reset steam position
              stream.Seek(0, SeekOrigin.Begin);

              continue;
            }

            throw new ApiException(apiResult);
          }

          // Encrypt attributes
          var cryptedAttributes = Crypto.EncryptAttributes(new Attributes(name, stream, modificationDate), encryptedStream.FileKey);

          // Compute the file key
          var fileKey = new byte[32];
          for (var i = 0; i < 8; i++)
          {
            fileKey[i] = (byte)(encryptedStream.FileKey[i] ^ encryptedStream.Iv[i]);
            fileKey[i + 16] = encryptedStream.Iv[i];
          }

          for (var i = 8; i < 16; i++)
          {
            fileKey[i] = (byte)(encryptedStream.FileKey[i] ^ encryptedStream.MetaMac[i - 8]);
            fileKey[i + 16] = encryptedStream.MetaMac[i - 8];
          }

          var encryptedKey = Crypto.EncryptKey(fileKey, _masterKey);

          var createNodeRequest = CreateNodeRequest.CreateFileNodeRequest(parent, cryptedAttributes.ToBase64(), encryptedKey.ToBase64(), fileKey, completionHandle);
          var createNodeResponse = GetNodesResponse.Deserialize(await RequestAsync(createNodeRequest, token).ConfigureAwait(false), _masterKey);
          return createNodeResponse.Nodes[0];
        }
      }

      throw new UploadException(completionHandle);
    }

    /// <summary>
    /// Change node parent
    /// </summary>
    /// <param name="sourceNode">Node to move</param>
    /// <param name="destinationParentNode">New parent</param>
    /// <returns>Moved node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or destinationParentNode is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.Directory" /> and <see cref="NodeType.File" /> are supported)</exception>
    /// <exception cref="ArgumentException">parent is not valid (all types except <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> MoveAsync(INode sourceNode, INode destinationParentNode)
    {
      var node = sourceNode;
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (destinationParentNode == null)
      {
        throw new ArgumentNullException("destinationParentNode");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      if (destinationParentNode.Type == NodeType.File)
      {
        throw new ArgumentException("Invalid destination parent node");
      }

      EnsureLoggedIn();

      await RequestAsync(new MoveRequest(node, destinationParentNode)).ConfigureAwait(false);
      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.First(n => n.Equals(node));
    }

    /// <summary>
    /// Change node name
    /// </summary>
    /// <param name="sourceNode">Node to rename</param>
    /// <param name="newName">New name</param>
    /// <returns>Renamed node</returns>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or newName is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.Directory" /> and <see cref="NodeType.File" /> are supported)</exception>
    public async Task<INode> RenameAsync(INode sourceNode, string newName)
    {
      var node = sourceNode;
      if (node == null)
      {
        throw new ArgumentNullException("node");
      }

      if (node.Type != NodeType.Directory && node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node type");
      }

      if (string.IsNullOrEmpty(newName))
      {
        throw new ArgumentNullException("newName");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      EnsureLoggedIn();

      var encryptedAttributes = Crypto.EncryptAttributes(new Attributes(newName, ((Node)node).Attributes), nodeCrypto.Key);
      await RequestAsync(new RenameRequest(node, encryptedAttributes.ToBase64())).ConfigureAwait(false);
      var nodes = await GetNodesAsync().ConfigureAwait(false);

      return nodes.First(n => n.Equals(node));
    }

    /// <summary>
    /// Download thumbnail from file attributes (or return null if thumbnail is not available)
    /// </summary>
    /// <param name="node">Node to download the thumbnail from (only <see cref="NodeType.File" /> can be downloaded)</param>
    /// <param name="fileAttributeType">File attribute type to retrieve</param>
    /// <param name="cancellationToken">CancellationToken used to cancel the action</param>
    /// <exception cref="NotSupportedException">Not logged in</exception>
    /// <exception cref="ApiException">Mega.co.nz service reports an error</exception>
    /// <exception cref="ArgumentNullException">node or outputFile is null</exception>
    /// <exception cref="ArgumentException">node is not valid (only <see cref="NodeType.File" /> can be downloaded)</exception>
    /// <exception cref="InvalidOperationException">file attribute data is invalid</exception>
    public async Task<Stream> DownloadFileAttributeAsync(INode node, FileAttributeType fileAttributeType, CancellationToken? cancellationToken = null)
    {
      if (node == null)
      {
        throw new ArgumentNullException(nameof(node));
      }

      if (node.Type != NodeType.File)
      {
        throw new ArgumentException("Invalid node");
      }

      if (!(node is INodeCrypto nodeCrypto))
      {
        throw new ArgumentException("node must implement INodeCrypto");
      }

      EnsureLoggedIn();

      var fileAttribute = node.FileAttributes.FirstOrDefault(_ => _.Type == fileAttributeType);
      if (fileAttribute == null)
      {
        return null;
      }

      var token = cancellationToken.GetValueOrDefault();
      var downloadRequest = new DownloadFileAttributeRequest(fileAttribute.Handle);
      var downloadResponse = await RequestAsync<DownloadFileAttributeResponse>(downloadRequest, token).ConfigureAwait(false);

      var fileAttributeHandle = fileAttribute.Handle.FromBase64();
      using (var stream = await _webClient.PostRequestRawAsStreamAsync(new Uri(downloadResponse.Url + "/0"), new MemoryStream(fileAttributeHandle), token).ConfigureAwait(false))
      {
        using (var memoryStream = new MemoryStream())
        {
          await stream.CopyToAsync(memoryStream, _options.BufferSize, token).ConfigureAwait(false);
          memoryStream.Position = 0;

          const int DataOffset = 12; // handle (8) + position (4)
          var data = memoryStream.ToArray();
          var dataHandle = data.CopySubArray(8, 0);
          if (!dataHandle.SequenceEqual(fileAttributeHandle))
          {
            throw new InvalidOperationException($"File attribute handle mismatch ({fileAttribute.Handle} requested but {dataHandle.ToBase64()} received)");
          }

          var dataSize = BitConverter.ToUInt32(data.CopySubArray(4, 8), 0);
          if (dataSize != data.Length - DataOffset)
          {
            throw new InvalidOperationException($"File attribute size mismatch ({dataSize} expected but {data.Length - DataOffset} received)");
          }

          data = data.CopySubArray(data.Length - DataOffset, DataOffset);
          Stream resultStream = new MemoryStream(Crypto.DecryptAes(data, nodeCrypto.Key));
          if (cancellationToken.HasValue)
          {
            resultStream = new CancellableStream(resultStream, token);
          }

          return resultStream;
        }
      }
    }

    private async Task<Stream> OpenDownloadStreamAsync(RequestBase downloadRequest, byte[] key, byte[] iv, byte[] metaMac, IProgress<double> progress, CancellationToken? cancellationToken)
    {
      var token = cancellationToken.GetValueOrDefault();
      var downloadResponse = await RequestAsync<DownloadUrlResponse>(downloadRequest, token).ConfigureAwait(false);

      Stream dataStream = new BufferedStream(await _webClient.GetRequestRawAsync(new Uri(downloadResponse.Url), token).ConfigureAwait(false));

      Stream resultStream = new MegaAesCtrStreamDecrypter(dataStream, downloadResponse.Size, key, iv, metaMac);

      if (cancellationToken.HasValue)
      {
        resultStream = new CancellableStream(resultStream, token);
      }

      if (progress != null)
      {
        resultStream = new ProgressionStream(resultStream, progress, _options.ReportProgressChunkSize);
      }

      return resultStream;
    }

    #endregion

    #region Private static methods

    private static string GenerateHash(string email, byte[] passwordAesKey)
    {
      var emailBytes = email.ToBytes();
      var hash = new byte[16];

      // Compute email in 16 bytes array
      for (var i = 0; i < emailBytes.Length; i++)
      {
        hash[i % 16] ^= emailBytes[i];
      }

      // Encrypt hash using password key
      using (var encryptor = Crypto.CreateAesEncryptor(passwordAesKey))
      {
        for (var it = 0; it < 16384; it++)
        {
          hash = Crypto.EncryptAes(hash, encryptor);
        }
      }

      // Retrieve bytes 0-4 and 8-12 from the hash
      var result = new byte[8];
      Array.Copy(hash, 0, result, 0, 4);
      Array.Copy(hash, 8, result, 4, 4);

      return result.ToBase64();
    }

    private static byte[] PrepareKey(byte[] data)
    {
      var pkey = new byte[] { 0x93, 0xC4, 0x67, 0xE3, 0x7D, 0xB0, 0xC7, 0xA4, 0xD1, 0xBE, 0x3F, 0x81, 0x01, 0x52, 0xCB, 0x56 };

      for (var it = 0; it < 65536; it++)
      {
        for (var idx = 0; idx < data.Length; idx += 16)
        {
          // Pad the data to 16 bytes blocks
          var key = data.CopySubArray(16, idx);

          pkey = Crypto.EncryptAes(pkey, key);
        }
      }

      return pkey;
    }

    #endregion

    #region Web

    private Task<string> RequestAsync(RequestBase request, CancellationToken cancellationToken = default)
    {
      return RequestAsync<string>(request, cancellationToken);
    }

    private async Task<TResponse> RequestAsync<TResponse>(RequestBase request, CancellationToken cancellationToken = default)
            where TResponse : class
    {
      // A request sent by a handler of the ApiRequestFailed event runs inside the request
      // which failed: this one already owns the semaphore
      var failedFlow = _apiRequestFailedFlow.Value;
      if (!_options.SynchronizeApiRequests || (failedFlow != null && failedFlow == _apiRequestFailedHandlers))
      {
        return await RequestCoreAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
      }

      await _apiRequestSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
      try
      {
        return await RequestCoreAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
      }
      finally
      {
        _apiRequestSemaphore.Release();
      }
    }

    private async Task<TResponse> RequestCoreAsync<TResponse>(RequestBase request, CancellationToken cancellationToken)
        where TResponse : class
    {
      // Mega expects an array of requests
      var dataRequest = "[" + JsonSerializer.Serialize(request, request.GetType(), MegaJsonContext.Instance) + "]";
      var uri = GenerateUrl(request.QueryArguments);
      string data = null;
      var attempt = 0;
      var apiCode = ApiResultCode.Ok;
      string hashcash = null;
      var hashcashAttempts = 0;
      while (_options.ComputeApiRequestRetryWaitDelay(++attempt, out var retryDelay))
      {
        var dataResult = await _webClient.PostRequestJsonAsync(uri, dataRequest, hashcash, cancellationToken).ConfigureAwait(false);

        data = ParseResponse(dataResult, out var responseCode, out var challenge);
        if (responseCode != null)
        {
          apiCode = responseCode.Value;

          if (apiCode != ApiResultCode.Ok)
          {
            OnApiRequestFailed(new ApiRequestFailedEventArgs(uri, attempt, retryDelay, apiCode, dataResult));
          }

          if (apiCode == ApiResultCode.HashcashRequired)
          {
            if (++hashcashAttempts > MaxHashcashAttempts)
            {
              // Mega keeps rejecting the tokens
              throw new ApiException(apiCode);
            }

            hashcash = GenerateHashcashToken(challenge);
            attempt = 0;
            apiCode = ApiResultCode.Ok;
            continue;
          }

          if (apiCode == ApiResultCode.RequestFailedRetry)
          {
            await Task.Delay(retryDelay, cancellationToken).ConfigureAwait(false);
            continue;
          }

          if (apiCode != ApiResultCode.Ok)
          {
            throw new ApiException(apiCode);
          }
        }

        // The request succeeded (the code of a previous failed attempt must be discarded)
        apiCode = ApiResultCode.Ok;
        break;
      }

      if (apiCode != ApiResultCode.Ok)
      {
        throw new ApiException(apiCode);
      }

      return (typeof(TResponse) == typeof(string))
        ? data as TResponse
        : (TResponse)JsonSerializer.Deserialize(data, typeof(TResponse), MegaJsonContext.Instance);
    }

    private void OnApiRequestFailed(ApiRequestFailedEventArgs e)
    {
      var handlers = ApiRequestFailed;
      if (handlers == null)
      {
        return;
      }

      // The flow is inherited by the requests sent by the handlers (and by the tasks they start):
      // they only skip the semaphore while the handlers are running
      var previousFlow = _apiRequestFailedFlow.Value;
      var previousHandlers = _apiRequestFailedHandlers;
      _apiRequestFailedHandlers = _apiRequestFailedFlow.Value = new object();
      try
      {
        handlers(this, e);
      }
      finally
      {
        _apiRequestFailedHandlers = previousHandlers;
        _apiRequestFailedFlow.Value = previousFlow;
      }
    }

    /// <summary>
    /// Mega returns an error code (a number, or an array starting with a number)
    /// or an array containing the response of the request
    /// </summary>
    /// <param name="dataResult">Data returned by Mega</param>
    /// <param name="responseCode">The code returned by Mega, or null when a response is returned instead</param>
    /// <param name="hashcashChallenge">The challenge to solve when the code is <see cref="ApiResultCode.HashcashRequired" /></param>
    /// <returns>The serialized response of the request</returns>
    private static string ParseResponse(string dataResult, out ApiResultCode? responseCode, out string hashcashChallenge)
    {
      responseCode = ApiResultCode.RequestFailedRetry;
      hashcashChallenge = null;

      if (string.IsNullOrEmpty(dataResult))
      {
        return null;
      }

      using (var document = JsonDocument.Parse(dataResult))
      {
        var root = document.RootElement;
        switch (root.ValueKind)
        {
          case JsonValueKind.Null:
            return null;

          case JsonValueKind.Number:
            responseCode = (ApiResultCode)root.GetInt32();
            return root.GetRawText();

          case JsonValueKind.Array when root[0].ValueKind == JsonValueKind.Number:
            responseCode = (ApiResultCode)root[0].GetInt32();
            if (responseCode == ApiResultCode.HashcashRequired)
            {
              hashcashChallenge = root[1].GetString();
            }

            return root[0].GetRawText();

          default:
            responseCode = null;
            var response = root[0];

            // A response made of a single string is returned without its quotes
            return response.ValueKind == JsonValueKind.String ? response.GetString() : response.GetRawText();
        }
      }
    }

    private Uri GenerateUrl(Dictionary<string, string> queryArguments)
    {
      var query = new Dictionary<string, string>(queryArguments)
      {
        ["id"] = (_sequenceIndex++ % uint.MaxValue).ToString(CultureInfo.InvariantCulture),
        ["ak"] = _options.ApplicationKey
      };

      if (!string.IsNullOrEmpty(_sessionId))
      {
        query["sid"] = _sessionId;
      }

      var builder = new UriBuilder(s_baseApiUri);
      var arguments = "";
      foreach (var item in query)
      {
        arguments = arguments + item.Key + "=" + item.Value + "&";
      }

      arguments = arguments.Substring(0, arguments.Length - 1);

      builder.Query = arguments;
      return builder.Uri;
    }

    private async Task SaveStreamAsync(Stream stream, string outputFile, CancellationToken cancellationToken)
    {
      using (var fs = new FileStream(outputFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read, FileBufferSize, useAsync: true))
      {
        await stream.CopyToAsync(fs, _options.BufferSize, cancellationToken).ConfigureAwait(false);
      }
    }

    #endregion

    #region Private methods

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

    private void GetPartsFromUri(Uri uri, out string id, out byte[] iv, out byte[] metaMac, out byte[] key)
    {
      if (!TryGetPartsFromUri(uri, out id, out var decryptedKey, out var isFolder)
          && !TryGetPartsFromLegacyUri(uri, out id, out decryptedKey, out isFolder))
      {
        throw new ArgumentException(string.Format("Invalid uri. Unable to extract Id and Key from the uri {0}", uri));
      }

      if (isFolder)
      {
        iv = null;
        metaMac = null;
        key = decryptedKey;
      }
      else
      {
        Crypto.GetPartsFromDecryptedKey(decryptedKey, out iv, out metaMac, out key);
      }
    }

    private bool TryGetPartsFromUri(Uri uri, out string id, out byte[] decryptedKey, out bool isFolder)
    {
      var uriRegex = new Regex(@"/(?<type>(file|folder))/(?<id>[^#]+)#(?<key>[^$/]+)");
      var match = uriRegex.Match(uri.PathAndQuery + uri.Fragment);
      if (match.Success)
      {
        id = match.Groups["id"].Value;
        decryptedKey = match.Groups["key"].Value.FromBase64();
        isFolder = match.Groups["type"].Value == "folder";
        return true;
      }
      else
      {
        id = null;
        decryptedKey = null;
        isFolder = default;
        return false;
      }
    }

    private bool TryGetPartsFromLegacyUri(Uri uri, out string id, out byte[] decryptedKey, out bool isFolder)
    {
      var uriRegex = new Regex(@"#(?<type>F?)!(?<id>[^!]+)!(?<key>[^$!\?]+)");
      var match = uriRegex.Match(uri.Fragment);
      if (match.Success)
      {
        id = match.Groups["id"].Value;
        decryptedKey = match.Groups["key"].Value.FromBase64();
        isFolder = match.Groups["type"].Value == "F";
        return true;
      }
      else
      {
        id = null;
        decryptedKey = null;
        isFolder = default;
        return false;
      }
    }

    private IEnumerable<int> ComputeChunksSizesToUpload(long[] chunksPositions, long streamLength)
    {
      for (var i = 0; i < chunksPositions.Length; i++)
      {
        var currentChunkPosition = chunksPositions[i];
        var nextChunkPosition = i == chunksPositions.Length - 1
          ? streamLength
          : chunksPositions[i + 1];

        // Pack multiple chunks in a single upload
        while (((int)(nextChunkPosition - currentChunkPosition) < _options.ChunksPackSize || _options.ChunksPackSize == -1) && i < chunksPositions.Length - 1)
        {
          i++;
          nextChunkPosition = i == chunksPositions.Length - 1
            ? streamLength
            : chunksPositions[i + 1];
        }

        yield return (int)(nextChunkPosition - currentChunkPosition);
      }
    }

    private const int MaxHashcashAttempts = 3;

    private static string GenerateHashcashToken(string challenge)
    {
      var parts = challenge.Split(':');
      if (parts.Length < 4)
      {
        throw new ArgumentException("Invalid challenge format");
      }

      var version = int.Parse(parts[0]);
      if (version != 1)
      {
        throw new ArgumentException("Hashcash challenge is not version 1");
      }

      var easiness = int.Parse(parts[1]);
      var tokenStr = parts[3];

      var baseVal = ((easiness & 63) << 1) + 1;
      var shifts = (easiness >> 6) * 7 + 3;
      var threshold = baseVal << shifts;

      var token = tokenStr.FromBase64();

      var iterations = 262144;
      var chunkSize = 48;
      var prefixSize = 4;
      var totalSize = prefixSize + iterations * chunkSize;

      var buffer = new byte[totalSize];

      for (var i = 0; i < iterations; i++)
      {
        for (var j = 0; j < chunkSize; j++)
        {
          buffer[prefixSize + i * chunkSize + j] = token[j];
        }
      }

      using (var sha256 = SHA256.Create())
      {
        while (true)
        {
          var hash = sha256.ComputeHash(buffer);

          // First 4 bytes of the hash as a big-endian unsigned integer (independent of host endianness)
          var hashPrefix = ((uint)hash[0] << 24) | ((uint)hash[1] << 16) | ((uint)hash[2] << 8) | hash[3];

          if (hashPrefix <= threshold)
          {
            var prefix = SubArray(buffer, 0, 4).ToBase64();
            return $"1:{tokenStr}:{prefix}";
          }

          var j = 0;
          while (true)
          {
            buffer[j]++;
            if (buffer[j++] != 0)
            {
              break;
            }
          }
        }
      }
    }

    private static byte[] SubArray(byte[] data, int index, int length)
    {
      var result = new byte[length];
      for (var i = 0; i < length; i++)
      {
        result[i] = data[index + i];
      }

      return result;
    }

    #endregion

    #region AuthInfos

    public class AuthInfos
    {
      [JsonConstructor]
      public AuthInfos(string email, string hash, byte[] passwordAesKey, string mfaKey = null)
      {
        Email = email;
        Hash = hash;
        PasswordAesKey = passwordAesKey;
        MFAKey = mfaKey;
      }

      public string Email { get; }

      public string Hash { get; }

      public byte[] PasswordAesKey { get; }

      public string MFAKey { get; }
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

      public bool Equals(LogonSessionToken other)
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

    #endregion

  }
}
