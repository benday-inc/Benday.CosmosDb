using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Benday.Identity.CosmosDb.UI;

/// <summary>
/// Values the passkey pages hand to the browser's WebAuthn API.
/// </summary>
internal static class PasskeyUiHelper
{
    /// <summary>
    /// The WebAuthn relying party ID: the configured server domain, otherwise the
    /// request host. This matches what ASP.NET Core Identity puts in passkey options.
    /// </summary>
    public static string GetRelyingPartyId(HttpContext httpContext)
    {
        var passkeyOptions = httpContext.RequestServices
            .GetService<IOptions<IdentityPasskeyOptions>>()?.Value;

        return string.IsNullOrEmpty(passkeyOptions?.ServerDomain)
            ? httpContext.Request.Host.Host
            : passkeyOptions.ServerDomain;
    }

    /// <summary>
    /// The WebAuthn user handle for a user ID, Base64Url-encoded. ASP.NET Core Identity
    /// uses the UTF-8 bytes of the user ID as the user handle.
    /// </summary>
    public static string GetUserHandle(string userId)
    {
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(userId));
    }

    /// <summary>
    /// Reads the credential ID from the credential JSON that the browser posted.
    /// Returns null when the JSON has no well-formed credential ID.
    /// </summary>
    public static byte[]? TryGetCredentialId(string? credentialJson)
    {
        if (string.IsNullOrEmpty(credentialJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(credentialJson);

            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("id", out var id) ||
                id.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var credentialId = WebEncoders.Base64UrlDecode(id.GetString()!);

            return credentialId.Length == 0 ? null : credentialId;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return null;
        }
    }
}
