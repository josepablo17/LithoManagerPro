using LithoManager.Application.Features.Authentication.Login;

namespace LithoManager.Application.Features.Security.UserAdministration;

public static class RoleCodes
{
    public const string SuperAdministrator = "SuperAdministrator";
    public const string HumanResourcesAdministrator = "HumanResourcesAdministrator";
    public const string HumanResourcesStaff = "HumanResourcesStaff";
    public const string Employee = "Employee";

    public static readonly IReadOnlyList<string> All =
    [
        SuperAdministrator,
        HumanResourcesAdministrator,
        HumanResourcesStaff,
        Employee,
    ];

    /// <summary>
    /// Roles the actor may assign. Mirrors
    /// Security.AuthorizeUserAdministrationActor, which is the authority.
    /// </summary>
    public static IReadOnlyList<string> AssignableBy(string? actorRoleCode)
    {
        return actorRoleCode switch
        {
            SuperAdministrator => All,
            HumanResourcesAdministrator => [HumanResourcesStaff, Employee],
            _ => [],
        };
    }
}

public enum UserAdministrationErrorCode
{
    None = 0,
    InvalidRequest = 1,
    AccessNotAvailable = 2,
    RoleNotAllowed = 3,
    RoleNotFound = 4,
    DuplicateEmail = 5,
    EmployeeNotFound = 6,
    EmployeeInactive = 7,
    EmployeeAlreadyLinked = 8,
    UserNotFound = 9,
    ConcurrencyConflict = 10,
    SelfModification = 11,
    InvalidState = 12,
}

public sealed class UserAdministrationPersistenceException : Exception
{
    public UserAdministrationPersistenceException(
        UserAdministrationErrorCode errorCode,
        string message,
        Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    public UserAdministrationErrorCode ErrorCode { get; }
}

public sealed class UserAccountData
{
    public int UserId { get; init; }
    public string EmailAddress { get; init; } = string.Empty;
    public int RoleId { get; init; }
    public string RoleCode { get; init; } = string.Empty;
    public string RoleDisplayName { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public bool RequiresPasswordChange { get; init; }
    public DateTime? TemporaryPasswordExpiresAtUtc { get; init; }
    public bool IsLockedOut { get; init; }
    public DateTime? LockoutEndAtUtc { get; init; }
    public int FailedLoginAttempts { get; init; }
    public DateTime? LastLoginAtUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public int? EmployeeId { get; init; }
    public string? EmployeeName { get; init; }
    public byte[] RowVersion { get; init; } = [];
}

public enum UserAccountAction
{
    ChangeRole,
    Deactivate,
    Activate,
    ResetPassword,
}

public sealed record CreateUserAccountCommand(
    string? EmailAddress,
    string? RoleCode,
    int? EmployeeId,
    int ActorUserId,
    AuthenticationRequestContext RequestContext);

public sealed record ChangeUserRoleCommand(
    int UserId,
    string? RoleCode,
    byte[]? ExpectedRowVersion,
    int ActorUserId,
    AuthenticationRequestContext RequestContext);

public sealed record SetUserStatusCommand(
    int UserId,
    bool IsActive,
    byte[]? ExpectedRowVersion,
    int ActorUserId,
    AuthenticationRequestContext RequestContext);

public sealed record ResetUserPasswordCommand(
    int UserId,
    byte[]? ExpectedRowVersion,
    int ActorUserId,
    AuthenticationRequestContext RequestContext);

/// <summary>
/// Result of an administrative action. <see cref="TemporaryPassword"/> is
/// only set when one was issued, and it is the only time it is available:
/// the database keeps just its hash.
/// </summary>
public sealed record UserAccountResult(
    bool IsSuccessful,
    UserAdministrationErrorCode ErrorCode,
    UserAccountData? User,
    string? TemporaryPassword)
{
    public static UserAccountResult Success(
        UserAccountData user,
        string? temporaryPassword = null)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new UserAccountResult(true, UserAdministrationErrorCode.None, user, temporaryPassword);
    }

    public static UserAccountResult Failure(UserAdministrationErrorCode errorCode)
    {
        if (errorCode == UserAdministrationErrorCode.None)
        {
            throw new ArgumentException(
                "A failure result must contain an error code.",
                nameof(errorCode));
        }

        return new UserAccountResult(false, errorCode, null, null);
    }
}
