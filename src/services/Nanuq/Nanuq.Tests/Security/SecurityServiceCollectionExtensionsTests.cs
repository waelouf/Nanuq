using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Configuration;
using Nanuq.Security.Interfaces;
using Nanuq.Security.Services;

namespace Nanuq.Tests.Security;

public class SecurityServiceCollectionExtensionsTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string? _originalEnvVar;

    public SecurityServiceCollectionExtensionsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "nanuq-svc-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        _originalEnvVar = Environment.GetEnvironmentVariable(EnvelopeKeyProtector.EnvVarName);
        Environment.SetEnvironmentVariable(EnvelopeKeyProtector.EnvVarName, null);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvelopeKeyProtector.EnvVarName, _originalEnvVar);
        try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void AddNanuqCredentialEncryption_RegistersServices_WhenEnvelopeKeyConfigured()
    {
        var keyPath = WriteKeyFile(new byte[32]);
        var config = BuildConfig(("Security:KeyProtector", "envelope"),
                                 ("Security:MasterKeyFilePath", keyPath));

        var services = new ServiceCollection();
        services.AddNanuqCredentialEncryption(config);

        using var sp = services.BuildServiceProvider();
        sp.GetRequiredService<IKeyProtector>().Should().BeOfType<EnvelopeKeyProtector>();
        sp.GetRequiredService<ICredentialService>().Should().BeOfType<AesGcmCredentialService>();
    }

    [Fact]
    public void AddNanuqCredentialEncryption_RefusesToBoot_WhenAutoModeAndNothingConfigured()
    {
        var unreachablePath = Path.Combine(_tempRoot, "absent.key");
        var config = BuildConfig(("Security:KeyProtector", "auto"),
                                 ("Security:MasterKeyFilePath", unreachablePath));

        var services = new ServiceCollection();
        Action act = () => services.AddNanuqCredentialEncryption(config);

        act.Should().Throw<EncryptionException>()
            .WithMessage("*refuses to start*");
    }

    [Theory]
    [InlineData("dpapi", "MBS-162")]
    [InlineData("keychain", "MBS-163")]
    [InlineData("libsecret", "MBS-164")]
    public void AddNanuqCredentialEncryption_RefusesToBoot_ForUnimplementedProviders(
        string mode, string expectedTicket)
    {
        var config = BuildConfig(("Security:KeyProtector", mode));

        var services = new ServiceCollection();
        Action act = () => services.AddNanuqCredentialEncryption(config);

        act.Should().Throw<EncryptionException>()
            .Where(ex => ex.Message.Contains(expectedTicket));
    }

    [Fact]
    public void AddNanuqCredentialEncryption_RefusesToBoot_OnUnknownProviderName()
    {
        var config = BuildConfig(("Security:KeyProtector", "made-up-provider"));

        var services = new ServiceCollection();
        Action act = () => services.AddNanuqCredentialEncryption(config);

        act.Should().Throw<EncryptionException>()
            .WithMessage("*Unknown Security:KeyProtector*");
    }

    [Fact]
    public void AddNanuqCredentialEncryption_AutoMode_PicksEnvelope_WhenEnvVarSet()
    {
        var key = Convert.ToBase64String(new byte[32]);
        Environment.SetEnvironmentVariable(EnvelopeKeyProtector.EnvVarName, key);

        var unreachablePath = Path.Combine(_tempRoot, "absent.key");
        var config = BuildConfig(("Security:KeyProtector", "auto"),
                                 ("Security:MasterKeyFilePath", unreachablePath));

        var services = new ServiceCollection();
        services.AddNanuqCredentialEncryption(config);

        using var sp = services.BuildServiceProvider();
        sp.GetRequiredService<IKeyProtector>().Should().BeOfType<EnvelopeKeyProtector>();
    }

    private static IConfiguration BuildConfig(params (string, string)[] entries)
    {
        var dict = entries.ToDictionary(e => e.Item1, e => (string?)e.Item2);
        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }

    private string WriteKeyFile(byte[] bytes)
    {
        var path = Path.Combine(_tempRoot, "master.key");
        File.WriteAllBytes(path, bytes);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        return path;
    }
}
