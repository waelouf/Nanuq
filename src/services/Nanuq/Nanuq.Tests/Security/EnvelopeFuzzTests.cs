using FluentAssertions;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Services;

namespace Nanuq.Tests.Security;

/// <summary>
/// Fuzz the v2 envelope parser. The contract is: any string starting with
/// "v2$" must either round-trip to the original plaintext or throw
/// <see cref="EncryptionException"/> / <see cref="ArgumentNullException"/>.
/// No other exception type is acceptable — uncaught exceptions on bad input
/// would leak stack details to API callers and risk side-channel hints.
/// </summary>
public class EnvelopeFuzzTests
{
    [Fact]
    public void Decrypt_NeverThrowsUnexpectedException_OnRandomV2EnvelopeMutations()
    {
        var rng = new Random(1337); // deterministic
        var service = new AesGcmCredentialService(new TestKeyProtector());

        for (var i = 0; i < 250; i++)
        {
            var envelope = service.Encrypt("payload-" + i);
            var mutated = MutateEnvelope(envelope, rng);

            try
            {
                service.Decrypt(mutated);
                // Identity (no mutation) is allowed; no assertion needed here.
            }
            catch (EncryptionException) { }
            catch (ArgumentNullException) { }
            catch (Exception ex)
            {
                throw new Exception(
                    $"Iteration {i}: mutated envelope produced unexpected {ex.GetType().Name}: {mutated}",
                    ex);
            }
        }
    }

    [Theory]
    [InlineData("v2$")]
    [InlineData("v2$$$$")]
    [InlineData("v2$keyid")]
    [InlineData("v2$keyid$$$")]
    [InlineData("v2$\0\0\0\0$$$$")]
    public void Decrypt_HandlesMalformedV2EnvelopesAsEncryptionException(string envelope)
    {
        var service = new AesGcmCredentialService(new TestKeyProtector());

        Action act = () => service.Decrypt(envelope);

        act.Should().Throw<EncryptionException>();
    }

    private static string MutateEnvelope(string envelope, Random rng)
    {
        // Pick from a small set of mutation strategies, each of which
        // exercises a different code path in the parser.
        return rng.Next(7) switch
        {
            0 => envelope[..rng.Next(0, envelope.Length)],            // truncate
            1 => envelope + new string('A', rng.Next(1, 32)),         // append junk
            2 => FlipChar(envelope, rng),                             // single-byte mutation
            3 => envelope.Replace("$", ""),                           // strip separators
            4 => envelope + "$" + new string('Z', 8),                 // extra part
            5 => "v2$" + envelope[3..].Replace('A', '!'),             // invalid base64 char in body
            _ => envelope,                                            // identity (negative control)
        };
    }

    private static string FlipChar(string s, Random rng)
    {
        if (s.Length < 4) return s;
        var idx = rng.Next(3, s.Length); // skip "v2$" prefix
        var arr = s.ToCharArray();
        arr[idx] = (char)(arr[idx] ^ 0x01);
        return new string(arr);
    }
}
