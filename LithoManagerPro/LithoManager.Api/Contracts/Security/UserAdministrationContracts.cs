using LithoManager.Application.Features.Security.UserAdministration;

namespace LithoManager.Api.Contracts.Security;

public sealed class CreateUserAccountRequest
{
    public string? EmailAddress { get; init; }

    public string? RoleCode { get; init; }

    public int? EmployeeId { get; init; }
}

public sealed class ChangeUserRoleRequest
{
    public string? RoleCode { get; init; }

    public string? ExpectedRowVersion { get; init; }
}

public sealed class SetUserStatusRequest
{
    public bool IsActive { get; init; }

    public string? ExpectedRowVersion { get; init; }
}

public sealed class ResetUserPasswordRequest
{
    public string? ExpectedRowVersion { get; init; }
}

public sealed record UserAccountResponse(
    int UserId,
    string EmailAddress,
    string RoleCode,
    string RoleDisplayName,
    bool IsActive,
    bool RequiresPasswordChange,
    DateTime? TemporaryPasswordExpiresAtUtc,
    bool IsLockedOut,
    DateTime? LockoutEndAtUtc,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc,
    int? EmployeeId,
    string? EmployeeName,
    string RowVersion);

/// <summary>
/// Returned when a temporary password is issued. It is shown once and is
/// never stored in plain text.
/// </summary>
public sealed record UserAccountWithTemporaryPasswordResponse(
    UserAccountResponse User,
    string TemporaryPassword);

public sealed record AssignableRolesResponse(
    IReadOnlyList<string> RoleCodes);

internal static class UserAdministrationResponseMapper
{
    public static UserAccountResponse Map(UserAccountData user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new UserAccountResponse(
            user.UserId,
            user.EmailAddress,
            user.RoleCode,
            user.RoleDisplayName,
            user.IsActive,
            user.RequiresPasswordChange,
            user.TemporaryPasswordExpiresAtUtc,
            user.IsLockedOut,
            user.LockoutEndAtUtc,
            user.LastLoginAtUtc,
            user.CreatedAtUtc,
            user.EmployeeId,
            user.EmployeeName,
            Convert.ToBase64String(user.RowVersion));
    }
}
