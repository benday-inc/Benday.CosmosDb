# Benday.Identity.CosmosDb.UI

Pre-built ASP.NET Core Identity UI pages for Azure Cosmos DB. One-line setup with `AddCosmosIdentityWithUI()` gives you login, registration, password reset, email confirmation, passkey management, account management, and a full admin dashboard — all backed by Cosmos DB.

Built on top of [Benday.Identity.CosmosDb](https://www.nuget.org/packages/Benday.Identity.CosmosDb) and [Benday.CosmosDb](https://www.nuget.org/packages/Benday.CosmosDb).

## Included Pages

### Authentication
| Page | Path | Description |
|---|---|---|
| Login | `/Account/Login` | Username/password + passkey sign-in |
| Logout | `/Account/Logout` | Sign-out |
| Access Denied | `/Account/AccessDenied` | Unauthorized access page |
| Register | `/Account/Register` | Self-registration (can be disabled) |
| Forgot Password | `/Account/ForgotPassword` | Request a password reset email |
| Reset Password | `/Account/ResetPassword` | Reset password via emailed token |
| Confirm Email | `/Account/ConfirmEmail` | Email confirmation via emailed link |

### Account Management
| Page | Path | Description |
|---|---|---|
| My Account | `/Account` | Hub page linking to all account features |
| Edit Profile | `/Account/EditProfile` | Update first name, last name, phone number |
| Change Password | `/Account/ChangePassword` | Authenticated password change |
| Manage Passkeys | `/Account/ManagePasskeys` | Add/remove passkeys for passwordless sign-in |

### Admin Dashboard (requires `CosmosIdentityAdmin` policy)
| Page | Path | Description |
|---|---|---|
| Admin Dashboard | `/Admin` | Hub page for all admin features |
| Users | `/Admin/Users` | Search and list users |
| Create User | `/Admin/Users/Create` | Create a new user account |
| Edit User | `/Admin/Users/Edit?id=` | Edit profile, lock/unlock, reset password, delete |
| User Roles | `/Admin/Users/Roles?id=` | Assign/remove roles for a user |
| User Claims | `/Admin/Users/Claims?id=` | Assign/remove claims using claim definitions |
| Roles | `/Admin/Roles` | Create and delete security roles |
| Claim Definitions | `/Admin/ClaimDefinitions` | Define claim types and allowed values |
| Edit Claim Def | `/Admin/ClaimDefinitions/Edit?id=` | Create/edit a claim definition |

## Quick Start

```bash
dotnet add package Benday.Identity.CosmosDb.UI
```

```csharp
using Benday.Identity.CosmosDb.UI;
using Benday.CosmosDb.Utilities;

var cosmosConfig = builder.Configuration.GetCosmosConfig();

builder.Services.AddCosmosIdentityWithUI(cosmosConfig);
builder.Services.AddRazorPages();

// ...

app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
```

## Customization

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.CookieName = "MyApp.Auth";
        options.CookieExpiration = TimeSpan.FromDays(30);
        options.AllowRegistration = false;       // disable self-registration
        options.AdminRoleName = "SuperAdmin";    // custom admin role
        options.RequireConfirmedEmail = true;     // require email confirmation
    },
    identity =>
    {
        identity.Password.RequiredLength = 12;
        identity.Lockout.MaxFailedAccessAttempts = 3;
    });
