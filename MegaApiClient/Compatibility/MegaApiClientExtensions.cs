namespace CG.Web.MegaApiClient.Compatibility
{
  using System;
  using System.Collections.Generic;
  using System.IO;
  using System.Threading;

  /// <summary>
  /// Synchronous methods of MegaApiClient 1.x, kept to ease the migration.
  /// Each one blocks the calling thread until its asynchronous counterpart completes:
  /// the asynchronous methods of <see cref="IMegaApiClient" /> should be preferred.
  /// </summary>
  public static class MegaApiClientExtensions
  {
    /// <inheritdoc cref="MegaApiClient.GenerateAuthInfosAsync(string, string, string)" />
    public static MegaApiClient.AuthInfos GenerateAuthInfos(this IMegaApiClient client, string email, string password, string? mfaKey = null)
    {
      return client.GenerateAuthInfosAsync(email, password, mfaKey).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAsync(string, string, string)" />
    public static MegaApiClient.LogonSessionToken Login(this IMegaApiClient client, string email, string password)
    {
      return client.LoginAsync(email, password).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAsync(string, string, string)" />
    public static MegaApiClient.LogonSessionToken Login(this IMegaApiClient client, string email, string password, string mfaKey)
    {
      return client.LoginAsync(email, password, mfaKey).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAsync(MegaApiClient.AuthInfos)" />
    public static MegaApiClient.LogonSessionToken Login(this IMegaApiClient client, MegaApiClient.AuthInfos authInfos)
    {
      return client.LoginAsync(authInfos).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAsync(MegaApiClient.LogonSessionToken)" />
    public static void Login(this IMegaApiClient client, MegaApiClient.LogonSessionToken logonSessionToken)
    {
      client.LoginAsync(logonSessionToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAsync()" />
    public static void Login(this IMegaApiClient client)
    {
      client.LoginAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LoginAnonymousAsync" />
    public static void LoginAnonymous(this IMegaApiClient client)
    {
      client.LoginAnonymousAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.LogoutAsync" />
    public static void Logout(this IMegaApiClient client)
    {
      client.LogoutAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetRecoveryKeyAsync" />
    public static string GetRecoveryKey(this IMegaApiClient client)
    {
      return client.GetRecoveryKeyAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetAccountInformationAsync" />
    public static IAccountInformation GetAccountInformation(this IMegaApiClient client)
    {
      return client.GetAccountInformationAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetSessionsHistoryAsync" />
    public static IEnumerable<ISession> GetSessionsHistory(this IMegaApiClient client)
    {
      return client.GetSessionsHistoryAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetNodesAsync()" />
    public static IEnumerable<INode> GetNodes(this IMegaApiClient client)
    {
      return client.GetNodesAsync().GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetNodesAsync(INode)" />
    public static IEnumerable<INode> GetNodes(this IMegaApiClient client, INode parent)
    {
      return client.GetNodesAsync(parent).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DeleteAsync" />
    public static void Delete(this IMegaApiClient client, INode node, bool moveToTrash = true)
    {
      client.DeleteAsync(node, moveToTrash).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.CreateFolderAsync" />
    public static INode CreateFolder(this IMegaApiClient client, string name, INode parent)
    {
      return client.CreateFolderAsync(name, parent).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetDownloadLinkAsync" />
    public static Uri GetDownloadLink(this IMegaApiClient client, INode node)
    {
      return client.GetDownloadLinkAsync(node).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DownloadFileAsync(INode, string, IProgress{double}, CancellationToken?)" />
    public static void DownloadFile(this IMegaApiClient client, INode node, string outputFile, CancellationToken? cancellationToken = null)
    {
      client.DownloadFileAsync(node, outputFile, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DownloadFileAsync(Uri, string, IProgress{double}, CancellationToken?)" />
    public static void DownloadFile(this IMegaApiClient client, Uri uri, string outputFile, CancellationToken? cancellationToken = null)
    {
      client.DownloadFileAsync(uri, outputFile, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DownloadAsync(INode, IProgress{double}, CancellationToken?)" />
    public static Stream Download(this IMegaApiClient client, INode node, CancellationToken? cancellationToken = null)
    {
      return client.DownloadAsync(node, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DownloadAsync(Uri, IProgress{double}, CancellationToken?)" />
    public static Stream Download(this IMegaApiClient client, Uri uri, CancellationToken? cancellationToken = null)
    {
      return client.DownloadAsync(uri, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetNodeFromLinkAsync" />
    public static INode GetNodeFromLink(this IMegaApiClient client, Uri uri)
    {
      return client.GetNodeFromLinkAsync(uri).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.GetNodesFromLinkAsync" />
    public static IEnumerable<INode> GetNodesFromLink(this IMegaApiClient client, Uri uri)
    {
      return client.GetNodesFromLinkAsync(uri).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.UploadFileAsync" />
    public static INode UploadFile(this IMegaApiClient client, string filename, INode parent, CancellationToken? cancellationToken = null)
    {
      return client.UploadFileAsync(filename, parent, null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.UploadAsync" />
    public static INode Upload(this IMegaApiClient client, Stream stream, string name, INode parent, DateTime? modificationDate = null, CancellationToken? cancellationToken = null)
    {
      return client.UploadAsync(stream, name, parent, null, modificationDate, cancellationToken).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.MoveAsync" />
    public static INode Move(this IMegaApiClient client, INode node, INode destinationParentNode)
    {
      return client.MoveAsync(node, destinationParentNode).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.RenameAsync" />
    public static INode Rename(this IMegaApiClient client, INode node, string newName)
    {
      return client.RenameAsync(node, newName).GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="MegaApiClient.DownloadFileAttributeAsync" />
    public static Stream? DownloadFileAttribute(this IMegaApiClient client, INode node, FileAttributeType fileAttributeType, CancellationToken? cancellationToken = null)
    {
      return client.DownloadFileAttributeAsync(node, fileAttributeType, cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Synchronous version of <see cref="NodeExtensions.GetFolderSizeAsync(INode, IMegaApiClient)" />
    /// </summary>
    public static long GetFolderSize(this INode node, IMegaApiClient client)
    {
      return node.GetFolderSize(client.GetNodes());
    }
  }
}
