#nullable enable

using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.Tasks;
using GameSphere_backend.Authorization;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Admin;

/// <summary>
/// Exercises the registered admin policy against the database, independently of any endpoint.
/// </summary>
public sealed class ActiveAdminPolicyTests : AdminTestBase, IClassFixture<PostgreSqlFixture>
{
    public ActiveAdminPolicyTests(PostgreSqlFixture database)
        : base(database)
    {
    }

    [Theory]
    [InlineData(ClaimTypes.NameIdentifier)]
    [InlineData(JwtRegisteredClaimNames.Sub)]
    public async Task Active_admin_is_authorized(string idClaimType)
        => Assert.True(await IsAuthorizedAsync(CreatePrincipal(idClaimType, AdminId)));

    [Fact]
    public async Task Inactive_admin_is_rejected()
        => Assert.False(await IsAuthorizedAsync(CreatePrincipal(ClaimTypes.NameIdentifier, InactiveAdminId)));

    [Fact]
    public async Task User_claiming_the_admin_role_is_rejected()
        => Assert.False(await IsAuthorizedAsync(CreatePrincipal(ClaimTypes.NameIdentifier, UserId)));

    [Fact]
    public async Task Anonymous_principal_is_rejected()
        => Assert.False(await IsAuthorizedAsync(new ClaimsPrincipal(new ClaimsIdentity())));

    private static ClaimsPrincipal CreatePrincipal(string idClaimType, int userId) => new(new ClaimsIdentity(
        [
            new Claim(idClaimType, userId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Role, "Admin"),
        ],
        "test"));

    private async Task<bool> IsAuthorizedAsync(ClaimsPrincipal principal)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(principal, null, ActiveAdminRequirement.PolicyName);
        return result.Succeeded;
    }
}
