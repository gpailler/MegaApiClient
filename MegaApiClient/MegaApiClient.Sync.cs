namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.IO;
  using System.Threading;

  /// <content>
  /// Synchronous methods: each one blocks the calling thread until its asynchronous counterpart completes
  /// </content>
  public partial class MegaApiClient
  {
    /// <inheritdoc cref="GenerateAuthInfosAsync(string, string, string)" />
    public AuthInfos GenerateAuthInfos(string email, string password, string? mfaKey = null)
    {
      return GenerateAuthInfosAsync(email, password, mfaKey).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAsync(string, string, string)" />
    public LogonSessionToken Login(string email, string password)
    {
      return LoginAsync(email, password).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAsync(string, string, string)" />
    public LogonSessionToken Login(string email, string password, string mfaKey)
    {
      return LoginAsync(email, password, mfaKey).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAsync(AuthInfos)" />
    public LogonSessionToken Login(AuthInfos authInfos)
    {
      return LoginAsync(authInfos).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAsync(LogonSessionToken)" />
    public void Login(LogonSessionToken logonSessionToken)
    {
      LoginAsync(logonSessionToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAsync()" />
    public void Login()
    {
      LoginAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LoginAnonymousAsync" />
    public void LoginAnonymous()
    {
      LoginAnonymousAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="LogoutAsync" />
    public void Logout()
    {
      LogoutAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetRecoveryKeyAsync" />
    public string GetRecoveryKey()
    {
      return GetRecoveryKeyAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetAccountInformationAsync" />
    public IAccountInformation GetAccountInformation()
    {
      return GetAccountInformationAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetSessionsHistoryAsync" />
    public IEnumerable<ISession> GetSessionsHistory()
    {
      return GetSessionsHistoryAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetNodesAsync()" />
    public IEnumerable<INode> GetNodes()
    {
      return GetNodesAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetNodesAsync(INode)" />
    public IEnumerable<INode> GetNodes(INode parent)
    {
      return GetNodesAsync(parent).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DeleteAsync" />
    public void Delete(INode node, bool moveToTrash = true)
    {
      DeleteAsync(node, moveToTrash).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="CreateFolderAsync" />
    public INode CreateFolder(string name, INode parent)
    {
      return CreateFolderAsync(name, parent).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetDownloadLinkAsync" />
    public Uri GetDownloadLink(INode node)
    {
      return GetDownloadLinkAsync(node).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DownloadFileAsync(INode, string, IProgress{double}, CancellationToken?)" />
    public void DownloadFile(INode node, string outputFile, CancellationToken? cancellationToken = null)
    {
      DownloadFileAsync(node, outputFile, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DownloadFileAsync(Uri, string, IProgress{double}, CancellationToken?)" />
    public void DownloadFile(Uri uri, string outputFile, CancellationToken? cancellationToken = null)
    {
      DownloadFileAsync(uri, outputFile, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DownloadAsync(INode, IProgress{double}, CancellationToken?)" />
    public Stream Download(INode node, CancellationToken? cancellationToken = null)
    {
      return DownloadAsync(node, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DownloadAsync(Uri, IProgress{double}, CancellationToken?)" />
    public Stream Download(Uri uri, CancellationToken? cancellationToken = null)
    {
      return DownloadAsync(uri, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetNodeFromLinkAsync" />
    public INode GetNodeFromLink(Uri uri)
    {
      return GetNodeFromLinkAsync(uri).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="GetNodesFromLinkAsync" />
    public IEnumerable<INode> GetNodesFromLink(Uri uri)
    {
      return GetNodesFromLinkAsync(uri).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="UploadFileAsync" />
    public INode UploadFile(string filename, INode parent, CancellationToken? cancellationToken = null)
    {
      return UploadFileAsync(filename, parent, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="UploadAsync" />
    public INode Upload(Stream stream, string name, INode parent, DateTime? modificationDate = null, CancellationToken? cancellationToken = null)
    {
      return UploadAsync(stream, name, parent, null, modificationDate, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MoveAsync" />
    public INode Move(INode node, INode destinationParentNode)
    {
      return MoveAsync(node, destinationParentNode).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="RenameAsync" />
    public INode Rename(INode node, string newName)
    {
      return RenameAsync(node, newName).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="DownloadFileAttributeAsync" />
    public Stream? DownloadFileAttribute(INode node, FileAttributeType fileAttributeType, CancellationToken? cancellationToken = null)
    {
      return DownloadFileAttributeAsync(node, fileAttributeType, cancellationToken).GetAwaiter().GetResult();
    }
  }
}
