using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using CG.Web.MegaApiClient.Compatibility;
using CG.Web.MegaApiClient.Tests.Context;
using Moq;
using System.Text.Json;
using Xunit;

namespace CG.Web.MegaApiClient.Tests
{
  [Collection(nameof(NotLoggedTestContext))]
  public class Login : TestsBase
  {
    public Login(NotLoggedTestContext context, ITestOutputHelper testOutputHelper)
      : base(context, testOutputHelper)
    {
    }

    public override void Dispose()
    {
      if (Context.Client.IsLoggedIn)
      {
        Context.Client.Logout();
      }

      base.Dispose();
    }

    [Fact]
    public void ClientCtor_NullOptions_Throws()
    {
      Assert.Throws<ArgumentNullException>("options", () => new MegaApiClient((Options)null));
    }

    [Fact]
    public void ClientCtor_NullWebClient_Throws()
    {
      Assert.Throws<ArgumentNullException>("webClient", () => new MegaApiClient((IWebClient)null));
    }

    [Fact]
    public void ClientCtor_NullOptionsAndNullWebClient_Throws()
    {
      Assert.Throws<ArgumentNullException>("options", () => new MegaApiClient(null, null));
    }

    [Theory, MemberData(nameof(InvalidCredentials))]
    public async Task Login_UnsupportedCredentials_Throws(string email, string password, string expectedMessage)
    {
      await Assert.ThrowsAsync<ArgumentNullException>(expectedMessage, () => Context.Client.LoginAsync(email, password));
    }

    public static IEnumerable<object[]> InvalidCredentials
    {
      get
      {
        yield return new object[] { null, null, "email" };
        yield return new object[] { null, "", "email" };
        yield return new object[] { "", null, "email" };
        yield return new object[] { "", "", "email" };
        yield return new object[] { null, "password", "email" };
        yield return new object[] { "username", null, "password" };
      }
    }

    [Theory]
    [InlineData("username", "password", ApiResultCode.BadArguments)]
    [InlineData("username@example.com", "password", ApiResultCode.ResourceNotExists)]
    public async Task Login_InvalidCredentials_Throws(string email, string password, ApiResultCode expectedErrorCode)
    {
      var exception = await Assert.ThrowsAsync<ApiException>(() => Context.Client.LoginAsync(email, password));
      Assert.Equal(expectedErrorCode, exception.ApiResultCode);
    }

    [Fact]
    public async Task LoginAnonymous_Succeeds()
    {
      await Context.Client.LoginAnonymousAsync();
      Assert.True(Context.Client.IsLoggedIn);
    }

    [Fact]
    public async Task LoginAnonymousTwice_Throws()
    {
      await Context.Client.LoginAnonymousAsync();

      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.LoginAnonymousAsync());
      Assert.Equal("Already logged in", exception.Message);
    }

    [Fact]
    public async Task LoginLogout_ValidCredentials_Succeeds()
    {
      // A single test covers the whole session to limit the number of logins on the test account
      Assert.NotNull(await Context.Client.LoginAsync((string)AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password));
      Assert.True(Context.Client.IsLoggedIn);

      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.LoginAsync((string)AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password));
      Assert.Equal("Already logged in", exception.Message);

      await Context.Client.LogoutAsync();
      Assert.False(Context.Client.IsLoggedIn);

      exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.LogoutAsync());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public async Task LogoutWithoutLogin_Throws()
    {
      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.LogoutAsync());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public async Task GetRecoveryKeyWithoutLogin_Throws()
    {
      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.GetRecoveryKeyAsync());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public async Task GetRecoveryKeyWithAnonymousLogin_Throws()
    {
      await Context.Client.LoginAnonymousAsync();
      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Context.Client.GetRecoveryKeyAsync());
      Assert.Equal("Anonymous login is not supported", exception.Message);
    }

    [Fact]
    public async Task Login_NullAuthInfos_Throws()
    {
      await Assert.ThrowsAsync<ArgumentNullException>("authInfos", () => Context.Client.LoginAsync((MegaApiClient.AuthInfos)null));
    }

    [Fact]
    public async Task Login_DeserializedAuthInfos_Succeeds()
    {
      var authInfos = await Context.Client.GenerateAuthInfosAsync((string)AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password);
      var serializedAuthInfos = JsonSerializer.Serialize(authInfos);
      var deserializedAuthInfos = JsonSerializer.Deserialize<MegaApiClient.AuthInfos>(serializedAuthInfos);

      await Context.Client.LoginAsync(deserializedAuthInfos);
      Assert.True(Context.Client.IsLoggedIn);
    }

    [Theory, MemberData(nameof(InvalidCredentials))]
    public async Task GenerateAuthInfos_InvalidCredentials_Throws(string email, string password, string expectedMessage)
    {
      await Assert.ThrowsAsync<ArgumentNullException>(expectedMessage, () => Context.Client.GenerateAuthInfosAsync(email, password));
    }

    [Theory]
    [InlineData("username@example.com", "password", null, "{'Email':'username@example.com','Hash':'gafGcRqHrzI9lwIJyLoNLA','PasswordAesKey':'o7HMO8ZSIiMEMBIDgzpj6Q==','MFAKey':null}")]
    [InlineData("username@example.com", "password", "mfa", "{'Email':'username@example.com','Hash':'gafGcRqHrzI9lwIJyLoNLA','PasswordAesKey':'o7HMO8ZSIiMEMBIDgzpj6Q==','MFAKey':'mfa'}")]
    public async Task GenerateAuthInfos_ValidCredentials_Succeeds(string email, string password, string? mfa, string expectedResult)
    {
      var authInfos = await Context.Client.GenerateAuthInfosAsync(email, password, mfa);
      var result = JsonSerializer.Serialize(authInfos).Replace('\"', '\'');

      Assert.Equal(expectedResult, result);
    }

    [Theory, MemberData(nameof(MethodsWithMandatoryLogin))]
    public async Task Methods_LoginRequired_Throws(Func<IMegaApiClient, Task> testMethod)
    {
      var exception = await Assert.ThrowsAsync<NotSupportedException>(() => testMethod(Context.Client));
      Assert.Equal("Not logged in", exception.Message);
    }

    public static IEnumerable<object[]> MethodsWithMandatoryLogin()
    {
      var nodeDirectoryMock = new Mock<INode>();
      nodeDirectoryMock.SetupGet(x => x.Type).Returns(NodeType.Directory);
      nodeDirectoryMock.As<INodeCrypto>();
      var nodeDirectory = nodeDirectoryMock.Object;

      var nodeFileMock = new Mock<INode>();
      nodeFileMock.SetupGet(x => x.Type).Returns(NodeType.File);
      nodeFileMock.As<INodeCrypto>();
      var nodeFile = nodeFileMock.Object;

      var uri = new Uri("http://www.example.com");
      var tempFile = Path.GetTempFileName();

      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DeleteAsync(nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DeleteAsync(nodeDirectory, false)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DeleteAsync(nodeDirectory, true)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DownloadFileAsync(nodeFile, "outputFile")) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DownloadFileAsync(uri, "outputFile")) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.GetNodesAsync()) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.GetNodesAsync(nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.CreateFolderAsync("name", nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DownloadAsync(nodeFile)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.DownloadAsync(uri)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.GetDownloadLinkAsync(nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.MoveAsync(nodeDirectory, nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.UploadAsync(new MemoryStream(new byte[0]), "name", nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.UploadFileAsync(tempFile, nodeDirectory)) };
      yield return new object[] { (Func<IMegaApiClient, Task>)(x => x.GetAccountInformationAsync()) };
    }
  }
}
