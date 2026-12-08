using System.Data;
using System.Data.Common;
using Dapper;
using LithoManager.Application.Abstractions.Persistence;
using LithoManager.Application.Features.Authentication.Login;
using LithoManager.Application.Features.Security.UserAdministration;
using LithoManager.Infrastructure.Persistence.Dapper;
using Microsoft.Data.SqlClient;

namespace LithoManager.Infrastructure.Persistence.Repositories.Security;

public sealed class UserAdministrationRepository : IUserAdministrationRepository
{
    private const string GetUserAccountsProcedure = "Security.GetUserAccounts";
    private const string CreateUserAccountProcedure = "Security.CreateUserAccount";
    private const string UpdateUserAccountProcedure = "Security.UpdateUserAccount";

    private readonly ISqlConnectionFactory _connectionFactory;

    public UserAdministrationRepository(ISqlConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);

        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<UserAccountData>> GetUserAccountsAsync(
        string? searchTerm,
        string? roleCode,
        bool? isActive,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = _connectionFactory.CreateConnection();

        IEnumerable<UserAccountData> users =
            await connection.QueryAsync<UserAccountData>(
                CreateCommand(
                    GetUserAccountsProcedure,
                    new
                    {
                        SearchTerm = searchTerm,
                        RoleCode = roleCode,
                        IsActive = isActive,
                    },
                    cancellationToken));

        return users.ToList();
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
        DynamicParameters parameters = new();
        parameters.Add("EmailAddress", emailAddress, DbType.String, size: 254);
        parameters.Add("RoleCode", roleCode, DbType.String, size: 50);
        parameters.Add("PasswordHash", passwordHash, DbType.String, size: 500);
        parameters.Add("TemporaryPasswordExpiresAtUtc", temporaryPasswordExpiresAtUtc, DbType.DateTime2);
        parameters.Add("EmployeeId", employeeId, DbType.Int32);
        AddActorAndRequestContextParameters(parameters, actorUserId, requestContext);

        return ExecuteMutationAsync(CreateUserAccountProcedure, parameters, cancellationToken);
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
        DynamicParameters parameters = new();
        parameters.Add("UserId", userId, DbType.Int32);
        parameters.Add("Action", action.ToString(), DbType.String, size: 20);
        parameters.Add("ExpectedRowVersion", expectedRowVersion, DbType.Binary, size: 8);
        parameters.Add("RoleCode", roleCode, DbType.String, size: 50);
        parameters.Add("PasswordHash", passwordHash, DbType.String, size: 500);
        parameters.Add("TemporaryPasswordExpiresAtUtc", temporaryPasswordExpiresAtUtc, DbType.DateTime2);
        AddActorAndRequestContextParameters(parameters, actorUserId, requestContext);

        return ExecuteMutationAsync(UpdateUserAccountProcedure, parameters, cancellationToken);
    }

    private async Task<UserAccountData> ExecuteMutationAsync(
        string procedureName,
        DynamicParameters parameters,
        CancellationToken cancellationToken)
    {
        await using DbConnection connection = _connectionFactory.CreateConnection();

        try
        {
            return await connection.QuerySingleAsync<UserAccountData>(
                CreateCommand(procedureName, parameters, cancellationToken));
        }
        catch (SqlException exception)
            when (TryMapSqlException(exception, out UserAdministrationErrorCode errorCode))
        {
            throw new UserAdministrationPersistenceException(
                errorCode,
                exception.Message,
                exception);
        }
    }

    private static void AddActorAndRequestContextParameters(
        DynamicParameters parameters,
        int actorUserId,
        AuthenticationRequestContext requestContext)
    {
        parameters.Add("ActorUserId", actorUserId, DbType.Int32);
        parameters.Add("CorrelationId", requestContext.CorrelationId, DbType.Guid);
        parameters.Add("ClientIpAddress", requestContext.ClientIpAddress, DbType.String, size: 45);
        parameters.Add("UserAgent", requestContext.UserAgent, DbType.String, size: 512);
        parameters.Add("RequestPath", requestContext.RequestPath, DbType.String, size: 500);
    }

    private static CommandDefinition CreateCommand(
        string procedureName,
        object parameters,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            commandText: procedureName,
            parameters: parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Error ranges: 591xx CreateUserAccount, 592xx UpdateUserAccount.
    /// +05..+10 come from Security.AuthorizeUserAdministrationActor.
    /// </summary>
    private static bool TryMapSqlException(
        SqlException exception,
        out UserAdministrationErrorCode errorCode)
    {
        errorCode = exception.Number switch
        {
            59101 or 59102 or 59103 or 59104 or 59105
                or 59201 or 59202 or 59203 or 59204 or 59205 =>
                    UserAdministrationErrorCode.InvalidRequest,

            59106 or 59107 or 59108 or 59109
                or 59206 or 59207 or 59208 or 59209 =>
                    UserAdministrationErrorCode.AccessNotAvailable,

            59110 or 59210 => UserAdministrationErrorCode.RoleNotAllowed,
            59111 or 59214 => UserAdministrationErrorCode.RoleNotFound,
            59112 => UserAdministrationErrorCode.DuplicateEmail,
            59113 => UserAdministrationErrorCode.EmployeeNotFound,
            59114 => UserAdministrationErrorCode.EmployeeInactive,
            59115 => UserAdministrationErrorCode.EmployeeAlreadyLinked,
            59211 => UserAdministrationErrorCode.UserNotFound,
            59212 => UserAdministrationErrorCode.ConcurrencyConflict,
            59213 => UserAdministrationErrorCode.SelfModification,
            59215 or 59216 or 59217 => UserAdministrationErrorCode.InvalidState,

            // UqUsersEmailAddress, in case of a race between two creations.
            2627 or 2601 => UserAdministrationErrorCode.DuplicateEmail,

            _ => UserAdministrationErrorCode.None,
        };

        return errorCode != UserAdministrationErrorCode.None;
    }
}
