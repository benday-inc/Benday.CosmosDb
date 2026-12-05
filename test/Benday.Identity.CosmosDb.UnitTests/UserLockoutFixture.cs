using Benday.Common.Testing;
using Benday.Identity.CosmosDb.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Benday.Identity.CosmosDb.UnitTests;

public class UserLockoutFixture : TestClassBase
{
    private static readonly DateTimeOffset Now = new(2030, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public UserLockoutFixture(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static IServiceProvider CreateServices(bool registerTimeProvider)
    {
        var services = new ServiceCollection();

        if (registerTimeProvider)
        {
            services.AddSingleton<TimeProvider>(new FixedTimeProvider());
        }

        return services.BuildServiceProvider();
    }

    [Fact]
    public void IsLockedOut_UsesRegisteredTimeProvider()
    {
        var services = CreateServices(registerTimeProvider: true);

        // Both dates are in the future by the system clock, so only the registered
        // time provider can tell them apart.
        var lockedOut = new CosmosIdentityUser { LockoutEnd = Now.AddMinutes(1) };
        var expired = new CosmosIdentityUser { LockoutEnd = Now.AddMinutes(-1) };

        Assert.True(UserLockout.IsLockedOut(lockedOut, services));
        Assert.False(UserLockout.IsLockedOut(expired, services));
    }

    [Fact]
    public void IsLockedOut_NoRegisteredTimeProvider_UsesSystemClock()
    {
        var services = CreateServices(registerTimeProvider: false);

        var lockedOut = new CosmosIdentityUser { LockoutEnd = DateTimeOffset.UtcNow.AddHours(1) };
        var expired = new CosmosIdentityUser { LockoutEnd = DateTimeOffset.UtcNow.AddHours(-1) };

        Assert.True(UserLockout.IsLockedOut(lockedOut, services));
        Assert.False(UserLockout.IsLockedOut(expired, services));
    }

    [Fact]
    public void IsLockedOut_NoLockoutEnd_ReturnsFalse()
    {
        Assert.False(UserLockout.IsLockedOut(new CosmosIdentityUser(), CreateServices(registerTimeProvider: true)));
    }
}
