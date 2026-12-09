using System.Security.Claims;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Authorization;

public sealed class SystemAdminRequirement : IAuthorizationRequirement
{
}

public sealed class SystemAdminHandler : AuthorizationHandler<SystemAdminRequirement>
{
    private readonly AppDbContext _context;

    public SystemAdminHandler(AppDbContext context)
    {
        _context = context;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SystemAdminRequirement requirement)
    {
        var userIdValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdValue, out var userId))
            return;

        if (await _context.Users.AnyAsync(user =>
                user.Id == userId &&
                user.IsActive &&
                user.SystemRole == "system_admin"))
            context.Succeed(requirement);
    }
}
