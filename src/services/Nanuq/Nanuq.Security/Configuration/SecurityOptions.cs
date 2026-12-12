namespace Nanuq.Security.Configuration;

/// <summary>
/// Bound from the <c>Security</c> section of <c>appsettings.json</c>.
/// </summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>
    /// Selects the key protector. Recognised values:
    /// <list type="bullet">
    ///   <item><c>auto</c> — pick by OS / config (default).</item>
    ///   <item><c>envelope</c> — universal env / file based protector.</item>
    ///   <item><c>dpapi</c> — Windows DPAPI (lands in MBS-162).</item>
    ///   <item><c>keychain</c> — macOS Keychain (lands in MBS-163).</item>
    ///   <item><c>libsecret</c> — Linux Secret Service (lands in MBS-164).</item>
    /// </list>
    /// </summary>
    public string KeyProtector { get; set; } = "auto";

    /// <summary>
    /// Optional override for the envelope master key file path. Defaults to
    /// <c>$XDG_CONFIG_HOME/nanuq/master.key</c> or <c>~/.config/nanuq/master.key</c>.
    /// </summary>
    public string? MasterKeyFilePath { get; set; }
}
