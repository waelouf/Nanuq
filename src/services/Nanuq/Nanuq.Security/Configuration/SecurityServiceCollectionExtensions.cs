using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nanuq.Common.Exceptions;
using Nanuq.Security.Interfaces;
using Nanuq.Security.Services;

namespace Nanuq.Security.Configuration;

/// <summary>
/// Wires up Nanuq credential encryption (<see cref="ICredentialService"/>)
/// using the configured <see cref="IKeyProtector"/>. Resolution happens
/// eagerly so misconfiguration aborts application start rather than failing
/// at first encrypt.
/// </summary>
public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddNanuqCredentialEncryption(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>()
                      ?? new SecurityOptions();

        var protector = ResolveKeyProtector(options);

        services.AddSingleton(protector);
        services.AddSingleton<ICredentialService>(sp =>
            new AesGcmCredentialService(sp.GetRequiredService<IKeyProtector>()));

        return services;
    }

    /// <summary>
    /// Resolves a fully-validated <see cref="IKeyProtector"/> for the given
    /// options. Throws <see cref="EncryptionException"/> for any
    /// configuration that would result in a silent insecure fallback.
    /// </summary>
    public static IKeyProtector ResolveKeyProtector(SecurityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var mode = (options.KeyProtector ?? "auto").Trim().ToLowerInvariant();

        switch (mode)
        {
            case "envelope":
                return new EnvelopeKeyProtector(options.MasterKeyFilePath);

            case "auto":
                if (EnvelopeKeyProtector.IsConfigured(options.MasterKeyFilePath))
                {
                    return new EnvelopeKeyProtector(options.MasterKeyFilePath);
                }
                throw new EncryptionException(BuildAutoUnconfiguredMessage(options));

            case "dpapi":
                throw new EncryptionException(
                    "Key protector 'dpapi' is not yet implemented in v2.1; lands in MBS-162. " +
                    "Use 'envelope' until then.");

            case "keychain":
                throw new EncryptionException(
                    "Key protector 'keychain' is not yet implemented in v2.1; lands in MBS-163. " +
                    "Use 'envelope' until then.");

            case "libsecret":
                throw new EncryptionException(
                    "Key protector 'libsecret' is not yet implemented in v2.1; lands in MBS-164. " +
                    "Use 'envelope' until then.");

            default:
                throw new EncryptionException(
                    $"Unknown Security:KeyProtector value '{options.KeyProtector}'. " +
                    "Valid values: auto, envelope, dpapi, keychain, libsecret.");
        }
    }

    private static string BuildAutoUnconfiguredMessage(SecurityOptions options)
    {
        var path = options.MasterKeyFilePath ?? EnvelopeKeyProtector.DefaultMasterKeyPath();
        return
            "No key protector is configured. Nanuq refuses to start without an authenticated " +
            "key source (no silent insecure fallback in v2.1). Either set " +
            $"{EnvelopeKeyProtector.EnvVarName}=<base64 of 32 random bytes> or write the raw " +
            $"32-byte key to {path} (mode 0600 on Unix). Generate one with: " +
            "openssl rand -base64 32";
    }
}
