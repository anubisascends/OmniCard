using Moq;
using OmniCard.Shared.Settings;
using OmniCard.Web.Services.Email;

namespace OmniCard.Tests.Web;

/// <summary>The saved mail server password: kept while the server stays the same, never handed to another one.</summary>
public sealed class EmailSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("omnicard-email-").FullName;
    private readonly Credentials _credentials = new();
    private readonly SmtpEmailService _email;

    public EmailSettingsTests() => _email = new(Mock.Of<IDataPathService>(p => p.DataDirectory == _dir), _credentials);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static EmailSettings Server(string host = "smtp.example.com", string user = "shop", bool tls = true, string name = "Shop") =>
        new() { Host = host, Username = user, UseTls = tls, FromAddress = "shop@example.com", FromName = name };

    [Fact]
    public void ThePassword_IsKept_Removed_AndNeverInTheFile()
    {
        Assert.False(_email.Configured);
        _email.Save(Server(), "s3cret");
        Assert.True(_email.Configured);
        Assert.DoesNotContain("s3cret", File.ReadAllText(Path.Combine(_dir, "email-settings.json")));
        _email.Save(Server(name: "New name"), null);
        Assert.Equal("s3cret", _credentials.Get(SmtpEmailService.PasswordKey));
        Assert.Equal("New name", _email.Get().FromName);
        _email.Save(Server(), "");
        Assert.False(_email.HasPassword);
    }

    [Theory]
    [InlineData("evil.example.net", "shop", true)]
    [InlineData("smtp.example.com", "other", true)]
    [InlineData("smtp.example.com", "shop", false)]
    public void AnotherServer_NeedsThePasswordAgain(string host, string user, bool tls)
    {
        _email.Save(Server(), "s3cret");
        _email.Save(Server(host, user, tls), null);
        Assert.False(_email.HasPassword);
    }

    private sealed class Credentials : ICredentialStore
    {
        private readonly Dictionary<string, string> _values = [];
        public string? Get(string target) => _values.GetValueOrDefault(target);
        public void Set(string target, string value) => _values[target] = value;
        public void Delete(string target) => _values.Remove(target);
        public bool Exists(string target) => _values.ContainsKey(target);
    }
}
