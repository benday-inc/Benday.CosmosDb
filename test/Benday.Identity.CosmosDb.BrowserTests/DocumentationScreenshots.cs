using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Playwright;

namespace Benday.Identity.CosmosDb.BrowserTests;

/// <summary>
/// Walks through the identity pages as a demo user and saves a screenshot of each one.
/// The images in assets/identity-ui, which the READMEs show, come from this test.
/// </summary>
/// <remarks>
/// Screenshots go to the directory named by the IDENTITY_SCREENSHOT_DIR environment
/// variable, or to a "screenshots" directory next to the test assembly. To refresh
/// the images in the repository, run from the repository root:
/// <code>
/// IDENTITY_SCREENSHOT_DIR=$PWD/assets/identity-ui dotnet test --project test/Benday.Identity.CosmosDb.BrowserTests
/// </code>
/// </remarks>
public class DocumentationScreenshots : BrowserTestBase
{
    public const string ScreenshotDirectoryVariable = "IDENTITY_SCREENSHOT_DIR";

    private const string DemoEmail = "alex.morgan@example.com";

    private static readonly Guid ICloudKeychainAaguid = new("fbfc3007-154e-4ecc-8c0b-6e020557d7bd");

    private readonly string _directory;

    public DocumentationScreenshots(IdentityAppFixture app) : base(app)
    {
        _directory = Environment.GetEnvironmentVariable(ScreenshotDirectoryVariable) is { Length: > 0 } directory
            ? directory
            : Path.Combine(AppContext.BaseDirectory, "screenshots");

        Directory.CreateDirectory(_directory);
    }

    // Twice the pixel density, so the images stay sharp on high-resolution displays.
    protected override BrowserNewContextOptions ContextOptions => new()
    {
        BaseURL = App.BaseUrl,
        ViewportSize = new ViewportSize { Width = 880, Height = 720 },
        DeviceScaleFactor = 2
    };

    [Fact]
    public async Task CaptureIdentityPages()
    {
        await App.DeleteUserAsync(DemoEmail);

        // Signed out
        await Page.GotoAsync("/Account/Login");
        await Assertions.Expect(Page.Locator("#passkey-login-btn")).ToBeVisibleAsync();
        await CaptureAsync("login");

        await Page.GotoAsync("/Account/Register");
        await CaptureAsync("register");

        await Page.GotoAsync("/Account/ForgotPassword");
        await CaptureAsync("forgot-password");

        // Signed in as the demo user, with one passkey that has a name of its own and
        // one that is named after its authenticator.
        await RegisterUserAsync(DemoEmail);

        await App.WithUserAsync(DemoEmail, async (userManager, user) =>
        {
            user.FirstName = "Alex";
            user.LastName = "Morgan";
            await userManager.AddOrUpdatePasskeyAsync(user, CreatePasskey(ICloudKeychainAaguid));
            await userManager.UpdateAsync(user);
        });

        await AddVirtualAuthenticatorAsync();
        await RegisterPasskeyAsync("Work laptop");

        Assert.Equal(new[] { "iCloud Keychain", "Work laptop" }, (await GetPasskeyNamesAsync()).Order());

        await Page.GotoAsync("/Account/ManagePasskeys");
        await CaptureAsync("manage-passkeys");

        await Page.GotoAsync("/Account");
        await CaptureAsync("my-account");

        await Page.GotoAsync("/Account/ChangePassword");
        await CaptureAsync("change-password");

        // Signed in as the administrator
        // Without the authenticator, the login page waits for the password instead
        // of signing the demo user straight back in with the passkey.
        await RemoveVirtualAuthenticatorAsync();
        await SignOutAsync();

        await SignInWithPasswordAsync(IdentityAppFixture.AdminEmail, IdentityAppFixture.AdminPassword);

        await Page.GotoAsync("/Admin");
        await CaptureAsync("admin-dashboard");

        await Page.GotoAsync("/Admin/Users?search=alex.morgan");
        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new() { Name = DemoEmail })).ToBeVisibleAsync();
        await CaptureAsync("admin-users");

        await Page.GetByRole(AriaRole.Link, new() { Name = "Edit" }).First.ClickAsync();
        await Page.WaitForURLAsync("**/Admin/Users/Edit**");
        await CaptureAsync("admin-edit-user");

        await Page.GotoAsync("/Admin/Roles");
        await CaptureAsync("admin-roles");
    }

    private async Task CaptureAsync(string name)
    {
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var path = Path.Combine(_directory, name + ".png");

        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = path, FullPage = true });

        Assert.True(new FileInfo(path).Length > 0, $"Screenshot '{path}' is empty.");
    }

    /// <summary>
    /// A stored passkey whose attestation object carries the given AAGUID, as if that
    /// authenticator had created it. It cannot be used to sign in.
    /// </summary>
    private static UserPasskeyInfo CreatePasskey(Guid aaguid)
    {
        var authenticatorData = new List<byte>();
        authenticatorData.AddRange(new byte[32]);              // rpIdHash
        authenticatorData.Add(0x45);                           // flags: attested credential data
        authenticatorData.AddRange(new byte[4]);               // signCount
        authenticatorData.AddRange(aaguid.ToByteArray(bigEndian: true));

        // CBOR map: {"fmt": "none", "attStmt": {}, "authData": bytes}
        var attestationObject = new List<byte> { 0xA3 };
        AddText(attestationObject, "fmt");
        AddText(attestationObject, "none");
        AddText(attestationObject, "attStmt");
        attestationObject.Add(0xA0);
        AddText(attestationObject, "authData");
        attestationObject.Add(0x58);
        attestationObject.Add((byte)authenticatorData.Count);
        attestationObject.AddRange(authenticatorData);

        return new UserPasskeyInfo(
            credentialId: Guid.NewGuid().ToByteArray(),
            publicKey: new byte[] { 1 },
            createdAt: DateTimeOffset.UtcNow.AddDays(-12),
            signCount: 0,
            transports: new[] { "internal", "hybrid" },
            isUserVerified: true,
            isBackupEligible: true,
            isBackedUp: true,
            attestationObject: attestationObject.ToArray(),
            clientDataJson: Encoding.UTF8.GetBytes("{}"));

        static void AddText(List<byte> target, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            target.Add((byte)(0x60 | bytes.Length));
            target.AddRange(bytes);
        }
    }
}
