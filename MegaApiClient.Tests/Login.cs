using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CG.Web.MegaApiClient.Tests.Context;
using Moq;
using Newtonsoft.Json;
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
    public void Login_UnsupportedCredentials_Throws(string email, string password, string expectedMessage)
    {
      Assert.Throws<ArgumentNullException>(expectedMessage, () => Context.Client.Login(email, password));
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
    public void Login_InvalidCredentials_Throws(string email, string password, ApiResultCode expectedErrorCode)
    {
      var exception = Assert.Throws<ApiException>(() => Context.Client.Login(email, password));
      Assert.Equal(expectedErrorCode, exception.ApiResultCode);
    }

    [Fact]
    public void LoginAnonymous_Succeeds()
    {
      Context.Client.LoginAnonymous();
      Assert.True(Context.Client.IsLoggedIn);
    }

    [Fact]
    public void LoginAnonymousTwice_Throws()
    {
      Context.Client.LoginAnonymous();

      var exception = Assert.Throws<NotSupportedException>(() => Context.Client.LoginAnonymous());
      Assert.Equal("Already logged in", exception.Message);
    }

    [Fact]
    public void LoginLogout_ValidCredentials_Succeeds()
    {
      // A single test covers the whole session to limit the number of logins on the test account
      Assert.NotNull(Context.Client.Login(AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password));
      Assert.True(Context.Client.IsLoggedIn);

      var exception = Assert.Throws<NotSupportedException>(() => Context.Client.Login(AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password));
      Assert.Equal("Already logged in", exception.Message);

      Context.Client.Logout();
      Assert.False(Context.Client.IsLoggedIn);

      exception = Assert.Throws<NotSupportedException>(() => Context.Client.Logout());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public void LogoutWithoutLogin_Throws()
    {
      var exception = Assert.Throws<NotSupportedException>(() => Context.Client.Logout());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public void GetRecoveryKeyWithoutLogin_Throws()
    {
      var exception = Assert.Throws<NotSupportedException>(() => Context.Client.GetRecoveryKey());
      Assert.Equal("Not logged in", exception.Message);
    }

    [Fact]
    public void GetRecoveryKeyWithAnonymousLogin_Throws()
    {
      Context.Client.LoginAnonymous();
      var exception = Assert.Throws<NotSupportedException>(() => Context.Client.GetRecoveryKey());
      Assert.Equal("Anonymous login is not supported", exception.Message);
    }

    [Fact]
    public void Login_NullAuthInfos_Throws()
    {
      Assert.Throws<ArgumentNullException>("authInfos", () => Context.Client.Login((MegaApiClient.AuthInfos)null));
    }

    [Fact]
    public void Login_DeserializedAuthInfos_Succeeds()
    {
      var authInfos = Context.Client.GenerateAuthInfos(AuthenticatedTestContext.Inputs.UsernameAccount, AuthenticatedTestContext.Password);
      var serializedAuthInfos = JsonConvert.SerializeObject(authInfos, Formatting.None).Replace('\"', '\'');
      var deserializedAuthInfos = JsonConvert.DeserializeObject<MegaApiClient.AuthInfos>(serializedAuthInfos);

      Context.Client.Login(deserializedAuthInfos);
      Assert.True(Context.Client.IsLoggedIn);
    }

    [Theory, MemberData(nameof(InvalidCredentials))]
    public void GenerateAuthInfos_InvalidCredentials_Throws(string email, string password, string expectedMessage)
    {
      Assert.Throws<ArgumentNullException>(expectedMessage, () => Context.Client.GenerateAuthInfos(email, password));
    }

    [Theory]
    [InlineData("username@example.com", "password", null, "{'Email':'username@example.com','Hash':'gafGcRqHrzI9lwIJyLoNLA','PasswordAesKey':'o7HMO8ZSIiMEMBIDgzpj6Q==','MFAKey':null}")]
    [InlineData("username@example.com", "password", "mfa", "{'Email':'username@example.com','Hash':'gafGcRqHrzI9lwIJyLoNLA','PasswordAesKey':'o7HMO8ZSIiMEMBIDgzpj6Q==','MFAKey':'mfa'}")]
    public void GenerateAuthInfos_ValidCredentials_Succeeds(string email, string password, string mfa, string expectedResult)
    {
      var authInfos = Context.Client.GenerateAuthInfos(email, password, mfa);
      var result = JsonConvert.SerializeObject(authInfos, Formatting.None).Replace('\"', '\'');

      Assert.Equal(expectedResult, result);
    }

    [Theory, MemberData(nameof(MethodsWithMandatoryLogin))]
    public void Methods_LoginRequired_Throws(Action<IMegaApiClient> testMethod)
    {
      var exception = Assert.Throws<NotSupportedException>(() => testMethod(Context.Client));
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

      yield return new object[] { (Action<IMegaApiClient>)(x => x.Delete(nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Delete(nodeDirectory, false)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Delete(nodeDirectory, true)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.DownloadFile(nodeFile, "outputFile")) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.DownloadFile(uri, "outputFile")) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.GetNodes()) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.GetNodes(nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.CreateFolder("name", nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Download(nodeFile)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Download(uri)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.GetDownloadLink(nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Move(nodeDirectory, nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.Upload(new MemoryStream(new byte[0]), "name", nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.UploadFile(tempFile, nodeDirectory)) };
      yield return new object[] { (Action<IMegaApiClient>)(x => x.GetAccountInformation()) };
    }
  }
}
