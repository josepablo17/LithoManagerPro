using System.Net.Mail;
using LithoManager.Application.Abstractions.Persistence;
using LithoManager.Application.Abstractions.Security;
using LithoManager.Application.Features.Authentication.Login;

namespace LithoManager.Application.Features.Security.UserAdministration;

public sealed record UserAccountsResult(
    bool IsSuccessful,
    UserAdministrationErrorCode ErrorCode,
    IReadOnlyList<UserAccountData> Items);

public interface IUserAdministrationService
{
    Task<UserAccountsResult> GetUsersAsync(
        string? searchTerm,
        string? roleCode,
        bool? isActive,
        CancellationToken cancellationToken);

    Task<UserAccountResult> CreateAsync(
        CreateUserAccountCommand command,
        CancellationToken cancellationToken);

    Task<UserAccountResult> ChangeRoleAsync(
        ChangeUserRoleCommand command,
        CancellationToken cancellationToken);

    Task<UserAccountResult> SetStatusAsync(
        SetUserStatusCommand command,
        CancellationToken cancellationToken);

    Task<UserAccountResult> ResetPasswordAsync(
        ResetUserPasswordCommand command,
        CancellationToken cancellationToken);
}

/// <summary>
/// Administrator-managed accounts: there is no self-registration. New
/// accounts and password resets get a generated temporary password that
/// expires and must be changed on first sign-in. Who may manage which
/// account is enforced by Security.AuthorizeUserAdministrationActor.
/// </summary>
public sealed class UserAdministrationService : IUserAdministrationService
{
    public static readonly TimeSpan TemporaryPasswordLifetime =
        TimeSpan.FromHours(72);

    private const int MaximumEmailLength = 254;
    private const int MaximumSearchTermLength = 254;
    private const int MaximumGenerationAttempts = 5;

    private readonly IUserAdministrationRepository _repository;
    private readonly IPasswordService _passwordService;
    private readonly IPasswordPolicy _passwordPolicy;
    private readonly ITemporaryPasswordGenerator _passwordGenerator;
    private readonly TimeProvider _timeProvider;

    public UserAdministrationService(
        IUserAdministrationRepository repository,
        IPasswordService passwordService,
        IPasswordPolicy passwordPolicy,
        ITemporaryPasswordGenerator passwordGenerator,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(passwordService);
        ArgumentNullException.ThrowIfNull(passwordPolicy);
        ArgumentNullException.ThrowIfNull(passwordGenerator);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _repository = repository;
        _passwordService = passwordService;
        _passwordPolicy = passwordPolicy;
        _passwordGenerator = passwordGenerator;
        _timeProvider = timeProvider;
    }

    public async Task<UserAccountsResult> GetUsersAsync(
        string? searchTerm,
        string? roleCode,
        bool? isActive,
        CancellationToken cancellationToken)
    {
        string? normalizedRole = NormalizeRoleCode(roleCode);
        string? normalizedSearch = string.IsNullOrWhiteSpace(searchTerm)
            ? null
            : searchTerm.Trim();

        if ((roleCode is not null && normalizedRole is null)
            || normalizedSearch?.Length > MaximumSearchTermLength)
        {
            return new UserAccountsResult(false, UserAdministrationErrorCode.InvalidRequest, []);
        }

        IReadOnlyList<UserAccountData> users =
            await _repository.GetUserAccountsAsync(
                normalizedSearch,
                normalizedRole,
                isActive,
                cancellationToken);

        return new UserAccountsResult(true, UserAdministrationErrorCode.None, users);
    }

    public async Task<UserAccountResult> CreateAsync(
        CreateUserAccountCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        string? emailAddress = NormalizeEmailAddress(command.EmailAddress);
        string? roleCode = NormalizeRoleCode(command.RoleCode);

        if (emailAddress is null
            || roleCode is null
            || command.EmployeeId is <= 0
            || !IsValidMutation(command.ActorUserId, command.RequestContext))
        {
            return UserAccountResult.Failure(UserAdministrationErrorCode.InvalidRequest);
        }

        string temporaryPassword = GenerateTemporaryPassword();

        try
        {
            UserAccountData user = await _repository.CreateUserAccountAsync(
                emailAddress,
                roleCode,
                _passwordService.HashPassword(temporaryPassword),
                TemporaryPasswordExpiresAtUtc(),
                command.EmployeeId,
                command.ActorUserId,
                command.RequestContext,
                cancellationToken);

            return UserAccountResult.Success(user, temporaryPassword);
        }
        catch (UserAdministrationPersistenceException exception)
        {
            return UserAccountResult.Failure(exception.ErrorCode);
        }
    }

