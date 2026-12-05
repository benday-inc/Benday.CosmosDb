using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace Benday.Identity.CosmosDb.UI.Pages.Account;

[Authorize]
public class ManagePasskeysModel : PageModel
{
    private readonly UserManager<CosmosIdentityUser> _userManager;
    private readonly SignInManager<CosmosIdentityUser> _signInManager;
    private readonly CosmosIdentityOptions _options;

    public ManagePasskeysModel(
        UserManager<CosmosIdentityUser> userManager,
        SignInManager<CosmosIdentityUser> signInManager,
        CosmosIdentityOptions options)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _options = options;
    }

    public IList<UserPasskeyInfo> Passkeys { get; set; } = new List<UserPasskeyInfo>();

    public string? StatusMessage { get; set; }

    /// <summary>
    /// The WebAuthn relying party ID, for the browser's passkey signal methods.
    /// </summary>
    public string PasskeyRelyingPartyId { get; private set; } = string.Empty;

    /// <summary>
    /// The user's WebAuthn user handle (Base64Url), for the browser's passkey signal methods.
    /// </summary>
    public string PasskeyUserHandle { get; private set; } = string.Empty;

    /// <summary>
    /// The user name that passkey providers show for the user's passkeys.
    /// </summary>
    public string PasskeyUserName { get; private set; } = string.Empty;

    /// <summary>
    /// The Base64Url credential IDs of the user's passkeys, as a JSON array.
    /// </summary>
    public string PasskeyCredentialIdsJson => JsonSerializer.Serialize(
        Passkeys.Select(passkey => WebEncoders.Base64UrlEncode(passkey.CredentialId)));

    /// <summary>
    /// The name to show for a passkey: its own name, otherwise the name of the
    /// authenticator that created it.
    /// </summary>
    public string GetDisplayName(UserPasskeyInfo passkey)
    {
        return CosmosPasskeyAuthenticators.GetDisplayName(passkey, _options.PasskeyAuthenticatorNames);
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!_options.EnablePasskeys)
        {
            return NotFound();
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound();
        }

        await LoadPasskeysAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostRegisterOptionsAsync()
    {
        if (!_options.EnablePasskeys)
        {
            return NotFound();
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound();
        }

        var userId = await _userManager.GetUserIdAsync(user);
        var userName = await _userManager.GetUserNameAsync(user) ?? "User";

        var optionsJson = await _signInManager.MakePasskeyCreationOptionsAsync(new()
        {
            Id = userId,
            Name = userName,
            DisplayName = userName
        });

        return Content(optionsJson, "application/json");
    }

    public async Task<IActionResult> OnPostRegisterAsync(string credentialJson, string? passkeyName)
    {
        if (!_options.EnablePasskeys)
        {
            return NotFound();
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound();
        }

        var attestationResult = await _signInManager.PerformPasskeyAttestationAsync(credentialJson);
        if (!attestationResult.Succeeded)
        {
            StatusMessage = "Failed to register passkey.";
            await LoadPasskeysAsync(user);
            return Page();
        }

        var passkey = attestationResult.Passkey;
        if (!string.IsNullOrWhiteSpace(passkeyName))
        {
            passkey.Name = passkeyName.Trim();
        }
        else if (CosmosPasskeyAuthenticators.TryGetDefaultDisplayName(
            passkey, _options.PasskeyAuthenticatorNames, out var defaultName))
        {
            // The user gave no name, so use the authenticator's, e.g. "iCloud Keychain".
            passkey.Name = defaultName;
        }

        var result = await _userManager.AddOrUpdatePasskeyAsync(user, passkey);
        if (!result.Succeeded)
        {
            StatusMessage = "Failed to store passkey.";
            await LoadPasskeysAsync(user);
            return Page();
        }

        StatusMessage = "Passkey registered successfully.";
        await LoadPasskeysAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string credentialId)
    {
        if (!_options.EnablePasskeys)
        {
            return NotFound();
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return NotFound();
        }

        if (string.IsNullOrEmpty(credentialId))
        {
            StatusMessage = "Invalid passkey identifier.";
            await LoadPasskeysAsync(user);
            return Page();
        }

        // Decode the Base64Url credential ID to byte[]
        var credentialIdBytes = Convert.FromBase64String(
            credentialId.Replace('-', '+').Replace('_', '/').PadRight(
                credentialId.Length + (4 - credentialId.Length % 4) % 4, '='));

        await _userManager.RemovePasskeyAsync(user, credentialIdBytes);

        StatusMessage = "Passkey deleted successfully.";
        await LoadPasskeysAsync(user);
        return Page();
    }

    private async Task LoadPasskeysAsync(CosmosIdentityUser user)
    {
        Passkeys = await _userManager.GetPasskeysAsync(user);
        PasskeyRelyingPartyId = PasskeyUiHelper.GetRelyingPartyId(HttpContext);
        PasskeyUserHandle = PasskeyUiHelper.GetUserHandle(await _userManager.GetUserIdAsync(user));
        PasskeyUserName = await _userManager.GetUserNameAsync(user) ?? string.Empty;
    }
}
