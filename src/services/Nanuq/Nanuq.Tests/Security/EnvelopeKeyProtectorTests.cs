using FluentAssertions;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Services;

namespace Nanuq.Tests.Security;

public class EnvelopeKeyProtectorTests : IDisposable
{
    private readonly string _tempRoot;

    public EnvelopeKeyProtectorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "nanuq-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void ReadsKeyFromEnvironmentVariable_WhenSet()
    {
        var keyBytes = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var keyB64 = Convert.ToBase64String(keyBytes);
        Func<string, string?> env = name => name == EnvelopeKeyProtector.EnvVarName ? keyB64 : null;

        var protector = new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);

        protector.GetKey().Should().BeEquivalentTo(keyBytes);
        protector.ProviderName.Should().Be("envelope");
        protector.KeyId.Should().HaveLength(8);
    }

    [Fact]
    public void EnvVarTakesPrecedence_OverFile()
    {
        var fileKey = Enumerable.Repeat((byte)0x00, 32).ToArray();
        var envKey = Enumerable.Repeat((byte)0xFF, 32).ToArray();
        var path = WriteKeyFile(fileKey);
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? Convert.ToBase64String(envKey) : null;

        var protector = new EnvelopeKeyProtector(path, env);

        protector.GetKey().Should().BeEquivalentTo(envKey);
    }

    [Fact]
    public void ReadsKeyFromFile_WhenEnvVarNotSet()
    {
        var keyBytes = Enumerable.Repeat((byte)0xCD, 32).ToArray();
        var path = WriteKeyFile(keyBytes);
        Func<string, string?> env = _ => null;

        var protector = new EnvelopeKeyProtector(path, env);

        protector.GetKey().Should().BeEquivalentTo(keyBytes);
    }

    [Fact]
    public void Throws_WhenNeitherEnvVarNorFileConfigured()
    {
        var path = Path.Combine(_tempRoot, "missing.key");
        Func<string, string?> env = _ => null;

        Action act = () => new EnvelopeKeyProtector(path, env);

        act.Should().Throw<EncryptionException>()
            .WithMessage("*No envelope master key configured*");
    }

    [Fact]
    public void Throws_WhenEnvVarIsNotValidBase64()
    {
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? "not!base64!!" : null;

        Action act = () => new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);

        act.Should().Throw<EncryptionException>().WithMessage("*not valid base64*");
    }

    [Fact]
    public void Throws_WhenKeyIsNot32Bytes_FromEnv()
    {
        var shortKey = Convert.ToBase64String(new byte[16]);
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? shortKey : null;

        Action act = () => new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);

        act.Should().Throw<EncryptionException>().WithMessage("*16 bytes; expected 32*");
    }

    [Fact]
    public void Throws_WhenKeyIsNot32Bytes_FromFile()
    {
        var path = WriteKeyFile(new byte[10]);
        Func<string, string?> env = _ => null;

        Action act = () => new EnvelopeKeyProtector(path, env);

        act.Should().Throw<EncryptionException>().WithMessage("*10 bytes; expected 32*");
    }

    [Fact]
    public void IsConfigured_TrueWhenEnvVarSet()
    {
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? "set" : null;

        EnvelopeKeyProtector.IsConfigured(masterKeyFilePath: "/nonexistent", environment: env)
            .Should().BeTrue();
    }

    [Fact]
    public void IsConfigured_TrueWhenFileExists()
    {
        var path = WriteKeyFile(new byte[32]);
        Func<string, string?> env = _ => null;

        EnvelopeKeyProtector.IsConfigured(path, env).Should().BeTrue();
    }

    [Fact]
    public void IsConfigured_FalseWhenNothingConfigured()
    {
        var path = Path.Combine(_tempRoot, "absent.key");
        Func<string, string?> env = _ => null;

        EnvelopeKeyProtector.IsConfigured(path, env).Should().BeFalse();
    }

    [Fact]
    public void GetKey_ReturnsDefensiveCopy()
    {
        var keyBytes = Enumerable.Repeat((byte)0x11, 32).ToArray();
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? Convert.ToBase64String(keyBytes) : null;
        var protector = new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);

        var copy = protector.GetKey();
        copy[0] = 0xAA;
        var copy2 = protector.GetKey();

        copy2[0].Should().Be(0x11, "internal key buffer must not be mutated by callers");
    }

    [Fact]
    public void Throws_WhenUnixFileModeTooPermissive()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Mode check is Unix-only.
        }

        var path = WriteKeyFile(new byte[32]);
        File.SetUnixFileMode(path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite |
            UnixFileMode.GroupRead);
        Func<string, string?> env = _ => null;

        Action act = () => new EnvelopeKeyProtector(path, env);

        act.Should().Throw<EncryptionException>().WithMessage("*mode*0600*");
    }

    [Fact]
    public void Accepts_WhenUnixFileModeIs0600()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = WriteKeyFile(new byte[32]);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Func<string, string?> env = _ => null;

        Action act = () => new EnvelopeKeyProtector(path, env);

        act.Should().NotThrow();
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
