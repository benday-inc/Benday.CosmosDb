using System.Text.Json;
using Microsoft.Playwright;

namespace Benday.Identity.CosmosDb.BrowserTests;

/// <summary>
/// Gives each test its own browser context (cookies, storage) and page, plus helpers
/// for the steps the tests share.
/// </summary>
[Collection(BrowserTestCollection.Name)]
public abstract class BrowserTestBase : IAsyncLifetime
{
    public const string DefaultPassword = "Passw0rd!-browser-tests";

    private ICDPSession? _cdp;
    private string? _authenticatorId;

    protected BrowserTestBase(IdentityAppFixture app)
    {
        App = app;
    }

    protected IdentityAppFixture App { get; }

    protected IBrowserContext Context { get; private set; } = null!;

    protected IPage Page { get; private set; } = null!;

    /// <summary>
    /// Options for the browser context. Override to change the viewport and so on.
    /// </summary>
    protected virtual BrowserNewContextOptions ContextOptions => new() { BaseURL = App.BaseUrl };

    public virtual async ValueTask InitializeAsync()
    {
        Context = await App.Browser.NewContextAsync(ContextOptions);
        Context.SetDefaultTimeout(15_000);
        Page = await Context.NewPageAsync();
    }

    public virtual async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
    }

    // ----- Accounts -----

    /// <summary>
    /// Registers a new user through the registration page. The user is signed in afterwards.
    /// </summary>
    protected async Task<string> RegisterUserAsync(string? email = null, string password = DefaultPassword)
    {
        email = App.NewUserEmail(email);

        await Page.GotoAsync("/Account/Register");
        await Page.FillAsync("#Input_Email", email);
        await Page.FillAsync("#Input_Password", password);
        await Page.FillAsync("#Input_ConfirmPassword", password);
        await Page.ClickAsync("button[type=submit]");
        await Page.WaitForURLAsync(url => !url.Contains("/Account/Register"));

        return email;
    }

    protected async Task SignInWithPasswordAsync(string email, string password = DefaultPassword)
    {
        await Page.GotoAsync("/Account/Login");
        await SubmitPasswordAsync(email, password);
        await Page.WaitForURLAsync(url => !url.Contains("/Account/Login"));
    }

    protected async Task SubmitPasswordAsync(string email, string password)
    {
        await Page.FillAsync("#Input_Email", email);
        await Page.FillAsync("#Input_Password", password);
        await Page.ClickAsync("form:not([id]) button[type=submit]");
    }

    protected async Task SignOutAsync()
    {
        await Page.GotoAsync("/Home");
        await Page.ClickAsync("form[action='/Account/Logout'] button");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// The name shown in the site's navigation bar, or null when nobody is signed in.
    /// </summary>
    protected async Task<string?> GetSignedInUserAsync()
    {
        await Page.GotoAsync("/Home");

        var link = Page.Locator("nav a[href='/Account']");

        return await link.CountAsync() == 0 ? null : (await link.InnerTextAsync()).Trim();
    }

    // ----- Passkeys -----

    /// <summary>
    /// Attaches a virtual passkey authenticator to the page. It behaves like a platform
    /// authenticator (Windows Hello, Touch ID) whose user approves every request at once.
    /// </summary>
    protected async Task AddVirtualAuthenticatorAsync()
    {
        _cdp = await Context.NewCDPSessionAsync(Page);
        await _cdp.SendAsync("WebAuthn.enable");

        var result = await _cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2",
                ["transport"] = "internal",
                ["hasResidentKey"] = true,
                ["hasUserVerification"] = true,
                ["isUserVerified"] = true,
                ["automaticPresenceSimulation"] = true
            }
        });

        _authenticatorId = result!.Value.GetProperty("authenticatorId").GetString();
    }

    /// <summary>
    /// Detaches the virtual authenticator. The page then behaves like a browser
    /// that has no passkeys.
    /// </summary>
    protected async Task RemoveVirtualAuthenticatorAsync()
    {
        await _cdp!.SendAsync("WebAuthn.disable");
        _authenticatorId = null;
    }

    /// <summary>
    /// The number of passkeys the virtual authenticator holds.
    /// </summary>
    protected async Task<int> GetAuthenticatorPasskeyCountAsync()
    {
        var result = await _cdp!.SendAsync("WebAuthn.getCredentials", new Dictionary<string, object>
        {
            ["authenticatorId"] = _authenticatorId!
        });

        return result!.Value.GetProperty("credentials").GetArrayLength();
    }

    /// <summary>
    /// Waits until the virtual authenticator holds the expected number of passkeys.
    /// Signals from the page reach the authenticator a moment after the page loads.
    /// </summary>
    protected async Task WaitForAuthenticatorPasskeyCountAsync(int expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (await GetAuthenticatorPasskeyCountAsync() != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal(expected, await GetAuthenticatorPasskeyCountAsync());
    }

    /// <summary>
    /// Registers a passkey on the Manage Passkeys page for the signed-in user.
    /// </summary>
    protected async Task RegisterPasskeyAsync(string? name = null)
    {
        await Page.GotoAsync("/Account/ManagePasskeys");
        await Page.FillAsync("#passkey-name", name ?? string.Empty);
        await Page.ClickAsync("#register-passkey-btn");
        await Page.WaitForSelectorAsync(".status-message");

        Assert.Equal("Passkey registered successfully.", await Page.InnerTextAsync(".status-message"));
    }

    protected async Task<IReadOnlyList<string>> GetPasskeyNamesAsync()
    {
        return await Page.Locator(".passkey-name").AllInnerTextsAsync();
    }
}
