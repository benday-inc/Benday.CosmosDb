using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Identity;

namespace Benday.Identity.CosmosDb;

/// <summary>
/// Maps passkey AAGUIDs to authenticator names so that a passkey can be shown as, for
/// example, "iCloud Keychain" or "Windows Hello" when the user did not name it.
/// </summary>
/// <remarks>
/// The built-in names cover the most common passkey providers and match the list that
/// the ASP.NET Core 11 project templates ship. The data comes from the community list at
/// https://github.com/passkeydeveloper/passkey-authenticator-aaguids. Add or override
/// entries with <see cref="CosmosIdentityOptions.PasskeyAuthenticatorNames"/>.
/// </remarks>
public static class CosmosPasskeyAuthenticators
{
    /// <summary>
    /// The name shown for a passkey that has no name and no known authenticator.
    /// </summary>
    public const string UnnamedPasskeyDisplayName = "Unnamed passkey";

    private static readonly Dictionary<Guid, string> KnownAuthenticators = new()
    {
        // Google Password Manager
        [new("ea9b8d66-4d01-1d21-3ce4-b6b48cb575d4")] = "Google Password Manager",

        // Apple iCloud Keychain
        [new("fbfc3007-154e-4ecc-8c0b-6e020557d7bd")] = "iCloud Keychain",
        [new("dd4ec289-e01d-41c9-bb89-70fa845d4bf2")] = "iCloud Keychain",

        // Microsoft Windows Hello
        [new("08987058-cadc-4b81-b6e1-30de50dcbe96")] = "Windows Hello",
        [new("9ddd1817-af5a-4672-a2b9-3e3dd95000a9")] = "Windows Hello",
        [new("6028b017-b1d4-4c02-b4b3-afcdafc96bb2")] = "Windows Hello",

        // 1Password
        [new("bada5566-a7aa-401f-bd96-45619a55120d")] = "1Password",
        [new("b5397571-8af2-4d30-9d48-eeb8eee6e9c6")] = "1Password",

        // Bitwarden
        [new("d548826e-79b4-db40-a3d8-11116f7e8349")] = "Bitwarden",
        [new("cc45f64e-52a2-451b-831a-4edd8022a202")] = "Bitwarden",
    };

    /// <summary>
    /// Gets the authenticator name for an AAGUID.
    /// </summary>
    /// <param name="aaguid">The AAGUID of the authenticator.</param>
    /// <param name="additionalNames">
    /// Optional application-specific names. These take precedence over the built-in names.
    /// </param>
    /// <param name="name">The authenticator name, when the AAGUID is known.</param>
    /// <returns>True when the AAGUID maps to a name.</returns>
    public static bool TryGetAuthenticatorName(
        Guid aaguid,
        IReadOnlyDictionary<Guid, string>? additionalNames,
        [NotNullWhen(true)] out string? name)
    {
        if (additionalNames != null &&
            additionalNames.TryGetValue(aaguid, out name) &&
            !string.IsNullOrWhiteSpace(name))
        {
            return true;
        }

        return KnownAuthenticators.TryGetValue(aaguid, out name);
    }

    /// <summary>
    /// Gets a default display name for a passkey from the authenticator that created it.
    /// </summary>
    /// <param name="passkey">The passkey.</param>
    /// <param name="additionalNames">
    /// Optional application-specific names. These take precedence over the built-in names.
    /// </param>
    /// <param name="defaultName">The authenticator name, when the authenticator is known.</param>
    /// <returns>True when the authenticator is known.</returns>
    public static bool TryGetDefaultDisplayName(
        UserPasskeyInfo passkey,
        IReadOnlyDictionary<Guid, string>? additionalNames,
        [NotNullWhen(true)] out string? defaultName)
    {
        if (PasskeyAaguid.TryGetAaguid(passkey, out var aaguid))
        {
            return TryGetAuthenticatorName(aaguid, additionalNames, out defaultName);
        }

        defaultName = null;
        return false;
    }

    /// <summary>
    /// Gets the name to show for a passkey: the name the user gave it, otherwise the
    /// name of the authenticator that created it, otherwise
    /// <see cref="UnnamedPasskeyDisplayName"/>.
    /// </summary>
    /// <param name="passkey">The passkey.</param>
    /// <param name="additionalNames">
    /// Optional application-specific names. These take precedence over the built-in names.
    /// </param>
    /// <returns>The display name.</returns>
    public static string GetDisplayName(
        UserPasskeyInfo passkey,
        IReadOnlyDictionary<Guid, string>? additionalNames = null)
    {
        ArgumentNullException.ThrowIfNull(passkey);

        if (!string.IsNullOrEmpty(passkey.Name))
        {
            return passkey.Name;
        }

        if (TryGetDefaultDisplayName(passkey, additionalNames, out var name))
        {
            return name;
        }

        return UnnamedPasskeyDisplayName;
    }
}
