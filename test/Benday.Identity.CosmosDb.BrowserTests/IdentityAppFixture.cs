using System.Collections.Concurrent;
using Benday.CosmosDb.SampleApp.WebUi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Benday.Identity.CosmosDb.BrowserTests;

/// <summary>
/// Runs the sample web app on a real port and starts a headless Chromium for the tests.
/// The app needs the Cosmos DB emulator, like the other integration tests.
/// </summary>
public sealed class IdentityAppFixture : IAsyncLifetime
{
    /// <summary>
    /// Set this environment variable to use an already installed Chromium or Chrome
    /// instead of the browser that "playwright install chromium" downloads.
    /// </summary>
    public const string ChromiumPathVariable = "BROWSER_TESTS_CHROMIUM_PATH";

    /// <summary>
    /// The AAGUID that Chromium's virtual authenticator reports.
    /// </summary>
    public static readonly Guid VirtualAuthenticatorAaguid = new("01020304-0506-0708-0102-030405060708");

    /// <summary>
    /// The name the app is configured to show for the virtual authenticator.
    /// </summary>
    public const string VirtualAuthenticatorName = "Virtual Authenticator";

    public const string AdminEmail = "admin@test.org";
    public const string AdminPassword = "password";

    private readonly ConcurrentBag<string> _createdUserEmails = new();
    private SampleAppFactory? _factory;
    private IPlaywright? _playwright;

    public string BaseUrl { get; private set; } = string.Empty;

    public IBrowser Browser { get; private set; } = null!;

    public IServiceProvider Services => _factory!.Services;

    public async ValueTask InitializeAsync()
    {
        _factory = new SampleAppFactory();
        _factory.UseKestrel(0);
        _factory.StartServer();

        var address = _factory.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();

        // WebAuthn needs a host name as the relying party ID, and treats
        // http://localhost as a secure context.
        BaseUrl = $"http://localhost:{new Uri(address).Port}";

        _playwright = await Playwright.CreateAsync();

        Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            ExecutablePath = Environment.GetEnvironmentVariable(ChromiumPathVariable) is { Length: > 0 } path
                ? path
                : null
        });
    }

    /// <summary>
    /// Returns an email address for a new test user. The user is deleted when the
    /// test run ends.
    /// </summary>
    public string NewUserEmail(string? email = null)
    {
        email ??= $"browsertest-{Guid.NewGuid():N}@example.com";
        _createdUserEmails.Add(email);
        return email;
    }

    public async Task DeleteUserAsync(string email)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<CosmosIdentityUser>>();
        var user = await userManager.FindByEmailAsync(email);

        if (user != null)
        {
            await userManager.DeleteAsync(user);
        }
    }

    /// <summary>
    /// Runs an action against the user's account, outside the browser.
    /// </summary>
    public async Task WithUserAsync(
        string email, Func<UserManager<CosmosIdentityUser>, CosmosIdentityUser, Task> action)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<CosmosIdentityUser>>();
        var user = await userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"User '{email}' was not found.");

        await action(userManager, user);
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory != null)
        {
            foreach (var email in _createdUserEmails)
            {
                await DeleteUserAsync(email);
            }
        }

        if (Browser != null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();

        if (_factory != null)
        {
            await _factory.DisposeAsync();
        }
    }

    private sealed class SampleAppFactory : WebApplicationFactory<MarkerClassForTesting>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                // CosmosIdentityOptions is registered as an instance, so it can be
                // adjusted in place.
                var options = (CosmosIdentityOptions)services
                    .Single(descriptor => descriptor.ServiceType == typeof(CosmosIdentityOptions))
                    .ImplementationInstance!;

                options.PasskeyAuthenticatorNames[VirtualAuthenticatorAaguid] = VirtualAuthenticatorName;
            });
        }
    }
}

[CollectionDefinition(Name)]
public sealed class BrowserTestCollection : ICollectionFixture<IdentityAppFixture>
{
    public const string Name = "Browser tests";
}
