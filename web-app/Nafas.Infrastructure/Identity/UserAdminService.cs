using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;
using Nafas.Domain.Constants;
using Nafas.Infrastructure.Data;

namespace Nafas.Infrastructure.Identity;

public sealed class UserAdminService : IUserAdminService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly NafasDbContext _db;

    public UserAdminService(UserManager<ApplicationUser> users, NafasDbContext db)
    {
        _users = users;
        _db = db;
    }

    public async Task<IReadOnlyList<AdminUserInfo>> ListUsersAsync(CancellationToken ct = default)
    {
        var users = await _users.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync(ct);
        var counts = (await _db.Analyses.AsNoTracking()
                .GroupBy(a => a.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => x.UserId, x => x.Count);

        var result = new List<AdminUserInfo>(users.Count);
        foreach (var u in users)
        {
            var roles = await _users.GetRolesAsync(u);
            result.Add(new AdminUserInfo(
                u.Id,
                u.Email ?? u.UserName ?? string.Empty,
                u.DisplayName,
                roles.FirstOrDefault() ?? string.Empty,
                u.LockoutEnd is { } end && end > DateTimeOffset.UtcNow,
                u.CreatedAtUtc,
                counts.GetValueOrDefault(u.Id)));
        }
        return result;
    }

    public async Task<IReadOnlyDictionary<string, int>> CountByRoleAsync(CancellationToken ct = default)
    {
        var result = new Dictionary<string, int>();
        foreach (var role in AppRoles.All)
            result[role] = (await _users.GetUsersInRoleAsync(role)).Count;
        return result;
    }

    public async Task<string?> SetRoleAsync(string actingAdminId, string userId, string role, CancellationToken ct = default)
    {
        if (!AppRoles.All.Contains(role)) return "invalid_role";

        var user = await _users.FindByIdAsync(userId);
        if (user is null) return "user_not_found";

        var current = await _users.GetRolesAsync(user);
        if (current.Contains(role) && current.Count == 1) return null;

        if (current.Contains(AppRoles.Admin) && role != AppRoles.Admin)
        {
            if (user.Id == actingAdminId) return "cannot_demote_self";
            if ((await _users.GetUsersInRoleAsync(AppRoles.Admin)).Count < 2) return "last_admin";
        }

        if (current.Count > 0) await _users.RemoveFromRolesAsync(user, current);
        var added = await _users.AddToRoleAsync(user, role);
        return added.Succeeded ? null : "update_failed";
    }

    public async Task<string?> SetLockedAsync(string actingAdminId, string userId, bool locked, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return "user_not_found";
        if (locked && user.Id == actingAdminId) return "cannot_lock_self";

        await _users.SetLockoutEnabledAsync(user, true);
        var result = await _users.SetLockoutEndDateAsync(user, locked ? DateTimeOffset.UtcNow.AddYears(100) : null);
        return result.Succeeded ? null : "update_failed";
    }
}
