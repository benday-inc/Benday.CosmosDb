namespace Benday.Identity.CosmosDb;

/// <summary>
/// Configuration options for the Cosmos Identity registration.
/// </summary>
public class CosmosIdentityOptions
{
    /// <summary>
    /// The Cosmos DB container name for storing users.
    /// Defaults to the ContainerName from the CosmosConfig passed to AddCosmosIdentity.
    /// Can be overridden via the configureOptions callback.
    /// </summary>
    public string UsersContainerName { get; set; } = "Users";

    /// <summary>
    /// The Cosmos DB container name for storing roles.
    /// Defaults to the ContainerName from the CosmosConfig passed to AddCosmosIdentity.
    /// Can be overridden via the configureOptions callback.
    /// </summary>
    public string RolesContainerName { get; set; } = "Roles";

    /// <summary>
    /// The Cosmos DB container name for storing claim definitions.
    /// Defaults to the ContainerName from the CosmosConfig passed to AddCosmosIdentity.
    /// Can be overridden via the configureOptions callback.
    /// </summary>
    public string ClaimDefinitionsContainerName { get; set; } = "ClaimDefinitions";

    /// <summary>
    /// The name of the authentication cookie. Default: "Identity.Auth".
    /// </summary>
    public string CookieName { get; set; } = "Identity.Auth";

    /// <summary>
    /// The path to the login page. Default: "/Account/Login".
    /// </summary>
    public string LoginPath { get; set; } = "/Account/Login";

    /// <summary>
    /// The path to the logout page. Default: "/Account/Logout".
    /// </summary>
    public string LogoutPath { get; set; } = "/Account/Logout";

    /// <summary>
    /// The path to the access denied page. Default: "/Account/AccessDenied".
    /// </summary>
    public string AccessDeniedPath { get; set; } = "/Account/AccessDenied";

    /// <summary>
    /// The cookie expiration time. Default: 14 days.
    /// </summary>
    public TimeSpan CookieExpiration { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// Whether to use sliding expiration for the cookie. Default: true.
    /// </summary>
    public bool SlidingExpiration { get; set; } = true;

    /// <summary>
    /// Whether self-registration is allowed. Default: true.
    /// When false, the Register page returns a 404 NotFound (for private sites).
    /// </summary>
    public bool AllowRegistration { get; set; } = true;

    /// <summary>
    /// The role name required for admin pages. Default: "UserAdmin".
    /// </summary>
    public string AdminRoleName { get; set; } = "UserAdmin";

    /// <summary>
    /// Whether to require confirmed email before sign-in. Default: false.
    /// When true, newly registered users must confirm their email before they can log in.
    /// </summary>
    public bool RequireConfirmedEmail { get; set; } = false;

    /// <summary>
    /// Whether to show the "Remember me" checkbox on the login page. Default: true.
    /// When false, the checkbox is hidden and the login uses <see cref="RememberMeDefaultValue"/> for persistence.
    /// </summary>
    public bool ShowRememberMe { get; set; } = true;

    /// <summary>
    /// The default checked state of the "Remember me" checkbox. Default: true.
    /// Also used as the isPersistent value when <see cref="ShowRememberMe"/> is false.
    /// </summary>
    public bool RememberMeDefaultValue { get; set; } = true;

    /// <summary>
    /// The "From" email address used by SmtpCosmosIdentityEmailSender.
    /// Default: "" (empty — must be configured before using the SMTP sender).
    /// </summary>
    public string FromEmailAddress { get; set; } = string.Empty;

    /// <summary>
    /// Whether passkey (WebAuthn) authentication is enabled. Default: true.
    /// When true, the login page shows a "Sign in with passkey" button and
    /// passkey management pages are accessible.
    /// </summary>
    public bool EnablePasskeys { get; set; } = true;

    /// <summary>
    /// The WebAuthn Relying Party ID (domain). Default: null (uses host header).
    /// Set this explicitly in production (e.g., "contoso.com").
    /// </summary>
    public string? PasskeyServerDomain { get; set; }

    /// <summary>
    /// Whether newly registered passkeys must be discoverable ("resident") credentials:
    /// "required", "preferred", or "discouraged". Default: null (uses the ASP.NET Core
    /// Identity default, "preferred").
    /// Only discoverable passkeys are offered by the login page's passkey autofill, so
    /// set this to "required" to guarantee every new passkey shows up there.
    /// </summary>
    public string? PasskeyResidentKeyRequirement { get; set; }

    /// <summary>
    /// Authenticator names by AAGUID, used to label a passkey that the user did not name
    /// (for example "YubiKey 5"). Entries here are added to, and take precedence over,
    /// the built-in names in <see cref="CosmosPasskeyAuthenticators"/>.
    /// </summary>
    public Dictionary<Guid, string> PasskeyAuthenticatorNames { get; } = new();

    /// <summary>
    /// The tenant ID used for all identity data stored in Cosmos DB.
    /// Defaults to <see cref="CosmosIdentityConstants.SystemTenantId"/> ("SYSTEM").
    /// Override this if you need identity data partitioned under a different tenant.
    /// </summary>
    public string IdentityTenantId { get; set; } = CosmosIdentityConstants.SystemTenantId;

    /// <summary>
    /// Optional informational message rendered above the sign-in form on the
    /// login page. Use for things like seeded test credentials in dev or a
    /// scheduled-maintenance notice. When null or empty, nothing is rendered.
    /// Newlines are preserved (CSS <c>white-space: pre-line</c>); HTML is
    /// escaped, so this is safe for arbitrary text.
    /// </summary>
    public string? LoginPageMessage { get; set; }
}
