-- Completeness of each active employee's record against the required
-- document types (DocumentTypes.IsRequired). For every required type the
-- employee is in one of these states, using the active document of that
-- type that expires last (no expiration date counts as never expiring):
--   Missing       no active document of the type
--   Expired       the best document already expired
--   ExpiringSoon  the best document expires within 30 days
--   Valid         otherwise
-- A record is complete when no required type is Missing or Expired.
--
-- Errors 558xx.
CREATE PROCEDURE [Documents].[GetEmployeeRecordCompleteness]
    @ActorUserId int,
    @DepartmentId int = NULL,
    @OnlyIncomplete bit = 0,
    @SearchTerm nvarchar(150) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Today date =
        CONVERT(date, SYSDATETIMEOFFSET() AT TIME ZONE N'Central America Standard Time');

    DECLARE @ExpiringSoonLimit date = DATEADD(DAY, 30, @Today);

    DECLARE @NormalizedSearchTerm nvarchar(150) =
        NULLIF(LTRIM(RTRIM(@SearchTerm)), N'');

    DECLARE @ActorRoleCode nvarchar(50);
    DECLARE @IsActorUserActive bit;
    DECLARE @IsActorRoleActive bit;

    IF @ActorUserId IS NULL OR @ActorUserId <= 0
    BEGIN
        THROW 55801,
            N'The ActorUserId must be greater than zero.',
            1;
    END;

    IF @DepartmentId IS NOT NULL AND @DepartmentId <= 0
    BEGIN
        THROW 55802,
            N'DepartmentId must be greater than zero.',
            1;
    END;

    SELECT
        @ActorRoleCode = R.[RoleCode],
        @IsActorUserActive = U.[IsActive],
        @IsActorRoleActive = R.[IsActive]
    FROM [Security].[Users] AS U
    INNER JOIN [Security].[Roles] AS R
        ON R.[RoleId] = U.[RoleId]
    WHERE U.[UserId] = @ActorUserId;

    IF @ActorRoleCode IS NULL
    BEGIN
        THROW 55803,
            N'The actor user was not found.',
            1;
    END;

    IF @IsActorUserActive = 0 OR @IsActorRoleActive = 0
    BEGIN
        THROW 55804,
            N'The actor user or role is inactive.',
            1;
    END;

    IF @ActorRoleCode NOT IN
    (
        N'SuperAdministrator',
        N'HumanResourcesAdministrator',
        N'HumanResourcesStaff'
    )
    BEGIN
        THROW 55805,
            N'The actor role is not allowed to review employee records.',
            1;
    END;

    WITH RequiredStatus AS
    (
        SELECT
            E.[EmployeeId],
            DT.[DocumentTypeId],
            DT.[Name] AS [DocumentTypeName],
            Best.[BestExpirationDate],
            Best.[ActiveDocuments],
            CASE
                WHEN ISNULL(Best.[ActiveDocuments], 0) = 0 THEN N'Missing'
                WHEN Best.[BestExpirationDate] < @Today THEN N'Expired'
                WHEN Best.[BestExpirationDate] <= @ExpiringSoonLimit THEN N'ExpiringSoon'
                ELSE N'Valid'
            END AS [Status]
        FROM [HumanResources].[Employees] AS E
        INNER JOIN [HumanResources].[Departments] AS D
            ON D.[DepartmentId] = E.[DepartmentId]
        CROSS JOIN [Documents].[DocumentTypes] AS DT
        OUTER APPLY
        (
            SELECT
                COUNT(*) AS [ActiveDocuments],
                MAX(COALESCE(ED.[ExpirationDate], CONVERT(date, '9999-12-31')))
                    AS [BestExpirationDate]
            FROM [Documents].[EmployeeRecords] AS ER
            INNER JOIN [Documents].[EmployeeDocuments] AS ED
                ON ED.[EmployeeRecordId] = ER.[EmployeeRecordId]
            WHERE ER.[EmployeeId] = E.[EmployeeId]
              AND ED.[DocumentTypeId] = DT.[DocumentTypeId]
              AND ED.[IsActive] = 1
        ) AS Best
        WHERE E.[IsActive] = 1
          AND D.[IsActive] = 1
          AND DT.[IsRequired] = 1
          AND DT.[IsActive] = 1
          AND (@DepartmentId IS NULL OR E.[DepartmentId] = @DepartmentId)
    ),
    Summary AS
    (
        SELECT
            RS.[EmployeeId],
            COUNT(*) AS [RequiredCount],
            SUM(CASE WHEN RS.[Status] IN (N'Valid', N'ExpiringSoon') THEN 1 ELSE 0 END)
                AS [CompliantCount],
            STRING_AGG(CASE WHEN RS.[Status] = N'Missing' THEN RS.[DocumentTypeName] END, N', ')
                WITHIN GROUP (ORDER BY RS.[DocumentTypeName]) AS [MissingDocumentTypes],
            STRING_AGG(CASE WHEN RS.[Status] = N'Missing' THEN CONVERT(nvarchar(20), RS.[DocumentTypeId]) END, N',')
                WITHIN GROUP (ORDER BY RS.[DocumentTypeName]) AS [MissingDocumentTypeIds],
            STRING_AGG(CASE WHEN RS.[Status] = N'Expired' THEN RS.[DocumentTypeName] END, N', ')
                WITHIN GROUP (ORDER BY RS.[DocumentTypeName]) AS [ExpiredDocumentTypes],
            STRING_AGG(CASE WHEN RS.[Status] = N'ExpiringSoon' THEN RS.[DocumentTypeName] END, N', ')
                WITHIN GROUP (ORDER BY RS.[DocumentTypeName]) AS [ExpiringSoonDocumentTypes],
            MIN(CASE WHEN RS.[Status] = N'ExpiringSoon' THEN RS.[BestExpirationDate] END)
                AS [NextExpirationDate]
        FROM RequiredStatus AS RS
        GROUP BY RS.[EmployeeId]
    )
    SELECT
        E.[EmployeeId],
        E.[IdentificationNumber],
        E.[FirstName],
        E.[LastName],
        D.[DepartmentId],
        D.[Name] AS [DepartmentName],
        S.[RequiredCount],
        S.[CompliantCount],
        CONVERT(bit, CASE WHEN S.[CompliantCount] = S.[RequiredCount] THEN 1 ELSE 0 END)
            AS [IsComplete],
        S.[MissingDocumentTypes],
        S.[MissingDocumentTypeIds],
        S.[ExpiredDocumentTypes],
        S.[ExpiringSoonDocumentTypes],
        S.[NextExpirationDate]
    FROM Summary AS S
    INNER JOIN [HumanResources].[Employees] AS E
        ON E.[EmployeeId] = S.[EmployeeId]
    INNER JOIN [HumanResources].[Departments] AS D
        ON D.[DepartmentId] = E.[DepartmentId]
    WHERE (ISNULL(@OnlyIncomplete, 0) = 0 OR S.[CompliantCount] < S.[RequiredCount])
      AND
      (
          @NormalizedSearchTerm IS NULL
          OR E.[IdentificationNumber] LIKE N'%' + @NormalizedSearchTerm + N'%'
          OR E.[FirstName] LIKE N'%' + @NormalizedSearchTerm + N'%'
          OR E.[LastName] LIKE N'%' + @NormalizedSearchTerm + N'%'
      )
    ORDER BY
        CASE WHEN S.[CompliantCount] < S.[RequiredCount] THEN 0 ELSE 1 END,
        S.[CompliantCount],
        E.[FirstName],
        E.[LastName];
END;
GO
