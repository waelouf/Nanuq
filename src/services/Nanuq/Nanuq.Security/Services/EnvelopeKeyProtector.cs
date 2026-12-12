using System.Security.Cryptography;
using System.Text;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Interfaces;

namespace Nanuq.Security.Services;

/// <summary>
/// Universal key protector that reads a 32-byte master key from one of two
/// sources, in order of precedence:
/// <list type="number">
///   <item><c>NANUQ_MASTER_KEY</c> environment variable, base64-encoded.</item>
///   <item><c>~/.config/nanuq/master.key</c> (or the path supplied in
///   <paramref name="masterKeyFilePath"/>), raw bytes, mode 600 on Unix.</item>
/// </list>
/// Designed for Docker / Kubernetes / CI hosts that do not have access to a
/// platform-native secret store.
/// </summary>
public sealed class EnvelopeKeyProtector : IKeyProtector
{
    public const string EnvVarName = "NANUQ_MASTER_KEY";
    public const int RequiredKeyLengthBytes = 32;

    private readonly byte[] _key;

    public string ProviderName => "envelope";

    public string KeyId { get; }

    /// <summary>
    /// Constructs an envelope key protector by resolving the master key from
    /// env / file. Throws <see cref="EncryptionException"/> if no key is
    /// available, the key is the wrong length, or (on Unix) the key file has
    /// permissions broader than 0600.
    /// </summary>
    /// <param name="masterKeyFilePath">
    /// Optional override for the master key file path. When null, defaults to
    /// <c>$XDG_CONFIG_HOME/nanuq/master.key</c> or <c>~/.config/nanuq/master.key</c>.
    /// </param>
    /// <param name="environment">
    /// Optional override of the environment variable lookup. When null, uses
    /// <see cref="Environment.GetEnvironmentVariable(string)"/>. Exposed for
    /// tests so we never need to mutate process environment.
    /// </param>
    public EnvelopeKeyProtector(
        string? masterKeyFilePath = null,
        Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;

        var (key, source) = ResolveKey(masterKeyFilePath, environment);

        if (key.Length != RequiredKeyLengthBytes)
        {
            // Wipe before throwing so partial material does not linger.
            CryptographicOperations.ZeroMemory(key);
            throw new EncryptionException(
                $"Master key from {source} is {key.Length} bytes; expected {RequiredKeyLengthBytes} (AES-256).");
        }

        _key = key;
        KeyId = ComputeKeyId(_key);
    }

    public byte[] GetKey()
    {
        // Defensive copy — callers must not be able to mutate the cached key.
        var copy = new byte[_key.Length];
        Buffer.BlockCopy(_key, 0, copy, 0, _key.Length);
        return copy;
    }

    /// <summary>
    /// Returns true when at least one envelope source (env var or default
    /// master key file) appears to be configured. Used by <c>auto</c> mode
    /// at startup to decide whether to select this provider.
    /// </summary>
    public static bool IsConfigured(
        string? masterKeyFilePath = null,
        Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;

        if (!string.IsNullOrEmpty(environment(EnvVarName)))
        {
            return true;
        }

        var path = masterKeyFilePath ?? DefaultMasterKeyPath();
        return File.Exists(path);
    }

    /// <summary>
    /// Default location of the on-disk master key:
    /// <c>$XDG_CONFIG_HOME/nanuq/master.key</c> if set, else
    /// <c>~/.config/nanuq/master.key</c>.
    /// </summary>
    public static string DefaultMasterKeyPath()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdg))
        {
            return Path.Combine(xdg, "nanuq", "master.key");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".config", "nanuq", "master.key");
    }

    private static (byte[] key, string source) ResolveKey(
        string? overridePath,
        Func<string, string?> environment)
    {
        var envValue = environment(EnvVarName);
        if (!string.IsNullOrEmpty(envValue))
        {
            byte[] decoded;
            try
            {
                decoded = Convert.FromBase64String(envValue);
            }
            catch (FormatException ex)
            {
                throw new EncryptionException(
                    $"Environment variable {EnvVarName} is not valid base64.", ex);
            }
            return (decoded, $"env:{EnvVarName}");
        }

        var path = overridePath ?? DefaultMasterKeyPath();
        if (!File.Exists(path))
        {
            throw new EncryptionException(
                $"No envelope master key configured. Set {EnvVarName} (base64-encoded 32 bytes) " +
                $"or write the raw 32-byte key to {path} with mode 0600.");
        }

        EnforceUnixModeOrThrow(path);

        byte[] fileBytes;
        try
        {
            fileBytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new EncryptionException(
                $"Failed to read envelope master key file at {path}.", ex);
        }

        return (fileBytes, $"file:{path}");
    }

    private static void EnforceUnixModeOrThrow(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows ACLs are out of scope; document NTFS permissions in ops guide.
            return;
        }

        UnixFileMode mode;
        try
        {
            mode = File.GetUnixFileMode(path);
        }
        catch (PlatformNotSupportedException)
        {
            return;
        }

        // Allow exactly 0600 (UserRead | UserWrite). Any group/other bit set is unsafe.
        const UnixFileMode requiredMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var disallowedBits = mode & ~requiredMode;
        if (disallowedBits != UnixFileMode.None)
        {
            throw new EncryptionException(
                $"Master key file {path} has mode {ToOctal(mode)}; require 0600. " +
                $"Run: chmod 600 \"{path}\"");
        }
    }

    private static string ToOctal(UnixFileMode mode) =>
        Convert.ToString((int)mode, 8).PadLeft(4, '0');

    private static string ComputeKeyId(byte[] key)
    {
        // First 8 base64 chars of SHA-256(key) — same scheme v1 used so a
        // re-keyed install with the same master material keeps the same id.
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(key, hash);
        return Convert.ToBase64String(hash)[..8];
    }
}
