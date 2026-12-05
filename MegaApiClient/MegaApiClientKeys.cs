namespace CG.Web.MegaApiClient
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Security.Cryptography;
  using CG.Web.MegaApiClient.Cryptography;
  using CG.Web.MegaApiClient.Serialization;
  using Newtonsoft.Json;

  public partial class MegaApiClient
  {
    private const int UpdateKeysAttributeAttempts = 5;

    private bool _keysAttributeLoaded;
    private KeysAttribute _keysAttribute;
    private byte[] _keysAttributeContainer;
    private string _keysAttributeVersion;
    private HashSet<string> _unknownShareKeys = new HashSet<string>();

    /// <summary>
    /// Mega does not return the share keys with the nodes anymore.
    /// They are stored in the ^!keys attribute of the user.
    /// </summary>
    private GetNodesResponse GetNodesWithShareKeys()
    {
      var keysAttributeLoaded = _keysAttributeLoaded;
      if (!keysAttributeLoaded)
      {
        TryLoadKeysAttribute();
      }

      var json = Request(new GetNodesRequest());
      var response = DeserializeNodes(json);

      // The attribute is loaded again only when the nodes use a share key never seen before
      var unknownShareKeys = GetUnknownShareKeys(response);
      if (keysAttributeLoaded && unknownShareKeys.Any(x => !_unknownShareKeys.Contains(x)))
      {
        TryLoadKeysAttribute();
        response = DeserializeNodes(json);
        unknownShareKeys = GetUnknownShareKeys(response);
      }

      _unknownShareKeys = unknownShareKeys;

      return response;
    }

    private GetNodesResponse DeserializeNodes(string json)
    {
      // Nodes expect share keys encrypted with the master key
      var shareKeys = _keysAttribute?.ShareKeys
        .Select(x => new SharedKey(x.NodeId, Crypto.EncryptKey(x.Key, _masterKey).ToBase64()));

      return JsonConvert.DeserializeObject<GetNodesResponse>(json, new GetNodesResponseConverter(_masterKey, shareKeys));
    }

    private static HashSet<string> GetUnknownShareKeys(GetNodesResponse response)
    {
      var knownShareKeys = (response.SharedKeys ?? Enumerable.Empty<SharedKey>()).Select(x => x.Id);

      // The key of a node is encrypted with the key of a user (the handle is a user id)
      // or with a share key (the handle is the id of the shared node)
      var shareKeys = response.Nodes
        .Where(x => !string.IsNullOrEmpty(x.SerializedKey))
        .SelectMany(x => x.SerializedKey.Split('/'))
        .Select(Node.GetKeyHandle)
        .Where(x => x.Length == Node.IdLength);

      return new HashSet<string>(shareKeys.Except(knownShareKeys));
    }

    private void TryLoadKeysAttribute()
    {
      try
      {
        LoadKeysAttribute();
      }
      catch (Exception ex) when (ex is NotSupportedException || ex is CryptographicException)
      {
        // Unknown format: nodes are still available except those requiring a share key
      }
    }

    private void LoadKeysAttribute()
    {
      if (!_authenticatedLogin)
      {
        _keysAttributeLoaded = true;
        return;
      }

      var response = Request<GetUserDataResponse>(new GetUserDataRequest());
      _keysAttributeLoaded = true;

      var attribute = response.KeysAttribute;
      if (attribute == null || string.IsNullOrEmpty(attribute.Value))
      {
        // Account not migrated to the ^!keys attribute
        return;
      }

      if (_keysAttribute == null)
      {
        // The version is kept even if the attribute cannot be read (the account is known as migrated)
        _keysAttributeVersion = attribute.Version;
      }

      var container = attribute.Value.FromBase64();
      var keysAttribute = KeysAttribute.Parse(container, _masterKey);
      if (_keysAttribute != null && keysAttribute.Generation < _keysAttribute.Generation)
      {
        // Never go back to an older generation
        return;
      }

      _keysAttribute = keysAttribute;
      _keysAttributeContainer = container;
      _keysAttributeVersion = attribute.Version;
    }

    /// <summary>
    /// Create an export share on a node (required to create a link on a folder)
    /// </summary>
    /// <returns>The share key of the node</returns>
    private byte[] ShareNode(INode node)
    {
      // The attribute is always loaded again: the share key may have been added, or released, by another client
      LoadKeysAttribute();

      if (_keysAttribute == null)
      {
        if (_keysAttributeVersion != null)
        {
          throw new NotSupportedException("Unsupported ^!keys attribute");
        }

        // Account not migrated to the ^!keys attribute: the share key is sent to Mega
        var existingKey = ((INodeCrypto)node).SharedKey;
        Request(new ShareNodeRequest(node, existingKey ?? Crypto.CreateAesKey(), existingKey == null ? GetNodes() : null, _masterKey));

        return ((INodeCrypto)GetNodes().First(x => x.Equals(node))).SharedKey;
      }

      // The share key must be stored in the ^!keys attribute before sharing the node
      var shareKey = FindShareKey(_keysAttribute, node);
      if (shareKey == null)
      {
        var newKey = Crypto.CreateAesKey();
        UpdateKeysAttribute(x =>
        {
          if (FindShareKey(x, node) == null)
          {
            x.ShareKeys.Add(new KeysAttribute.ShareKey(node.Id, newKey, KeysAttribute.ShareKey.TrustedFlag));
          }
        });

        shareKey = FindShareKey(_keysAttribute, node);
      }

      // The keys of the node and its children are sent only when the share key is not already used by a share
      var inUse = (shareKey.Flags & KeysAttribute.ShareKey.InUseFlag) != 0;
      Request(new ShareNodeRequest(node, shareKey.Key, inUse ? null : GetNodes()));
      if (!inUse && (shareKey.Flags & KeysAttribute.ShareKey.TrustedFlag) != 0)
      {
        UpdateKeysAttribute(x =>
        {
          var key = FindShareKey(x, node);
          if (key != null)
          {
            key.Flags |= KeysAttribute.ShareKey.InUseFlag;
          }
        });
      }

      return shareKey.Key;
    }

    private static KeysAttribute.ShareKey FindShareKey(KeysAttribute keysAttribute, INode node)
    {
      return keysAttribute.ShareKeys.FirstOrDefault(x => x.NodeId == node.Id);
    }

    private void UpdateKeysAttribute(Action<KeysAttribute> update)
    {
      for (var attempt = 1; ; attempt++)
      {
        // The update is applied on a copy and kept only when Mega accepts it
        var keysAttribute = KeysAttribute.Parse(_keysAttributeContainer, _masterKey);
        update(keysAttribute);
        keysAttribute.Generation++;
        var container = keysAttribute.Serialize(_masterKey);

        try
        {
          var request = new UpdateKeysAttributeRequest(container.ToBase64(), _keysAttributeVersion);
          var response = Request<UpdateKeysAttributeResponse>(request);

          _keysAttribute = keysAttribute;
          _keysAttributeContainer = container;
          _keysAttributeVersion = response.Version;

          return;
        }
        catch (ApiException ex) when (ex.ApiResultCode == ApiResultCode.ResourceExpired && attempt < UpdateKeysAttributeAttempts)
        {
          // The attribute was updated by another client: apply the update on the new version
          LoadKeysAttribute();
        }
      }
    }

    private void ResetKeysAttribute()
    {
      _keysAttributeLoaded = false;
      _keysAttribute = null;
      _keysAttributeContainer = null;
      _keysAttributeVersion = null;
      _unknownShareKeys = new HashSet<string>();
    }
  }
}
