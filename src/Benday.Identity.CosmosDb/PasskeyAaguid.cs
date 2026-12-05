using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Identity;

namespace Benday.Identity.CosmosDb;

/// <summary>
/// Reads the AAGUID (Authenticator Attestation GUID) of a passkey. The AAGUID identifies
/// the make and model of the authenticator that created the passkey, for example
/// iCloud Keychain, Windows Hello, or a password manager.
/// </summary>
/// <remarks>
/// ASP.NET Core 11 exposes the AAGUID directly on <see cref="UserPasskeyInfo"/>. Earlier
/// versions do not, so this class also reads it out of the stored attestation object.
/// That makes the AAGUID available on every supported framework and for passkeys that
/// were registered before the AAGUID was stored.
/// </remarks>
public static class PasskeyAaguid
{
    // Authenticator data layout (https://www.w3.org/TR/webauthn-3/#sctn-authenticator-data):
    // rpIdHash (32) | flags (1) | signCount (4) | attested credential data (aaguid (16) | ...)
    private const int FlagsOffset = 32;
    private const int AaguidOffset = 37;
    private const int AaguidLength = 16;
    private const byte AttestedCredentialDataFlag = 0x40;

    // An attestation object is small. The nesting limit only guards against
    // malformed input.
    private const int MaxNestingDepth = 16;

    /// <summary>
    /// Gets the AAGUID of the authenticator that created the passkey.
    /// </summary>
    /// <param name="passkey">The passkey.</param>
    /// <param name="aaguid">The AAGUID, when one is available.</param>
    /// <returns>
    /// True when the passkey has a known AAGUID. False when it has none or when the
    /// authenticator reported the all-zero AAGUID, which means "unspecified".
    /// </returns>
    public static bool TryGetAaguid(UserPasskeyInfo passkey, out Guid aaguid)
    {
        ArgumentNullException.ThrowIfNull(passkey);

#if NET11_0_OR_GREATER
        if (passkey.Aaguid is { Length: AaguidLength } bytes)
        {
            aaguid = new Guid(bytes, bigEndian: true);

            if (aaguid != Guid.Empty)
            {
                return true;
            }
        }
#endif

        return TryReadFromAttestationObject(passkey.AttestationObject, out aaguid);
    }

    /// <summary>
    /// Reads the AAGUID from a WebAuthn attestation object.
    /// </summary>
    /// <param name="attestationObject">The CBOR-encoded attestation object.</param>
    /// <param name="aaguid">The AAGUID, when one is available.</param>
    /// <returns>
    /// True when the attestation object holds a known AAGUID. False when it cannot be
    /// read or when the authenticator reported the all-zero AAGUID.
    /// </returns>
    public static bool TryReadFromAttestationObject(ReadOnlySpan<byte> attestationObject, out Guid aaguid)
    {
        aaguid = Guid.Empty;

        if (!TryFindAuthenticatorData(attestationObject, out var authenticatorData))
        {
            return false;
        }

        if (authenticatorData.Length < AaguidOffset + AaguidLength ||
            (authenticatorData[FlagsOffset] & AttestedCredentialDataFlag) == 0)
        {
            return false;
        }

        aaguid = new Guid(authenticatorData.Slice(AaguidOffset, AaguidLength), bigEndian: true);

        return aaguid != Guid.Empty;
    }

