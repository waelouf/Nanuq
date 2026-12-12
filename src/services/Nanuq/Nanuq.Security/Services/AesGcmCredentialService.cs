using System.Security.Cryptography;
using System.Text;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Interfaces;

namespace Nanuq.Security.Services;

/// <summary>
/// AES-256-GCM credential service. Replaces the v1 AES-CBC implementation
/// (<see cref="AesCredentialService"/>) by adding authenticated encryption
/// and a versioned ciphertext envelope.
/// </summary>
/// <remarks>
/// <para>v2 envelope: <c>v2$&lt;keyId&gt;$&lt;iv-base64&gt;$&lt;ct-base64&gt;$&lt;tag-base64&gt;</c>.</para>
/// <para>The Decrypt path auto-detects the envelope: strings starting with
/// <c>v2$</c> are parsed as v2; everything else is treated as legacy v1
/// CBC ciphertext (IV-prefixed, no tag) and decrypted with the legacy
/// per-host key derivation. This enables transparent same-host upgrades.</para>
/// </remarks>
public sealed class AesGcmCredentialService : ICredentialService
{
    public const string V2Prefix = "v2$";
    public const int NonceSizeBytes = 12;        // AES-GCM standard
    public const int TagSizeBytes = 16;          // 128-bit authentication tag

    private readonly byte[] _key;
    private readonly string _keyId;
    private readonly Lazy<byte[]> _legacyV1Key;

    public AesGcmCredentialService(IKeyProtector keyProtector)
        : this(keyProtector, legacyV1KeyFactory: null)
    {
    }

    /// <summary>
    /// Test seam: lets unit tests inject a deterministic legacy v1 key so the
    /// transparent-read fixture does not depend on the host's MachineName /
    /// UserName / DPAPI state.
    /// </summary>
    internal AesGcmCredentialService(IKeyProtector keyProtector, Func<byte[]>? legacyV1KeyFactory)
    {
        ArgumentNullException.ThrowIfNull(keyProtector);

        _key = keyProtector.GetKey();
        if (_key.Length != 32)
        {
            CryptographicOperations.ZeroMemory(_key);
            throw new EncryptionException(
                $"Key protector '{keyProtector.ProviderName}' returned a {_key.Length}-byte key; expected 32.");
        }

        _keyId = keyProtector.KeyId;
        _legacyV1Key = new Lazy<byte[]>(legacyV1KeyFactory ?? DeriveLegacyV1Key);
    }

    public string GetEncryptionKeyId() => _keyId;

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            throw new ArgumentNullException(nameof(plainText));
        }

        try
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
            var plainBytes = Encoding.UTF8.GetBytes(plainText);
            var cipher = new byte[plainBytes.Length];
            var tag = new byte[TagSizeBytes];

            using (var aes = new AesGcm(_key, TagSizeBytes))
            {
                aes.Encrypt(nonce, plainBytes, cipher, tag);
            }

            // v2$<keyId>$<iv>$<ct>$<tag>
            return string.Concat(
                V2Prefix,
                _keyId, "$",
                Convert.ToBase64String(nonce), "$",
                Convert.ToBase64String(cipher), "$",
                Convert.ToBase64String(tag));
        }
        catch (Exception ex) when (ex is not EncryptionException && ex is not ArgumentNullException)
        {
            throw new EncryptionException("Failed to encrypt data", ex);
        }
    }

    public string Decrypt(string encryptedText)
    {
        if (string.IsNullOrEmpty(encryptedText))
        {
            throw new ArgumentNullException(nameof(encryptedText));
        }

        if (encryptedText.StartsWith(V2Prefix, StringComparison.Ordinal))
        {
            return DecryptV2(encryptedText);
        }

        return DecryptV1Legacy(encryptedText);
    }

    private string DecryptV2(string envelope)
    {
        // Format: v2$<keyId>$<iv>$<ct>$<tag>  → 5 parts after split on '$'.
        var parts = envelope.Split('$');
        if (parts.Length != 5 || parts[0] != "v2")
        {
            throw new EncryptionException("Invalid v2 envelope: expected 'v2$<keyId>$<iv>$<ct>$<tag>'.");
        }

        byte[] nonce, cipher, tag;
        try
        {
            nonce = Convert.FromBase64String(parts[2]);
            cipher = Convert.FromBase64String(parts[3]);
            tag = Convert.FromBase64String(parts[4]);
        }
        catch (FormatException ex)
        {
            throw new EncryptionException("Invalid v2 envelope: base64 decoding failed.", ex);
        }

        if (nonce.Length != NonceSizeBytes)
        {
            throw new EncryptionException(
                $"Invalid v2 envelope: nonce is {nonce.Length} bytes; expected {NonceSizeBytes}.");
        }

        if (tag.Length != TagSizeBytes)
        {
            throw new EncryptionException(
                $"Invalid v2 envelope: tag is {tag.Length} bytes; expected {TagSizeBytes}.");
        }

        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(_key, TagSizeBytes);
            aes.Decrypt(nonce, cipher, tag, plain);
        }
        catch (CryptographicException ex)
        {
            throw new EncryptionException("Failed to decrypt data: authentication failed.", ex);
        }

        return Encoding.UTF8.GetString(plain);
    }

    private string DecryptV1Legacy(string base64Cipher)
    {
        byte[] full;
        try
        {
            full = Convert.FromBase64String(base64Cipher);
        }
        catch (FormatException ex)
        {
            throw new EncryptionException("Invalid encrypted text format", ex);
        }

        if (full.Length <= 16)
        {
            throw new EncryptionException(
                "Invalid encrypted text format: ciphertext shorter than legacy v1 IV.");
        }

        try
        {
            using var aes = Aes.Create();
            aes.Key = _legacyV1Key.Value;

            var iv = new byte[16];
            var cipher = new byte[full.Length - iv.Length];
            Buffer.BlockCopy(full, 0, iv, 0, iv.Length);
            Buffer.BlockCopy(full, iv.Length, cipher, 0, cipher.Length);
            aes.IV = iv;

            using var decryptor = aes.CreateDecryptor();
            var plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException ex)
        {
            throw new EncryptionException("Failed to decrypt data", ex);
        }
        catch (EncryptionException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EncryptionException("Unexpected error during decryption", ex);
        }
    }

    /// <summary>
    /// Mirrors the v1 key derivation in <see cref="AesCredentialService"/>.
    /// Used only for the transparent v1 read path on the same host that
    /// originally encrypted the data. New ciphertexts are always v2.
    /// </summary>
    private static byte[] DeriveLegacyV1Key()
    {
        if (OperatingSystem.IsWindows())
        {
            var entropy = Encoding.UTF8.GetBytes("Nanuq-Credential-Encryption-v1");
            var protectedEntropy = System.Security.Cryptography.ProtectedData.Protect(
                entropy, null, DataProtectionScope.LocalMachine);
            return SHA256.HashData(protectedEntropy);
        }

        var machineInfo = $"{Environment.MachineName}-Nanuq-v1-{Environment.UserName}";
        return SHA256.HashData(Encoding.UTF8.GetBytes(machineInfo));
    }
}