```

### All Options

| Option | Default | Description |
|---|---|---|
| `UsersContainerName` | `CosmosConfig.ContainerName` | Container for user documents |
| `RolesContainerName` | `CosmosConfig.ContainerName` | Container for role documents |
| `CookieName` | `"Identity.Auth"` | Authentication cookie name |
| `LoginPath` | `"/Account/Login"` | Login page path |
| `LogoutPath` | `"/Account/Logout"` | Logout page path |
| `AccessDeniedPath` | `"/Account/AccessDenied"` | Access denied page path |
| `CookieExpiration` | 14 days | Cookie expiration time |
| `SlidingExpiration` | `true` | Whether to use sliding expiration |
| `AllowRegistration` | `true` | Whether self-registration is allowed |
| `AdminRoleName` | `"UserAdmin"` | Role name required for admin pages |
| `RequireConfirmedEmail` | `false` | Whether email confirmation is required before sign-in |
| `ShowRememberMe` | `true` | Whether to show "Remember me" checkbox on login |
| `RememberMeDefaultValue` | `true` | Default checked state of "Remember me" |
| `FromEmailAddress` | `""` | "From" address used by `SmtpCosmosIdentityEmailSender` |
| `EnablePasskeys` | `true` | Whether passkey (WebAuthn) authentication is enabled |
| `PasskeyServerDomain` | `null` | WebAuthn Relying Party ID (domain) |
| `PasskeyResidentKeyRequirement` | `null` | Whether new passkeys must be discoverable: `"required"`, `"preferred"` or `"discouraged"`. Null uses the ASP.NET Core Identity default (`"preferred"`) |
| `PasskeyAuthenticatorNames` | empty | Authenticator names by AAGUID, added to the built-in names used to label unnamed passkeys |
| `ClaimDefinitionsContainerName` | `CosmosConfig.ContainerName` | Container for claim definition documents |
| `LoginPageMessage` | `null` | Optional informational message rendered above the sign-in form. Hidden when null/empty |

## Login Page Message

Set `LoginPageMessage` to display an informational banner above the sign-in form on `/Account/Login`. Useful for things like seeded test credentials in dev environments or scheduled-maintenance notices. Newlines in the message are preserved, and HTML is escaped — so arbitrary text is safe.

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.LoginPageMessage =
            "Sample app default credentials:\n" +
            "Email: admin@test.org\n" +
            "Password: password";
    });
```

When the option is null or empty (the default), nothing is rendered. Gate it on environment if you don't want it to appear outside development:

```csharp
options.LoginPageMessage = builder.Environment.IsDevelopment()
    ? "Test credentials: admin@test.org / password"
    : null;
```

## Passkeys

Passkey (WebAuthn) sign-in is on by default (`EnablePasskeys`). The login page offers the user's passkeys in the email field's autofill and has a "Sign in with passkey" button, and users add and remove passkeys at `/Account/ManagePasskeys`.

### Passkey names

A passkey that the user registers without a name is named after the authenticator that created it: iCloud Keychain, Windows Hello, Google Password Manager, 1Password or Bitwarden. Passkeys that were registered with an earlier version of this package show the authenticator name as well. Add names for other authenticators, or change a built-in one, by AAGUID:

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    configureOptions: options =>
    {
        options.PasskeyAuthenticatorNames[new Guid("2fc0579f-8113-47ea-b116-bb5a8db9202a")] = "YubiKey 5 NFC";
    });
```

The community-maintained list at https://github.com/passkeydeveloper/passkey-authenticator-aaguids has the AAGUIDs of most authenticators. To get the name in your own code, call `CosmosPasskeyAuthenticators.GetDisplayName(passkey)`.

### Quick sign-in from any page

Browsers cannot tell a site whether the user has a passkey for it. What newer browsers can do is check for themselves and show their sign-in chooser at once if they find one (WebAuthn "immediate UI mode", in Chrome at the time of writing). To use it, mark your link to the login page and load the passkey script on the pages that show the link:

```html
<a href="/Account/Login" data-passkey-quick-signin>Log in</a>