    public Task<UserAccountResult> ChangeRoleAsync(
        ChangeUserRoleCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        string? roleCode = NormalizeRoleCode(command.RoleCode);

        if (roleCode is null)
        {
            return Task.FromResult(
                UserAccountResult.Failure(UserAdministrationErrorCode.InvalidRequest));
        }

        return UpdateAsync(
            command.UserId,
            UserAccountAction.ChangeRole,
            command.ExpectedRowVersion,
            command.ActorUserId,
            command.RequestContext,
            roleCode: roleCode,
            temporaryPassword: null,
            cancellationToken);
    }

    public Task<UserAccountResult> SetStatusAsync(
        SetUserStatusCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return UpdateAsync(
            command.UserId,
            command.IsActive ? UserAccountAction.Activate : UserAccountAction.Deactivate,
            command.ExpectedRowVersion,
            command.ActorUserId,
            command.RequestContext,
            roleCode: null,
            temporaryPassword: null,
            cancellationToken);
    }

    public Task<UserAccountResult> ResetPasswordAsync(
        ResetUserPasswordCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return UpdateAsync(
            command.UserId,
            UserAccountAction.ResetPassword,
            command.ExpectedRowVersion,
            command.ActorUserId,
            command.RequestContext,
            roleCode: null,
            temporaryPassword: GenerateTemporaryPassword(),
            cancellationToken);
    }

    private async Task<UserAccountResult> UpdateAsync(
        int userId,
        UserAccountAction action,
        byte[]? expectedRowVersion,
        int actorUserId,
        AuthenticationRequestContext requestContext,
        string? roleCode,
        string? temporaryPassword,
        CancellationToken cancellationToken)
    {
        if (userId <= 0
            || expectedRowVersion is not { Length: 8 }
            || !IsValidMutation(actorUserId, requestContext))
        {
            return UserAccountResult.Failure(UserAdministrationErrorCode.InvalidRequest);
        }

        // Checked here as well as in the database so the API answers with
        // a clear error before touching the account.
        if (userId == actorUserId)
        {
            return UserAccountResult.Failure(UserAdministrationErrorCode.SelfModification);
        }

        try
        {
            UserAccountData user = await _repository.UpdateUserAccountAsync(
                userId,
                action,
                expectedRowVersion,
                roleCode,
                temporaryPassword is null ? null : _passwordService.HashPassword(temporaryPassword),
                temporaryPassword is null ? null : TemporaryPasswordExpiresAtUtc(),
                actorUserId,
                requestContext,
                cancellationToken);

            return UserAccountResult.Success(user, temporaryPassword);
        }
        catch (UserAdministrationPersistenceException exception)
        {
            return UserAccountResult.Failure(exception.ErrorCode);
        }
    }

    private string GenerateTemporaryPassword()
    {
        for (int attempt = 0; attempt < MaximumGenerationAttempts; attempt++)
        {
            string password = _passwordGenerator.Generate();

            if (_passwordPolicy.IsStrongPassword(password))
            {
                return password;
            }
        }

        throw new InvalidOperationException(
            "The temporary password generator did not produce a password that satisfies the policy.");
    }

    private DateTime TemporaryPasswordExpiresAtUtc()
    {
        return _timeProvider.GetUtcNow().UtcDateTime.Add(TemporaryPasswordLifetime);
    }

    private static bool IsValidMutation(
        int actorUserId,
        AuthenticationRequestContext? requestContext)
    {
        return actorUserId > 0
            && requestContext is not null
            && requestContext.CorrelationId != Guid.Empty;
    }

    private static string? NormalizeRoleCode(string? roleCode)
    {
        string? trimmed = roleCode?.Trim();

        return RoleCodes.All.FirstOrDefault(
            code => string.Equals(code, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    internal static string? NormalizeEmailAddress(string? emailAddress)
    {
        string? trimmed = emailAddress?.Trim();

        if (string.IsNullOrEmpty(trimmed)
            || trimmed.Length > MaximumEmailLength
            || trimmed.Contains(' ', StringComparison.Ordinal)
            || !MailAddress.TryCreate(trimmed, out MailAddress? address)
            || !string.Equals(address.Address, trimmed, StringComparison.Ordinal)
            || !address.Host.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        return trimmed.ToLowerInvariant();
    }
}
