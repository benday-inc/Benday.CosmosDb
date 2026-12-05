using Benday.Common.Testing;

namespace Benday.Identity.CosmosDb.UnitTests;

public class CosmosPasskeyAuthenticatorsFixture : TestClassBase
{
    private static readonly Guid UnknownAaguid = new("11111111-2222-3333-4444-555555555555");

    public CosmosPasskeyAuthenticatorsFixture(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    [Fact]
    public void GetDisplayName_NamedPasskey_ReturnsName()
    {
        var passkey = PasskeyTestData.CreatePasskey(
            PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid), "My laptop");

        Assert.Equal("My laptop", CosmosPasskeyAuthenticators.GetDisplayName(passkey));
    }

    [Fact]
    public void GetDisplayName_UnnamedPasskeyFromKnownAuthenticator_ReturnsAuthenticatorName()
    {
        var passkey = PasskeyTestData.CreatePasskey(
            PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid));

        Assert.Equal("iCloud Keychain", CosmosPasskeyAuthenticators.GetDisplayName(passkey));
    }

    [Fact]
    public void GetDisplayName_UnnamedPasskeyFromUnknownAuthenticator_ReturnsUnnamed()
    {
        var passkey = PasskeyTestData.CreatePasskey(PasskeyTestData.CreateAttestationObject(UnknownAaguid));

        Assert.Equal(
            CosmosPasskeyAuthenticators.UnnamedPasskeyDisplayName,
            CosmosPasskeyAuthenticators.GetDisplayName(passkey));
    }

    [Fact]
    public void GetDisplayName_UnreadableAttestationObject_ReturnsUnnamed()
    {
        var passkey = PasskeyTestData.CreatePasskey(new byte[] { 100, 101, 102 });

        Assert.Equal(
            CosmosPasskeyAuthenticators.UnnamedPasskeyDisplayName,
            CosmosPasskeyAuthenticators.GetDisplayName(passkey));
    }

    [Fact]
    public void TryGetDefaultDisplayName_AdditionalNames_AddAndOverrideBuiltInNames()
    {
        var additionalNames = new Dictionary<Guid, string>
        {
            [UnknownAaguid] = "Company security key",
            [PasskeyTestData.ICloudKeychainAaguid] = "Apple Passwords"
        };

        var added = PasskeyTestData.CreatePasskey(PasskeyTestData.CreateAttestationObject(UnknownAaguid));
        var overridden = PasskeyTestData.CreatePasskey(
            PasskeyTestData.CreateAttestationObject(PasskeyTestData.ICloudKeychainAaguid));

        Assert.True(CosmosPasskeyAuthenticators.TryGetDefaultDisplayName(added, additionalNames, out var addedName));
        Assert.Equal("Company security key", addedName);

        Assert.True(CosmosPasskeyAuthenticators.TryGetDefaultDisplayName(overridden, additionalNames, out var overriddenName));
        Assert.Equal("Apple Passwords", overriddenName);
    }

    [Fact]
    public void TryGetDefaultDisplayName_UnknownAuthenticator_ReturnsFalse()
    {
        var passkey = PasskeyTestData.CreatePasskey(PasskeyTestData.CreateAttestationObject(UnknownAaguid));

        Assert.False(CosmosPasskeyAuthenticators.TryGetDefaultDisplayName(passkey, null, out var name));
        Assert.Null(name);
    }
}
