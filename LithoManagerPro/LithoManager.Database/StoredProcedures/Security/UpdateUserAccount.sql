-- Administrative changes to an existing account:
--   ChangeRole     assign @RoleCode
--   Deactivate     block sign-in
--   Activate       allow sign-in again (also clears the lockout)
--   ResetPassword  issue a new temporary password (@PasswordHash) that
--                  must be changed on next sign-in; clears the lockout
--
-- Every action except Activate increments TokenVersion and revokes the
-- user's refresh tokens, so existing sessions end immediately.
-- Administrators cannot change their own account here.
--
-- Errors 592xx (59205-59210 come from AuthorizeUserAdministrationActor).
CREATE PROCEDURE [Security].[UpdateUserAccount]
    @UserId int,
    @Action nvarchar(20),
    @ExpectedRowVersion varbinary(8),
    @RoleCode nvarchar(50) = NULL,
    @PasswordHash nvarchar(500) = NULL,
    @TemporaryPasswordExpiresAtUtc datetime2(3) = NULL,
    @ActorUserId int,
    @CorrelationId uniqueidentifier = NULL,
    @ClientIpAddress nvarchar(45) = NULL,
    @UserAgent nvarchar(512) = NULL,
    @RequestPath nvarchar(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @OccurredAtUtc datetime2(3) = SYSUTCDATETIME();

    DECLARE @ResolvedCorrelationId uniqueidentifier =
        COALESCE(@CorrelationId, NEWID());

    DECLARE @NormalizedAction nvarchar(20) =
        NULLIF(LTRIM(RTRIM(@Action)), N'');

    DECLARE @NormalizedRoleCode nvarchar(50) =
        NULLIF(LTRIM(RTRIM(@RoleCode)), N'');

    DECLARE @ActorEmailAddress nvarchar(254);
    DECLARE @ActorRoleCode nvarchar(50);
    DECLARE @CurrentRoleCode nvarchar(50);
    DECLARE @CurrentIsActive bit;
    DECLARE @CurrentRowVersion varbinary(8);
    DECLARE @NewRoleId int;
    DECLARE @PreviousValuesJson nvarchar(max);
    DECLARE @RevokedSessions int = 0;

    IF @UserId IS NULL OR @UserId <= 0
    BEGIN
        THROW 59201,
            N'UserId must be greater than zero.',
            1;
    END;

    IF @NormalizedAction IS NULL
       OR @NormalizedAction NOT IN
       (
           N'ChangeRole',
           N'Deactivate',
           N'Activate',
           N'ResetPassword'
       )
    BEGIN
        THROW 59202,
            N'Action must be ChangeRole, Deactivate, Activate or ResetPassword.',
            1;
    END;

    IF @ExpectedRowVersion IS NULL
       OR DATALENGTH(@ExpectedRowVersion) <> 8
    BEGIN
        THROW 59203,
            N'ExpectedRowVersion must contain exactly 8 bytes.',
            1;
    END;

    IF (@NormalizedAction = N'ChangeRole' AND @NormalizedRoleCode IS NULL)
       OR
       (
           @NormalizedAction = N'ResetPassword'
           AND
           (
               NULLIF(LTRIM(RTRIM(@PasswordHash)), N'') IS NULL
               OR @TemporaryPasswordExpiresAtUtc IS NULL
               OR @TemporaryPasswordExpiresAtUtc <= @OccurredAtUtc
           )
       )
    BEGIN
        THROW 59204,
            N'The data required by the action is missing or invalid.',
            1;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        SELECT
            @CurrentRoleCode = R.[RoleCode],
            @CurrentIsActive = U.[IsActive],
            @CurrentRowVersion = U.[RowVersion],
            @PreviousValuesJson =
            (
                SELECT
                    R.[RoleCode],
                    U.[IsActive],
                    U.[RequiresPasswordChange],
                    U.[TokenVersion]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            )
        FROM [Security].[Users] AS U WITH (UPDLOCK, HOLDLOCK)
        INNER JOIN [Security].[Roles] AS R
            ON R.[RoleId] = U.[RoleId]
        WHERE U.[UserId] = @UserId;

        -- The actor must be allowed to administer the account as it is now.
        EXEC [Security].[AuthorizeUserAdministrationActor]
            @ActorUserId = @ActorUserId,
            @TargetRoleCode = @CurrentRoleCode,
            @ErrorNumberBase = 59200,
            @ActorEmailAddress = @ActorEmailAddress OUTPUT,
            @ActorRoleCode = @ActorRoleCode OUTPUT;

        IF @CurrentRoleCode IS NULL
        BEGIN
            THROW 59211,
                N'The user was not found.',
                1;
        END;

        IF @CurrentRowVersion <> @ExpectedRowVersion
        BEGIN
            THROW 59212,
                N'The user was modified by another operation.',
                1;
        END;

        IF @UserId = @ActorUserId
        BEGIN
            THROW 59213,
                N'Administrators cannot change their own account from user administration.',
                1;
        END;

        IF @NormalizedAction = N'ChangeRole'
        BEGIN
            -- ...and also allowed to grant the new role.
            EXEC [Security].[AuthorizeUserAdministrationActor]
                @ActorUserId = @ActorUserId,
                @TargetRoleCode = @NormalizedRoleCode,
                @ErrorNumberBase = 59200,
                @ActorEmailAddress = @ActorEmailAddress OUTPUT,
                @ActorRoleCode = @ActorRoleCode OUTPUT;

            SELECT @NewRoleId = [RoleId]
            FROM [Security].[Roles]
            WHERE [RoleCode] = @NormalizedRoleCode
              AND [IsActive] = 1;

            IF @NewRoleId IS NULL
            BEGIN
                THROW 59214,
                    N'The role was not found or is inactive.',
                    1;
            END;

            IF @NormalizedRoleCode = @CurrentRoleCode
            BEGIN
                THROW 59215,
                    N'The user already has this role.',
                    1;
            END;
        END;

        IF (@NormalizedAction = N'Deactivate' AND @CurrentIsActive = 0)
           OR (@NormalizedAction = N'Activate' AND @CurrentIsActive = 1)
        BEGIN
            THROW 59216,
                N'The user is already in the requested state.',
                1;
        END;

        IF @NormalizedAction = N'ResetPassword' AND @CurrentIsActive = 0
        BEGIN
            THROW 59217,
                N'Reactivate the user before issuing a temporary password.',
                1;
        END;

        UPDATE [Security].[Users]
        SET
            [RoleId] =
                CASE WHEN @NormalizedAction = N'ChangeRole'
                    THEN @NewRoleId ELSE [RoleId] END,
            [IsActive] =
                CASE @NormalizedAction
                    WHEN N'Deactivate' THEN 0
                    WHEN N'Activate' THEN 1
                    ELSE [IsActive]
                END,
            [PasswordHash] =
                CASE WHEN @NormalizedAction = N'ResetPassword'
                    THEN @PasswordHash ELSE [PasswordHash] END,
            [RequiresPasswordChange] =
                CASE WHEN @NormalizedAction = N'ResetPassword'
                    THEN 1 ELSE [RequiresPasswordChange] END,
            [TemporaryPasswordExpiresAtUtc] =
                CASE WHEN @NormalizedAction = N'ResetPassword'
                    THEN @TemporaryPasswordExpiresAtUtc
                    ELSE [TemporaryPasswordExpiresAtUtc] END,
            [FailedLoginAttempts] =
                CASE WHEN @NormalizedAction IN (N'Activate', N'ResetPassword')
                    THEN 0 ELSE [FailedLoginAttempts] END,
            [LockoutEndAtUtc] =
                CASE WHEN @NormalizedAction IN (N'Activate', N'ResetPassword')
                    THEN NULL ELSE [LockoutEndAtUtc] END,
            [TokenVersion] =
                CASE WHEN @NormalizedAction = N'Activate'
                    THEN [TokenVersion] ELSE [TokenVersion] + 1 END,
            [UpdatedAtUtc] = @OccurredAtUtc,
            [UpdatedByUserId] = @ActorUserId
        WHERE [UserId] = @UserId;

        IF @NormalizedAction <> N'Activate'
        BEGIN
            UPDATE [Security].[RefreshTokens]
            SET
                [RevokedAtUtc] = @OccurredAtUtc,
                [RevokedReason] = CONCAT(N'Admin', @NormalizedAction)
            -- Rotated tokens (ReplacedAtUtc set) are already in a final
            -- state; CkRefreshTokensSingleTerminalState forbids revoking
            -- them too. Same filter as Security.RevokeUserRefreshTokens.
            WHERE [UserId] = @UserId
              AND [ReplacedAtUtc] IS NULL
              AND [RevokedAtUtc] IS NULL;

            SET @RevokedSessions = @@ROWCOUNT;
        END;

        INSERT INTO [Audit].[AuditLogs]
        (
            [CorrelationId],
            [ModuleName],
            [ActionName],
            [EntityName],
            [EntityId],
            [ActorType],
            [ActorUserId],
            [ActorEmailAddress],
            [ActorRoleCode],
            [IsSuccessful],
            [EventDescription],
            [ClientIpAddress],
            [UserAgent],
            [HttpMethod],
            [RequestPath],
            [PreviousValuesJson],
            [NewValuesJson],
            [AdditionalDataJson],
            [OccurredAtUtc]
        )
        SELECT
            @ResolvedCorrelationId,
            N'Security',
            CONCAT(N'UserAccount', @NormalizedAction),
            N'Users',
            CONVERT(nvarchar(100), U.[UserId]),
            N'User',
            @ActorUserId,
            @ActorEmailAddress,
            @ActorRoleCode,
            1,
            CONCAT(N'User account action ', @NormalizedAction, N' completed.'),
            @ClientIpAddress,
            @UserAgent,
            CASE WHEN @NormalizedAction = N'ResetPassword' THEN N'POST' ELSE N'PATCH' END,
            @RequestPath,
            @PreviousValuesJson,
            (
                SELECT
                    R.[RoleCode],
                    U.[IsActive],
                    U.[RequiresPasswordChange],
                    U.[TokenVersion]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            ),
            (
                SELECT @RevokedSessions AS [RevokedSessions]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            ),
            @OccurredAtUtc
        FROM [Security].[Users] AS U
        INNER JOIN [Security].[Roles] AS R
            ON R.[RoleId] = U.[RoleId]
        WHERE U.[UserId] = @UserId;

        COMMIT TRANSACTION;

        EXEC [Security].[GetUserAccounts] @UserId = @UserId;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;

        THROW;
    END CATCH;
END;
GO
