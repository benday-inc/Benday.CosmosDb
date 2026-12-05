using Microsoft.Playwright;

namespace Benday.Identity.CosmosDb.BrowserTests;

public class PasswordSignInTests : BrowserTestBase
{
    public PasswordSignInTests(IdentityAppFixture app) : base(app)
    {
    }

    [Fact]
    public async Task Register_NewUser_IsSignedIn()
    {
        var email = await RegisterUserAsync();

        Assert.Equal(email, await GetSignedInUserAsync());
    }

    [Fact]
    public async Task Login_CorrectPassword_SignsIn()
    {
        var email = await RegisterUserAsync();
        await SignOutAsync();
        Assert.Null(await GetSignedInUserAsync());

        await SignInWithPasswordAsync(email);

        Assert.Equal(email, await GetSignedInUserAsync());
    }

    [Fact]
    public async Task Login_WrongPassword_ShowsErrorAndDoesNotSignIn()
    {
        var email = await RegisterUserAsync();
        await SignOutAsync();

        await Page.GotoAsync("/Account/Login");
        await SubmitPasswordAsync(email, "not-the-password");

        await Assertions.Expect(Page.GetByText("Invalid login attempt.")).ToBeVisibleAsync();
        Assert.Null(await GetSignedInUserAsync());
    }

    [Fact]
    public async Task Login_ReturnUrl_RedirectsThereAfterSignIn()
    {
        var email = await RegisterUserAsync();
        await SignOutAsync();

        await Page.GotoAsync("/Account/Login?ReturnUrl=%2FHome%2FPrivacy");
        await SubmitPasswordAsync(email, DefaultPassword);

        await Page.WaitForURLAsync("**/Home/Privacy");
    }

    [Fact]
    public async Task Logout_SignsOut()
    {
        await RegisterUserAsync();

        await SignOutAsync();

        Assert.Null(await GetSignedInUserAsync());
    }

    [Fact]
    public async Task ManagePasskeys_NotSignedIn_RedirectsToLogin()
    {
        await Page.GotoAsync("/Account/ManagePasskeys");

        Assert.Contains("/Account/Login", Page.Url);
    }

    [Fact]
    public async Task AdminPages_OrdinaryUser_AreDenied()
    {
        await RegisterUserAsync();

        await Page.GotoAsync("/Admin/Users");

        Assert.Contains("/Account/AccessDenied", Page.Url);
    }

    [Fact]
    public async Task AdminPages_Administrator_CanFindUser()
    {
        var email = await RegisterUserAsync();
        await SignOutAsync();
        await SignInWithPasswordAsync(IdentityAppFixture.AdminEmail, IdentityAppFixture.AdminPassword);

        await Page.GotoAsync($"/Admin/Users?search={Uri.EscapeDataString(email)}");

        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new() { Name = email }))
            .ToBeVisibleAsync();
    }
}
