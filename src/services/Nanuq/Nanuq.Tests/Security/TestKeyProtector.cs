using Nanuq.Security.Interfaces;

namespace Nanuq.Tests.Security;

/// <summary>
/// Deterministic in-memory key protector used by AES-GCM tests so we never
/// depend on a real envelope file or process environment.
/// </summary>
internal sealed class TestKeyProtector : IKeyProtector
{
    private readonly byte[] _key;

    public TestKeyProtector(byte[]? key = null, string keyId = "test1234")
    {
        _key = key ?? Enumerable.Repeat((byte)0xA5, 32).ToArray();
        if (_key.Length != 32)
        {
            throw new ArgumentException("test key must be 32 bytes", nameof(key));
        }
        KeyId = keyId;
    }

    public string ProviderName => "test";
    public string KeyId { get; }
    public byte[] GetKey() => (byte[])_key.Clone();
}