    // The attestation object is a CBOR map with the text keys "fmt", "attStmt" and
    // "authData" (https://www.w3.org/TR/webauthn-3/#sctn-attestation).
    private static bool TryFindAuthenticatorData(
        ReadOnlySpan<byte> attestationObject, out ReadOnlySpan<byte> authenticatorData)
    {
        authenticatorData = default;

        var reader = attestationObject;

        if (!TryReadHeader(ref reader, out var majorType, out var entryCount, out var isIndefinite) ||
            majorType != 5 || isIndefinite)
        {
            return false;
        }

        for (ulong i = 0; i < entryCount; i++)
        {
            if (!TryReadHeader(ref reader, out var keyType, out var keyLength, out var keyIsIndefinite))
            {
                return false;
            }

            if (keyType != 3 || keyIsIndefinite || keyLength > (ulong)reader.Length)
            {
                return false;
            }

            var key = reader.Slice(0, (int)keyLength);
            reader = reader.Slice((int)keyLength);

            if (!key.SequenceEqual("authData"u8))
            {
                if (!TrySkipItem(ref reader, MaxNestingDepth))
                {
                    return false;
                }

                continue;
            }

            if (!TryReadHeader(ref reader, out var valueType, out var valueLength, out var valueIsIndefinite) ||
                valueType != 2 || valueIsIndefinite || valueLength > (ulong)reader.Length)
            {
                return false;
            }

            authenticatorData = reader.Slice(0, (int)valueLength);
            return true;
        }

        return false;
    }

    // Reads the initial byte of a CBOR data item and its argument (RFC 8949, section 3).
    private static bool TryReadHeader(
        ref ReadOnlySpan<byte> reader, out int majorType, out ulong argument, out bool isIndefinite)
    {
        majorType = 0;
        argument = 0;
        isIndefinite = false;

        if (reader.IsEmpty)
        {
            return false;
        }

        var initialByte = reader[0];
        majorType = initialByte >> 5;
        var additionalInfo = initialByte & 0x1f;
        reader = reader.Slice(1);

        if (additionalInfo < 24)
        {
            argument = (ulong)additionalInfo;
            return true;
        }

        if (additionalInfo == 31)
        {
            isIndefinite = true;
            return true;
        }

        if (additionalInfo > 27)
        {
            return false;
        }

        var argumentLength = 1 << (additionalInfo - 24);

        if (reader.Length < argumentLength)
        {
            return false;
        }

        argument = argumentLength switch
        {
            1 => reader[0],
            2 => BinaryPrimitives.ReadUInt16BigEndian(reader),
            4 => BinaryPrimitives.ReadUInt32BigEndian(reader),
            _ => BinaryPrimitives.ReadUInt64BigEndian(reader)
        };

        reader = reader.Slice(argumentLength);
        return true;
    }

    private static bool TrySkipItem(ref ReadOnlySpan<byte> reader, int remainingDepth)
    {
        if (remainingDepth == 0 ||
            !TryReadHeader(ref reader, out var majorType, out var argument, out var isIndefinite))
        {
            return false;
        }

        switch (majorType)
        {
            case 0: // unsigned integer
            case 1: // negative integer
                return !isIndefinite;

            case 2: // byte string
            case 3: // text string
                if (isIndefinite)
                {
                    return TrySkipUntilBreak(ref reader, remainingDepth);
                }

                if (argument > (ulong)reader.Length)
                {
                    return false;
                }

                reader = reader.Slice((int)argument);
                return true;

            case 4: // array
            case 5: // map
                if (isIndefinite)
                {
                    return TrySkipUntilBreak(ref reader, remainingDepth);
                }

                // Every item takes at least one byte, so a larger count is malformed.
                if (argument > (ulong)reader.Length)
                {
                    return false;
                }

                var itemCount = majorType == 5 ? argument * 2 : argument;

                for (ulong i = 0; i < itemCount; i++)
                {
                    if (!TrySkipItem(ref reader, remainingDepth - 1))
                    {
                        return false;
                    }
                }

                return true;

            case 6: // tag, followed by the tagged item
                return !isIndefinite && TrySkipItem(ref reader, remainingDepth - 1);

            default: // simple values and floats; the argument was already consumed
                return !isIndefinite;
        }
    }

    private static bool TrySkipUntilBreak(ref ReadOnlySpan<byte> reader, int remainingDepth)
    {
        while (true)
        {
            if (reader.IsEmpty)
            {
                return false;
            }

            if (reader[0] == 0xff)
            {
                reader = reader.Slice(1);
                return true;
            }

            if (!TrySkipItem(ref reader, remainingDepth - 1))
            {
                return false;
            }
        }
    }
}
