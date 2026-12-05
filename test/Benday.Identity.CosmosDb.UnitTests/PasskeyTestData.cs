using System.Text;
using Microsoft.AspNetCore.Identity;

namespace Benday.Identity.CosmosDb.UnitTests;

/// <summary>
/// Builds WebAuthn attestation objects for tests.
/// </summary>
internal static class PasskeyTestData
{
    public static readonly Guid ICloudKeychainAaguid = new("fbfc3007-154e-4ecc-8c0b-6e020557d7bd");

    /// <summary>
    /// Builds the CBOR attestation object {"fmt": "none", "attStmt": {...}, "authData": bytes}.
    /// </summary>
    /// <param name="aaguid">The AAGUID to put in the attested credential data.</param>
    /// <param name="includeAttestedCredentialData">False for authenticator data without an AAGUID.</param>
    /// <param name="attestationStatement">CBOR for the attStmt value. Defaults to an empty map.</param>
    public static byte[] CreateAttestationObject(
        Guid aaguid,
        bool includeAttestedCredentialData = true,
        byte[]? attestationStatement = null)
    {
        var authenticatorData = new List<byte>();
        authenticatorData.AddRange(new byte[32]);                                   // rpIdHash
        authenticatorData.Add((byte)(includeAttestedCredentialData ? 0x45 : 0x05)); // flags
        authenticatorData.AddRange(new byte[4]);                                    // signCount

        if (includeAttestedCredentialData)
        {
            authenticatorData.AddRange(aaguid.ToByteArray(bigEndian: true));
            authenticatorData.AddRange(new byte[] { 0x00, 0x02, 0xAA, 0xBB });      // credential ID
            authenticatorData.AddRange(new byte[] { 0xA0 });                        // public key (empty map)
        }

        var result = new List<byte> { 0xA3 };                                       // map with 3 entries
        AddTextString(result, "fmt");
        AddTextString(result, "none");
        AddTextString(result, "attStmt");
        result.AddRange(attestationStatement ?? new byte[] { 0xA0 });
        AddTextString(result, "authData");
        result.Add(0x58);                                                           // byte string, 1-byte length
        result.Add((byte)authenticatorData.Count);
        result.AddRange(authenticatorData);

        return result.ToArray();
    }

    public static UserPasskeyInfo CreatePasskey(byte[] attestationObject, string? name = null)
    {
        return new UserPasskeyInfo(
            new byte[] { 1, 2, 3, 4, 5 },
            new byte[] { 10, 20, 30, 40, 50 },
            DateTimeOffset.UtcNow,
            signCount: 0,
            transports: new[] { "internal" },
            isUserVerified: true,
            isBackupEligible: true,
            isBackedUp: false,
            attestationObject: attestationObject,
            clientDataJson: new byte[] { 200, 201, 202 })
        {
            Name = name
        };
    }

    private static void AddTextString(List<byte> target, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        target.Add((byte)(0x60 | bytes.Length));
        target.AddRange(bytes);
    }
}
