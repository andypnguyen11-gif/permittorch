using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.Auth;

/// <summary>Resolves the Firebase `sub` claim (uid) to an AppUser, auto-provisioning
/// AppUser + personal Organization + EmailPreference(None) on first authenticated
/// request (Architecture.md §5). Scoped: caches the lookup per request.</summary>
public sealed class CurrentUserService(AppDbContext db)
{
    private AppUser? _cached;

    public async Task<AppUser?> GetOrProvisionAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var sub = principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(sub)) return null;
        if (_cached?.FirebaseUid == sub) return _cached;

        var user = await db.AppUsers.Include(u => u.Organization)
            .FirstOrDefaultAsync(u => u.FirebaseUid == sub, ct);
        user ??= await ProvisionAsync(sub, VerifiedEmailOrFallback(principal, sub), ct);
        await AdoptVerifiedEmailAsync(user, principal, sub, ct);
        return _cached = user;
    }

    public const string PlaceholderDomain = "@unknown.permittorch.invalid";

    /// <summary>True while no verified address is on file: nothing can be emailed to this account.</summary>
    public static bool IsPlaceholder(string email) =>
        email.EndsWith(PlaceholderDomain, StringComparison.OrdinalIgnoreCase);

    // An account created before its email was verified holds a placeholder. Once Firebase says the
    // address is verified, it replaces the placeholder. A real address on file is never replaced.
    private async Task AdoptVerifiedEmailAsync(AppUser user, ClaimsPrincipal principal, string sub, CancellationToken ct)
    {
        if (!IsPlaceholder(user.Email)) return;
        var claimed = VerifiedEmailOrFallback(principal, sub);
        if (IsPlaceholder(claimed)) return;

        var placeholder = user.Email;
        user.Email = claimed;
        if (user.Organization.Name == placeholder) user.Organization.Name = claimed;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The `email` claim is trusted only when Firebase says it is verified;
    /// otherwise anyone could sign up as someone else's address and receive their digests.</summary>
    public static string VerifiedEmailOrFallback(ClaimsPrincipal principal, string sub)
    {
        var email = principal.FindFirstValue("email");
        var verified = string.Equals(principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        return verified && !string.IsNullOrWhiteSpace(email) ? email : $"{sub}{PlaceholderDomain}";
    }

    public async Task<AppUser> RequireAsync(ClaimsPrincipal principal, CancellationToken ct) =>
        await GetOrProvisionAsync(principal, ct)
            ?? throw new InvalidOperationException(
                "Authenticated principal has no sub claim; endpoint must require the User policy.");

    private async Task<AppUser> ProvisionAsync(string sub, string email, CancellationToken ct)
    {
        var org = new Organization { Id = Guid.NewGuid(), Name = email };
        var user = new AppUser
        {
            Id = Guid.NewGuid(), FirebaseUid = sub, Email = email,
            OrganizationId = org.Id, Organization = org, Role = UserRole.Member,
        };
        var pref = new EmailPreference { Id = Guid.NewGuid(), UserId = user.Id, Frequency = DigestFrequency.None };
        db.Organizations.Add(org);
        db.AppUsers.Add(user);
        db.EmailPreferences.Add(pref);
        try
        {
            await db.SaveChangesAsync(ct);
            return user;
        }
        catch (DbUpdateException)
        {
            // Concurrent first request won the app_users(firebase_uid) unique index — use theirs.
            db.ChangeTracker.Clear();
            return await db.AppUsers.Include(u => u.Organization).FirstAsync(u => u.FirebaseUid == sub, ct);
        }
    }
}
