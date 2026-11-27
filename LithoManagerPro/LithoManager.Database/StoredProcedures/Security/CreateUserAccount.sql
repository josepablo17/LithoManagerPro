-- Creates a user account on behalf of an administrator. There is no
-- self-registration: accounts are always created here. The account
-- starts with a temporary password (only its hash arrives here) that
-- must be changed on first sign-in, and can be linked to an employee.
--
-- Errors 591xx (59105-59110 come from AuthorizeUserAdministrationActor).
CREATE PROCEDURE [Security].[CreateUserAccount]
    @EmailAddress nvarchar(254),
    @RoleCode nvarchar(50),
    @PasswordHash nvarchar(500),
    @TemporaryPasswordExpiresAtUtc datetime2(3),
    @EmployeeId int = NULL,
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

    DECLARE @NormalizedEmailAddress nvarchar(254) =
        NULLIF(LTRIM(RTRIM(@EmailAddress)), N'');

    DECLARE @NormalizedRoleCode nvarchar(50) =
        NULLIF(LTRIM(RTRIM(@RoleCode)), N'');

    DECLARE @ActorEmailAddress nvarchar(254);
    DECLARE @ActorRoleCode nvarchar(50);
    DECLARE @RoleId int;
    DECLARE @UserId int;
    DECLARE @EmployeeIsActive bit;
    DECLARE @EmployeeUserId int;
    DECLARE @EmployeeExists bit = 0;

    IF @NormalizedEmailAddress IS NULL
       OR @NormalizedEmailAddress LIKE N'% %'
       OR @NormalizedEmailAddress NOT LIKE N'_%@_%._%'
    BEGIN
        THROW 59101,
            N'A valid EmailAddress is required.',
            1;
    END;

    IF @NormalizedRoleCode IS NULL
    BEGIN
        THROW 59102,
            N'RoleCode is required.',
            1;
    END;

    IF NULLIF(LTRIM(RTRIM(@PasswordHash)), N'') IS NULL
    BEGIN
        THROW 59103,
            N'PasswordHash is required.',
            1;
    END;

    IF @TemporaryPasswordExpiresAtUtc IS NULL
       OR @TemporaryPasswordExpiresAtUtc <= @OccurredAtUtc
    BEGIN
        THROW 59104,
            N'TemporaryPasswordExpiresAtUtc must be in the future.',
            1;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXEC [Security].[AuthorizeUserAdministrationActor]
            @ActorUserId = @ActorUserId,
            @TargetRoleCode = @NormalizedRoleCode,
            @ErrorNumberBase = 59100,
            @ActorEmailAddress = @ActorEmailAddress OUTPUT,
            @ActorRoleCode = @ActorRoleCode OUTPUT;

        SELECT @RoleId = [RoleId]
        FROM [Security].[Roles]
        WHERE [RoleCode] = @NormalizedRoleCode
          AND [IsActive] = 1;

        IF @RoleId IS NULL
        BEGIN
            THROW 59111,
                N'The role was not found or is inactive.',
                1;
        END;

        IF EXISTS
        (
            SELECT 1
            FROM [Security].[Users] WITH (UPDLOCK, HOLDLOCK)
            WHERE [EmailAddress] = @NormalizedEmailAddress
        )
        BEGIN
            THROW 59112,
                N'A user with this email address already exists.',
                1;
        END;

        IF @EmployeeId IS NOT NULL
        BEGIN
            SELECT
                @EmployeeExists = 1,
                @EmployeeIsActive = [IsActive],
                @EmployeeUserId = [UserId]
            FROM [HumanResources].[Employees] WITH (UPDLOCK, HOLDLOCK)
            WHERE [EmployeeId] = @EmployeeId;

            IF @EmployeeExists = 0
            BEGIN
                THROW 59113,
                    N'The employee was not found.',
                    1;
            END;

            IF @EmployeeIsActive <> 1
            BEGIN
                THROW 59114,
                    N'The employee is inactive.',
                    1;
            END;

            IF @EmployeeUserId IS NOT NULL
            BEGIN
                THROW 59115,
                    N'The employee is already linked to a user.',
                    1;
            END;
        END;

        INSERT INTO [Security].[Users]
        (
            [RoleId],
            [EmailAddress],
            [PasswordHash],
            [IsEmailConfirmed],
            [IsActive],
            [RequiresPasswordChange],
            [TemporaryPasswordExpiresAtUtc],
            [FailedLoginAttempts],
            [CreatedAtUtc],
            [CreatedByUserId]
        )
        VALUES
        (
            @RoleId,
            @NormalizedEmailAddress,
            @PasswordHash,
            1,
            1,
            1,
            @TemporaryPasswordExpiresAtUtc,
            0,
            @OccurredAtUtc,
            @ActorUserId
        );

        SET @UserId = CONVERT(int, SCOPE_IDENTITY());

        IF @EmployeeId IS NOT NULL
        BEGIN
            UPDATE [HumanResources].[Employees]
            SET
                [UserId] = @UserId,
                [UpdatedAtUtc] = @OccurredAtUtc,
                [UpdatedByUserId] = @ActorUserId
            WHERE [EmployeeId] = @EmployeeId;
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
            [NewValuesJson],
            [OccurredAtUtc]
        )
        VALUES
        (
            @ResolvedCorrelationId,
            N'Security',
            N'UserAccountCreated',
            N'Users',
            CONVERT(nvarchar(100), @UserId),
            N'User',
            @ActorUserId,
            @ActorEmailAddress,
            @ActorRoleCode,
            1,
            N'User account created with a temporary password.',
            @ClientIpAddress,
            @UserAgent,
            N'POST',
            @RequestPath,
            (
                SELECT
                    @UserId AS [UserId],
                    @NormalizedEmailAddress AS [EmailAddress],
                    @NormalizedRoleCode AS [RoleCode],
                    @EmployeeId AS [EmployeeId],
                    @TemporaryPasswordExpiresAtUtc AS [TemporaryPasswordExpiresAtUtc]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            ),
            @OccurredAtUtc
        );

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
