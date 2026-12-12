using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Services;

namespace Nanuq.Tests.Security;

public class AesGcmCredentialServiceTests
{
    private static AesGcmCredentialService NewService() =>
        new(new TestKeyProtector());

    #region Encrypt

    [Fact]
    public void Encrypt_ProducesV2Envelope_WithFiveDollarSeparatedParts()
    {
        var service = NewService();

        var envelope = service.Encrypt("hello");

        envelope.Should().StartWith("v2$");
        var parts = envelope.Split('$');
        parts.Should().HaveCount(5);
        parts[0].Should().Be("v2");
        parts[1].Should().Be("test1234");
        Convert.FromBase64String(parts[2]).Length.Should().Be(AesGcmCredentialService.NonceSizeBytes);
        Convert.FromBase64String(parts[4]).Length.Should().Be(AesGcmCredentialService.TagSizeBytes);
    }

    [Fact]
    public void Encrypt_GeneratesDifferentCiphertext_ForSameInputTwice()
    {
        var service = NewService();
        var a = service.Encrypt("same plaintext");
        var b = service.Encrypt("same plaintext");
        a.Should().NotBe(b, "fresh nonces must produce distinct ciphertexts");
    }

    [Fact]
    public void Encrypt_ThrowsArgumentNullException_WhenPlainTextIsNull()
    {
        var service = NewService();
        Action act = () => service.Encrypt(null!);
        act.Should().Throw<ArgumentNullException>().WithParameterName("plainText");
    }

    [Fact]
    public void Encrypt_ThrowsArgumentNullException_WhenPlainTextIsEmpty()
    {
        var service = NewService();
        Action act = () => service.Encrypt(string.Empty);
        act.Should().Throw<ArgumentNullException>().WithParameterName("plainText");
    }

    #endregion

    #region Round-trip

    [Fact]
    public void EncryptDecrypt_ReturnsOriginalText()
    {
        var service = NewService();
        var plain = "MySecretPassword123!@#";
        service.Decrypt(service.Encrypt(plain)).Should().Be(plain);
    }

    [Fact]
    public void EncryptDecrypt_HandlesUnicode()
    {
        var service = NewService();
        var plain = "Пароль 密码 كلمة السر 😀🔐";
        service.Decrypt(service.Encrypt(plain)).Should().Be(plain);
    }

    [Fact]
    public void EncryptDecrypt_HandlesLongStrings()
    {
        var service = NewService();
        var plain = new string('X', 8192);
        service.Decrypt(service.Encrypt(plain)).Should().Be(plain);
    }

    [Fact]
    public void Decrypt_ThrowsAuthenticationFailure_WhenTagBitFlipped()
    {
        var service = NewService();
        var envelope = service.Encrypt("tamper me");
        var parts = envelope.Split('$');
        var tag = Convert.FromBase64String(parts[4]);
        tag[0] ^= 0xFF;
        parts[4] = Convert.ToBase64String(tag);
        var tampered = string.Join('$', parts);

        Action act = () => service.Decrypt(tampered);

        act.Should().Throw<EncryptionException>()
            .WithMessage("*authentication failed*");
    }

    [Fact]
    public void Decrypt_ThrowsAuthenticationFailure_WhenCiphertextBitFlipped()
    {
        var service = NewService();
        var envelope = service.Encrypt("tamper me");
        var parts = envelope.Split('$');
        var ct = Convert.FromBase64String(parts[3]);
        ct[0] ^= 0x01;
        parts[3] = Convert.ToBase64String(ct);
        var tampered = string.Join('$', parts);

        Action act = () => service.Decrypt(tampered);

        act.Should().Throw<EncryptionException>().WithMessage("*authentication failed*");
    }

    #endregion

    #region Envelope parsing

    [Theory]
    [InlineData("v2$keyid$iv$ct")]                                // missing tag part
    [InlineData("v2$keyid$iv$ct$tag$extra")]                      // too many parts
    [InlineData("v3$keyid$iv$ct$tag")]                            // wrong version with v? prefix would not start v2$
    public void Decrypt_ThrowsOnMalformedV2Envelope(string envelope)
    {
        var service = NewService();
        // Inputs that begin with "v2$" go through v2 parser; v3$ goes through legacy path.
        Action act = () => service.Decrypt(envelope);
        act.Should().Throw<EncryptionException>();
    }

    [Fact]
    public void Decrypt_ThrowsEncryptionException_OnInvalidBase64InV2()
    {
        var service = NewService();
        Action act = () => service.Decrypt("v2$keyid$!!!$!!!$!!!");
        act.Should().Throw<EncryptionException>().WithMessage("*base64*");
    }

    [Fact]
    public void Decrypt_ThrowsEncryptionException_WhenNonceWrongSize()
    {
        var service = NewService();
        var bogusNonce = Convert.ToBase64String(new byte[8]);
        var bogusCt = Convert.ToBase64String(new byte[8]);
        var bogusTag = Convert.ToBase64String(new byte[16]);
        var envelope = $"v2$keyid${bogusNonce}${bogusCt}${bogusTag}";

        Action act = () => service.Decrypt(envelope);

        act.Should().Throw<EncryptionException>().WithMessage("*nonce*");
    }