<script src="/_content/Benday.Identity.CosmosDb.UI/js/passkey.js"></script>
```

When the user clicks the link:

- If the browser supports immediate UI mode and holds a passkey for the site, it shows its sign-in chooser, and the user is signed in without seeing the login page.
- In every other case (another browser, no passkey on the device, or the user dismisses the chooser) the link opens the login page as usual.

A `ReturnUrl` query string on the link is honored, and so is a `data-return-url` attribute. The sign-in uses the `RememberMeDefaultValue` option for "Remember me". For a button or a link that is added to the page later, call `startPasskeyQuickSignIn(loginUrl, returnUrl)` from a click handler (it resolves to `false` when you should navigate to the login page yourself) or `enablePasskeyQuickSignIn(rootElement)` to wire up new elements.

### Keeping passkey providers in sync

When a user deletes a passkey from their account, the copy in their password manager or operating system would otherwise still be offered at sign-in and then fail. The pages use the WebAuthn Signal API to prevent that, in browsers that have it:

- `/Account/ManagePasskeys` tells the browser which passkeys the account currently has and what the user is called. The passkey provider can then remove the others and show the current user name.
- When a passkey is presented at sign-in that no account has, the login page tells the browser, and the passkey provider can remove it.

Nothing needs to be configured. If you set `PasskeyServerDomain`, the same value is used as the relying party ID for these signals.

### passkey.js

`/_content/Benday.Identity.CosmosDb.UI/js/passkey.js` has the browser code that the pages use, and you can call it from your own pages:

| Function | Purpose |
|----------|---------|
| `isPasskeySupported()` | Whether the browser supports passkeys |
| `getPasskeyCapabilities()` | What the browser's WebAuthn client supports (`conditionalGet`, `immediateGet`, the signal methods, and so on) |
| `isPasskeyAutofillSupported()` | Whether passkeys can be offered through autofill |
| `isPasskeyImmediateSignInSupported()` | Whether the browser supports immediate UI mode |
| `startPasskeyQuickSignIn(loginUrl, returnUrl)` | Quick sign-in from a click handler |
| `enablePasskeyQuickSignIn(root)` | Wires up `data-passkey-quick-signin` elements. Runs automatically when the page loads |
| `signalUnknownPasskey(rpId, credentialId)` | Reports a passkey that the server does not recognize |
| `signalAcceptedPasskeys(rpId, userId, credentialIds)` | Reports the complete list of a user's passkeys |
| `signalPasskeyUserDetails(rpId, userId, name, displayName)` | Reports the user's current name |

## Password Reset & Email Confirmation

These flows require a working email sender. By default a no-op sender is registered (emails are silently skipped).

**Option 1: Built-in SMTP sender**

```csharp
builder.Services.AddSingleton(new SmtpClient("smtp.yourserver.com")
{
    Port = 587,
    Credentials = new NetworkCredential("user", "password"),
    EnableSsl = true
});

// Register BEFORE AddCosmosIdentityWithUI (it uses TryAddSingleton)
builder.Services.AddSingleton<ICosmosIdentityEmailSender, SmtpCosmosIdentityEmailSender>();

builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options => { options.FromEmailAddress = "noreply@yourapp.com"; });
```

**Option 2: Custom sender (SendGrid, SES, etc.)**

Implement `ICosmosIdentityEmailSender` and register it before `AddCosmosIdentityWithUI()`:

```csharp
public class SendGridEmailSender : ICosmosIdentityEmailSender
{
    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        // Your implementation here
    }
}

builder.Services.AddSingleton<ICosmosIdentityEmailSender, SendGridEmailSender>();
builder.Services.AddCosmosIdentityWithUI(cosmosConfig);
```

## Blazor: RedirectToLogin

```razor
<AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(MainLayout)">
    <NotAuthorized>
        <RedirectToLogin />
    </NotAuthorized>
</AuthorizeRouteView>
```

## Seed Admin User

```csharp
if (args.Contains("--seed-admin"))
{
    await CosmosIdentitySeeder.SeedAdminUserInteractive(app.Services);
    return;
}
```

Then run: `dotnet run -- --seed-admin`

## Admin Pages

The admin dashboard at `/Admin` is protected by the `CosmosIdentityAdmin` authorization policy (requires the role specified by `AdminRoleName`, default `"UserAdmin"`). The `CosmosIdentitySeeder` automatically assigns this role when seeding.

The admin section includes full user management (create, edit, lock/unlock, reset password, delete), role management, claim definition management (with optional allowed values), and user role/claim assignment.

**Navigation flow:** Navbar -> My Account (`/Account`) -> Admin Dashboard (shown only for admins) -> Users / Roles / Claim Definitions

## License

MIT License - see LICENSE file for details.
