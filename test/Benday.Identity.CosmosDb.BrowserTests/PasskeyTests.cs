using Microsoft.Playwright;

namespace Benday.Identity.CosmosDb.BrowserTests;

public class PasskeyTests : BrowserTestBase
{
    public PasskeyTests(IdentityAppFixture app) : base(app)
    {
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddVirtualAuthenticatorAsync();
    }

    [Fact]
    public async Task Register_WithName_ShowsThatName()
    {
        await RegisterUserAsync();

        await RegisterPasskeyAsync("Work laptop");

        Assert.Equal(new[] { "Work laptop" }, await GetPasskeyNamesAsync());
        Assert.Equal(1, await GetAuthenticatorPasskeyCountAsync());
    }

    [Fact]
    public async Task Register_WithoutName_IsNamedAfterAuthenticator()
    {
        await RegisterUserAsync();

        await RegisterPasskeyAsync();

        Assert.Equal(new[] { IdentityAppFixture.VirtualAuthenticatorName }, await GetPasskeyNamesAsync());
    }

    [Fact]
    public async Task LoginPage_OffersPasskeyThroughAutofill_AndSignsIn()
    {
        var email = await RegisterUserAsync();
        await RegisterPasskeyAsync();
        await SignOutAsync();

        // The login page starts an autofill (conditional) passkey request when it
        // loads. The virtual authenticator answers it at once, like a user picking
        // the passkey from the autofill list.
        await Page.GotoAsync("/Account/Login?ReturnUrl=%2FHome%2FPrivacy");
        await Page.WaitForURLAsync("**/Home/Privacy");

        Assert.Equal(email, await GetSignedInUserAsync());
    }

    [Fact]
    public async Task QuickSignIn_DeviceHasPasskey_SignsInWithoutLoginPage()
    {
        var email = await RegisterUserAsync();
        await RegisterPasskeyAsync();
        await SignOutAsync();

        await Page.GotoAsync("/Home");
        Assert.True(
            await Page.EvaluateAsync<bool>("() => isPasskeyImmediateSignInSupported()"),
            "This browser does not support WebAuthn immediate UI mode.");

        var visitedLoginPage = false;
        Page.FrameNavigated += (_, frame) =>
        {
            // The sign-in itself posts to the login page's PasskeySignIn handler.
            if (frame.Url.Contains("/Account/Login") && !frame.Url.Contains("handler=PasskeySignIn"))
            {
                visitedLoginPage = true;
            }
        };

        await Page.ClickAsync("a[data-passkey-quick-signin]");
        await Page.WaitForSelectorAsync("nav a[href='/Account']");

        Assert.False(visitedLoginPage, "Quick sign-in should not show the login page.");
        Assert.Equal(email, await GetSignedInUserAsync());
    }

    [Fact]
    public async Task QuickSignIn_DeviceHasNoPasskey_OpensLoginPage()
    {
        await Page.GotoAsync("/Home");

        await Page.ClickAsync("a[data-passkey-quick-signin]");

        await Page.WaitForURLAsync("**/Account/Login");
        await Assertions.Expect(Page.Locator("#Input_Email")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Delete_RemovesPasskeyFromAccountAndFromAuthenticator()
    {
        await RegisterUserAsync();
        await RegisterPasskeyAsync();
        Assert.Equal(1, await GetAuthenticatorPasskeyCountAsync());

        Page.Dialog += async (_, dialog) => await dialog.AcceptAsync();
        await Page.ClickAsync(".btn-delete");
        await Assertions.Expect(Page.Locator(".status-message")).ToHaveTextAsync("Passkey deleted successfully.");

        Assert.Empty(await GetPasskeyNamesAsync());

        // The page reports the account's remaining passkeys to the browser, and the
        // authenticator drops the one that is gone.
        await WaitForAuthenticatorPasskeyCountAsync(0);
    }

    [Fact]
    public async Task Login_PasskeyDeletedOnServer_FailsAndIsRemovedFromAuthenticator()
    {
        var email = await RegisterUserAsync();
        await RegisterPasskeyAsync();
        await SignOutAsync();

        // Delete the passkey behind the browser's back, as an administrator or
        // another device would.
        await App.WithUserAsync(email, async (userManager, user) =>
        {
            var passkey = (await userManager.GetPasskeysAsync(user)).Single();
            await userManager.RemovePasskeyAsync(user, passkey.CredentialId);
        });

        // The authenticator still has the passkey and presents it through autofill.
        await Page.GotoAsync("/Account/Login");

        await Assertions.Expect(Page.GetByText("Passkey authentication failed.")).ToBeVisibleAsync();
        Assert.Null(await GetSignedInUserAsync());

        // The login page told the browser that no account has this passkey.
        await WaitForAuthenticatorPasskeyCountAsync(0);
    }
}
