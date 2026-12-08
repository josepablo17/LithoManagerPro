using LithoManager.Application.Abstractions.Persistence;
using LithoManager.Application.Features.Authentication.Login;
using LithoManager.Application.Features.Security.UserAdministration;

namespace LithoManager.UnitTests.TestDoubles.Persistence;

internal sealed class FakeUserAdministrationRepository : IUserAdministrationRepository
{
    public UserAccountData UserToReturn { get; set; } = new()
    {
        UserId = 10,
        EmailAddress = "ana@lithomanager.local",
        RoleCode = RoleCodes.Employee,
        RoleDisplayName = "Employee",
        IsActive = true,
        RowVersion = [0, 0, 0, 0, 0, 0, 0, 1],
    };

    public UserAdministrationPersistenceException? ExceptionToThrow { get; set; }

    public int CallCount { get; private set; }

    public string? CreatedEmailAddress { get; private set; }

    public string? CreatedRoleCode { get; private set; }

    public int? CreatedEmployeeId { get; private set; }

    public UserAccountAction? Action { get; private set; }

    public string? RoleCode { get; private set; }

    public string? PasswordHash { get; private set; }

    public DateTime? TemporaryPasswordExpiresAtUtc { get; private set; }

    public Task<IReadOnlyList<UserAccountData>> GetUserAccountsAsync(
        string? searchTerm,
        string? roleCode,
        bool? isActive,
        CancellationToken cancellationToken)
    {
        CallCount++;
        RoleCode = roleCode;
        return Task.FromResult<IReadOnlyList<UserAccountData>>([UserToReturn]);
    }

    public Task<UserAccountData> CreateUserAccountAsync(
        string emailAddress,
        string roleCode,
        string passwordHash,
        DateTime temporaryPasswordExpiresAtUtc,
        int? employeeId,
        int actorUserId,
        AuthenticationRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        CallCount++;
        ThrowIfConfigured();

        CreatedEmailAddress = emailAddress;
        CreatedRoleCode = roleCode;
        CreatedEmployeeId = employeeId;
        PasswordHash = passwordHash;
        TemporaryPasswordExpiresAtUtc = temporaryPasswordExpiresAtUtc;

        return Task.FromResult(UserToReturn);
    }

    public Task<UserAccountData> UpdateUserAccountAsync(
        int userId,
        UserAccountAction action,
        byte[] expectedRowVersion,
        string? roleCode,
        string? passwordHash,
        DateTime? temporaryPasswordExpiresAtUtc,
        int actorUserId,
        AuthenticationRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        CallCount++;
        ThrowIfConfigured();

        Action = action;
        RoleCode = roleCode;
        PasswordHash = passwordHash;
        TemporaryPasswordExpiresAtUtc = temporaryPasswordExpiresAtUtc;

        return Task.FromResult(UserToReturn);
    }

    private void ThrowIfConfigured()
    {
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }
    }
}
