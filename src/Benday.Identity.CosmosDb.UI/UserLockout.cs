using Microsoft.Extensions.DependencyInjection;

namespace Benday.Identity.CosmosDb.UI;

/// <summary>
/// Lockout checks for the admin pages.
/// </summary>
public static class UserLockout
{
    /// <summary>
    /// Whether the user is locked out right now. The current time comes from the
    /// <see cref="TimeProvider"/> registered with the application, the same clock that
    /// ASP.NET Core Identity uses from version 11 on, and otherwise from the system clock.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="services">The request's service provider.</param>
    /// <returns>True when the user's lockout end date is in the future.</returns>
    public static bool IsLockedOut(CosmosIdentityUser user, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(services);

        var timeProvider = services.GetService<TimeProvider>() ?? TimeProvider.System;

        return user.LockoutEnd.HasValue && user.LockoutEnd > timeProvider.GetUtcNow();
    }
}
