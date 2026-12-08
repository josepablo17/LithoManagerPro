using LithoManager.Application.Features.Authentication.Login;
using LithoManager.Application.Features.Security.UserAdministration;

namespace LithoManager.Application.Abstractions.Persistence;

public interface IUserAdministrationRepository
{
    Task<IReadOnlyList<UserAccountData>> GetUserAccountsAsync(
        string? searchTerm,
        string? roleCode,
        bool? isActive,
        CancellationToken cancellationToken);

    Task<UserAccountData> CreateUserAccountAsync(
        string emailAddress,
        string roleCode,
        string passwordHash,
        DateTime temporaryPasswordExpiresAtUtc,
        int? employeeId,
        int actorUserId,
        AuthenticationRequestContext requestContext,
        CancellationToken cancellationToken);

    Task<UserAccountData> UpdateUserAccountAsync(
        int userId,
        UserAccountAction action,
        byte[] expectedRowVersion,
        string? roleCode,
        string? passwordHash,
        DateTime? temporaryPasswordExpiresAtUtc,
        int actorUserId,
        AuthenticationRequestContext requestContext,
        CancellationToken cancellationToken);
}
