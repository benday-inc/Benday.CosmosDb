using Benday.Common.Testing;

namespace Benday.Identity.CosmosDb.UnitTests;

public class PasskeyAaguidFixture : TestClassBase
{
    public PasskeyAaguidFixture(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    [Fact]
    public void TryReadFromAttestationObject_ReturnsAaguid()
    {
        var attestationObject = PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid);

        var result = PasskeyAaguid.TryReadFromAttestationObject(attestationObject, out var aaguid);

        Assert.True(result);
        Assert.Equal(PasskeyTestData.ICloudKeychainAaguid, aaguid);
    }

    [Fact]
    public void TryReadFromAttestationObject_SkipsNestedAttestationStatement()
    {
        // {"alg": -7, "sig": h'010203', "x5c": [h'0A0B', h'0C'], "extra": {_ "a": [_ 1, 2]}}
        // The last entry uses indefinite-length encoding.
        var attestationStatement = new byte[]
        {
            0xA4,
            0x63, (byte)'a', (byte)'l', (byte)'g', 0x26,
            0x63, (byte)'s', (byte)'i', (byte)'g', 0x43, 0x01, 0x02, 0x03,
            0x63, (byte)'x', (byte)'5', (byte)'c', 0x82, 0x42, 0x0A, 0x0B, 0x41, 0x0C,
            0x65, (byte)'e', (byte)'x', (byte)'t', (byte)'r', (byte)'a',
            0xBF, 0x61, (byte)'a', 0x9F, 0x01, 0x02, 0xFF, 0xFF
        };

        var attestationObject = PasskeyTestData.CreateAttestationObject(
            PasskeyTestData.ICloudKeychainAaguid, attestationStatement: attestationStatement);

        var result = PasskeyAaguid.TryReadFromAttestationObject(attestationObject, out var aaguid);

        Assert.True(result);
        Assert.Equal(PasskeyTestData.ICloudKeychainAaguid, aaguid);
    }

    [Fact]
    public void TryReadFromAttestationObject_ZeroAaguid_ReturnsFalse()
    {
        var attestationObject = PasskeyTestData.CreateAttestationObject(Guid.Empty);

        var result = PasskeyAaguid.TryReadFromAttestationObject(attestationObject, out var aaguid);

        Assert.False(result);
        Assert.Equal(Guid.Empty, aaguid);
    }

    [Fact]
    public void TryReadFromAttestationObject_NoAttestedCredentialData_ReturnsFalse()
    {
        var attestationObject = PasskeyTestData.CreateAttestationObject(
            PasskeyTestData.ICloudKeychainAaguid, includeAttestedCredentialData: false);

        Assert.False(PasskeyAaguid.TryReadFromAttestationObject(attestationObject, out _));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 100, 101, 102 })]
    [InlineData(new byte[] { 0xA3, 0x63 })]
    [InlineData(new byte[] { 0xA1, 0x68, 0x61, 0x75, 0x74, 0x68, 0x44, 0x61, 0x74, 0x61, 0x58, 0xFF, 0x00 })]
    [InlineData(new byte[] { 0xBB, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })]
    public void TryReadFromAttestationObject_MalformedInput_ReturnsFalse(byte[] attestationObject)
    {
        Assert.False(PasskeyAaguid.TryReadFromAttestationObject(attestationObject, out _));
    }

    [Fact]
    public void TryReadFromAttestationObject_TruncatedInput_ReturnsFalse()
    {
        var attestationObject = PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid);

        for (var length = 0; length < attestationObject.Length; length++)
        {
            Assert.False(
                PasskeyAaguid.TryReadFromAttestationObject(attestationObject.AsSpan(0, length), out _),
                $"A {length}-byte prefix should not produce an AAGUID.");
        }
    }

    [Fact]
    public void TryGetAaguid_ReadsAttestationObjectOfPasskey()
    {
        var passkey = PasskeyTestData.CreatePasskey(
            PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid));

        var result = PasskeyAaguid.TryGetAaguid(passkey, out var aaguid);

        Assert.True(result);
        Assert.Equal(PasskeyTestData.ICloudKeychainAaguid, aaguid);
    }

#if NET11_0_OR_GREATER
    [Fact]
    public void TryGetAaguid_PrefersAaguidOfPasskey()
    {
        var expected = new Guid("08987058-cadc-4b81-b6e1-30de50dcbe96");
        var passkey = PasskeyTestData.CreatePasskey(
            PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid));
        passkey.Aaguid = expected.ToByteArray(bigEndian: true);

        var result = PasskeyAaguid.TryGetAaguid(passkey, out var aaguid);

        Assert.True(result);
        Assert.Equal(expected, aaguid);
    }
#endif
}