    [Fact]
    public void Decrypt_ThrowsEncryptionException_WhenTagWrongSize()
    {
        var service = NewService();
        var nonce = Convert.ToBase64String(new byte[12]);
        var ct = Convert.ToBase64String(new byte[8]);
        var shortTag = Convert.ToBase64String(new byte[8]);
        var envelope = $"v2$keyid${nonce}${ct}${shortTag}";

        Action act = () => service.Decrypt(envelope);

        act.Should().Throw<EncryptionException>().WithMessage("*tag*");
    }

    [Fact]
    public void Decrypt_ThrowsArgumentNullException_OnNullInput()
    {
        var service = NewService();
        Action act = () => service.Decrypt(null!);
        act.Should().Throw<ArgumentNullException>().WithParameterName("encryptedText");
    }

    [Fact]
    public void Decrypt_ThrowsArgumentNullException_OnEmptyInput()
    {
        var service = NewService();
        Action act = () => service.Decrypt(string.Empty);
        act.Should().Throw<ArgumentNullException>().WithParameterName("encryptedText");
    }

    #endregion

    #region Legacy v1 read path

    [Fact]
    public void Decrypt_ReadsLegacyV1Ciphertext_WithInjectedV1Key()
    {
        // Frozen fixture: deterministic v1 key + IV + plaintext.
        // The AES-GCM service is constructed with a v1 key factory so it can
        // decrypt v1 (CBC, IV-prefixed, no tag) ciphertexts without depending
        // on the host's MachineName / DPAPI state.
        var v1Key = Enumerable.Repeat((byte)0x42, 32).ToArray();
        var v1Iv = Enumerable.Repeat((byte)0x37, 16).ToArray();
        var plaintext = "legacy-secret-v1";

        var v1Cipher = EncryptV1Cbc(v1Key, v1Iv, plaintext);

        var service = new AesGcmCredentialService(
            new TestKeyProtector(),
            legacyV1KeyFactory: () => v1Key);

        var decrypted = service.Decrypt(v1Cipher);

        decrypted.Should().Be(plaintext);
    }

    [Fact]
    public void Decrypt_LegacyV1Path_ThrowsOnInvalidBase64()
    {
        var service = new AesGcmCredentialService(
            new TestKeyProtector(),
            legacyV1KeyFactory: () => new byte[32]);

        Action act = () => service.Decrypt("not!base64!!");

        act.Should().Throw<EncryptionException>().WithMessage("Invalid encrypted text format*");
    }

    [Fact]
    public void Decrypt_LegacyV1Path_ThrowsOnTooShortCiphertext()
    {
        var service = new AesGcmCredentialService(
            new TestKeyProtector(),
            legacyV1KeyFactory: () => new byte[32]);

        Action act = () => service.Decrypt(Convert.ToBase64String(new byte[8]));

        act.Should().Throw<EncryptionException>();
    }

    private static string EncryptV1Cbc(byte[] key, byte[] iv, string plaintext)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        using var enc = aes.CreateEncryptor();
        var ptBytes = Encoding.UTF8.GetBytes(plaintext);
        var ct = enc.TransformFinalBlock(ptBytes, 0, ptBytes.Length);

        var combined = new byte[iv.Length + ct.Length];
        Buffer.BlockCopy(iv, 0, combined, 0, iv.Length);
        Buffer.BlockCopy(ct, 0, combined, iv.Length, ct.Length);
        return Convert.ToBase64String(combined);
    }

    #endregion

    #region Acceptance criterion: container-restart equivalence

    [Fact]
    public void RestartScenario_DecryptsCiphertext_WithFreshProtectorFromSameEnvVar()
    {
        // Mirrors the AC: encrypt on a Linux container with NANUQ_MASTER_KEY
        // set, "restart" (re-create protector + service), decrypt succeeds.
        var keyBytes = Enumerable.Range(0, 32).Select(i => (byte)(i * 7 + 3)).ToArray();
        var keyB64 = Convert.ToBase64String(keyBytes);
        Func<string, string?> env = name =>
            name == EnvelopeKeyProtector.EnvVarName ? keyB64 : null;

        var protectorBefore = new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);
        var serviceBefore = new AesGcmCredentialService(protectorBefore);
        var envelope = serviceBefore.Encrypt("survives-restart");

        // "Restart": brand-new protector + service, same env-derived key.
        var protectorAfter = new EnvelopeKeyProtector(masterKeyFilePath: null, environment: env);
        var serviceAfter = new AesGcmCredentialService(protectorAfter);

        serviceAfter.Decrypt(envelope).Should().Be("survives-restart");
        protectorAfter.KeyId.Should().Be(protectorBefore.KeyId,
            "key ID is deterministic from key material");
    }

    #endregion

    #region Key handling

    [Fact]
    public void Constructor_ThrowsArgumentNullException_WhenProtectorIsNull()
    {
        Action act = () => new AesGcmCredentialService(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void GetEncryptionKeyId_ReturnsProtectorKeyId()
    {
        var service = new AesGcmCredentialService(new TestKeyProtector(keyId: "abcd1234"));
        service.GetEncryptionKeyId().Should().Be("abcd1234");
    }

    #endregion
}
