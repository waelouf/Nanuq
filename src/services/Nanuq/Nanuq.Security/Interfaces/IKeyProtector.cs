namespace Nanuq.Security.Interfaces;

/// <summary>
/// Pluggable provider that yields the 32-byte master key used by
/// <see cref="ICredentialService"/>. Concrete providers wrap a platform-native
/// secret store (DPAPI, Keychain, libsecret) or a universal envelope source
/// (env var / on-disk master key).
/// </summary>
/// <remarks>
/// Providers MUST validate their configuration eagerly (typically in the
/// constructor) and throw on misconfiguration. There is no silent insecure
/// fallback: refusing to start is the correct behaviour when no protector is
/// available.
/// </remarks>
public interface IKeyProtector
{
    /// <summary>
    /// Short, stable identifier for this provider (e.g. "envelope", "dpapi").
    /// Used for logging and diagnostics, not for cryptographic decisions.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Stable identifier derived from the master key material. Embedded in
    /// the v2 ciphertext envelope so future rotation tooling can route
    /// decrypts to the right key.
    /// </summary>
    string KeyId { get; }

    /// <summary>
    /// Returns the 32-byte (AES-256) master key. Callers MUST treat the
    /// returned buffer as sensitive and avoid copying it into long-lived
    /// strings or logs.
    /// </summary>
    byte[] GetKey();
}
