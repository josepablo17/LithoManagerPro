-- Lists user accounts for the administration screen, with the linked
-- employee (if any). @UserId returns a single account.
CREATE PROCEDURE [Security].[GetUserAccounts]
    @UserId int = NULL,
    @SearchTerm nvarchar(254) = NULL,
    @RoleCode nvarchar(50) = NULL,
    @IsActive bit = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NowUtc datetime2(3) = SYSUTCDATETIME();

    DECLARE @NormalizedSearchTerm nvarchar(254) =
        NULLIF(LTRIM(RTRIM(@SearchTerm)), N'');

    DECLARE @NormalizedRoleCode nvarchar(50) =
        NULLIF(LTRIM(RTRIM(@RoleCode)), N'');

    SELECT
        U.[UserId],
        U.[EmailAddress],
        R.[RoleId],
        R.[RoleCode],
        R.[DisplayName] AS [RoleDisplayName],
        U.[IsActive],
        U.[RequiresPasswordChange],
        U.[TemporaryPasswordExpiresAtUtc],
        CONVERT(bit,
            CASE
                WHEN U.[LockoutEndAtUtc] > @NowUtc THEN 1
                ELSE 0
            END) AS [IsLockedOut],
        U.[LockoutEndAtUtc],
        U.[FailedLoginAttempts],
        U.[LastLoginAtUtc],
        U.[CreatedAtUtc],
        E.[EmployeeId],
        CASE
            WHEN E.[EmployeeId] IS NULL THEN NULL
            ELSE CONCAT(E.[FirstName], N' ', E.[LastName])
        END AS [EmployeeName],
        U.[RowVersion]
    FROM [Security].[Users] AS U
    INNER JOIN [Security].[Roles] AS R
        ON R.[RoleId] = U.[RoleId]
    LEFT JOIN [HumanResources].[Employees] AS E
        ON E.[UserId] = U.[UserId]
    WHERE (@UserId IS NULL OR U.[UserId] = @UserId)
      AND (@NormalizedRoleCode IS NULL OR R.[RoleCode] = @NormalizedRoleCode)
      AND (@IsActive IS NULL OR U.[IsActive] = @IsActive)
      AND
      (
          @NormalizedSearchTerm IS NULL
          OR U.[EmailAddress] LIKE N'%' + @NormalizedSearchTerm + N'%'
          OR CONCAT(E.[FirstName], N' ', E.[LastName]) LIKE N'%' + @NormalizedSearchTerm + N'%'
      )
    ORDER BY
        U.[IsActive] DESC,
        U.[EmailAddress];
END;
GO
