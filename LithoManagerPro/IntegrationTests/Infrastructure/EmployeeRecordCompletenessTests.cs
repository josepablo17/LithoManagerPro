using LithoManager.Application.Features.Documents;
using LithoManager.Application.Features.HumanResources.Departments;
using LithoManager.IntegrationTests.Collections;
using LithoManager.IntegrationTests.Fixtures;
using Xunit;

namespace LithoManager.IntegrationTests.Infrastructure.Persistence;

/// <summary>
/// Expiration and completeness rules live in SQL
/// (Documents.GetEmployeeDocuments and GetEmployeeRecordCompleteness), so
/// they are tested against the real database.
/// </summary>
[Collection(AuthenticationDatabaseCollection.Name)]
public sealed class EmployeeRecordCompletenessTests
{
    private readonly AuthenticationDatabaseFixture _fixture;

    public EmployeeRecordCompletenessTests(AuthenticationDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    // Same "today" as the procedures: Costa Rica (UTC-6, no DST).
    private static DateTime Today => DateTime.UtcNow.AddHours(-6).Date;

    [Fact]
    public async Task GetEmployeeRecordCompleteness_ReportsMissingExpiredAndExpiringSoonRequiredTypes()
    {
        await RunWithEmployeeAsync(async (employeeId, identificationNumber) =>
        {
            await CreateDocumentAsync(employeeId, "EmploymentContract", Today.AddDays(-10));
            await CreateDocumentAsync(employeeId, "IdentificationCopy", Today.AddDays(10));

            EmployeeRecordCompletenessData record =
                await GetCompletenessAsync(identificationNumber, onlyIncomplete: false);

            Assert.Equal(3, record.RequiredCount);
            Assert.Equal(1, record.CompliantCount);
            Assert.False(record.IsComplete);
            Assert.Equal("Ficha de datos personales", record.MissingDocumentTypes);
            Assert.Equal("Contrato laboral", record.ExpiredDocumentTypes);
            Assert.Equal("Copia del documento de identidad", record.ExpiringSoonDocumentTypes);
            Assert.Equal(Today.AddDays(10), record.NextExpirationDate);
        });
    }

    [Fact]
    public async Task GetEmployeeRecordCompleteness_UsesTheLatestValidDocumentAndIgnoresInactiveOnes()
    {
        await RunWithEmployeeAsync(async (employeeId, identificationNumber) =>
        {
            // An expired contract plus a renewed one: the renewal counts.
            await CreateDocumentAsync(employeeId, "EmploymentContract", Today.AddDays(-30));
            await CreateDocumentAsync(employeeId, "EmploymentContract", Today.AddYears(1));
            await CreateDocumentAsync(employeeId, "IdentificationCopy", null);
            await CreateDocumentAsync(employeeId, "PersonalDataDocument", null);

            EmployeeRecordCompletenessData record =
                await GetCompletenessAsync(identificationNumber, onlyIncomplete: false);

            Assert.True(record.IsComplete);
            Assert.Equal(3, record.CompliantCount);
            Assert.Null(record.MissingDocumentTypes);
            Assert.Null(record.ExpiredDocumentTypes);

            // Complete records are left out of the "incomplete only" view.
            IReadOnlyList<EmployeeRecordCompletenessData> incomplete =
                await _fixture.DocumentRepository.GetEmployeeRecordCompletenessAsync(
                    _fixture.SuperAdministratorUserId,
                    departmentId: null,
                    onlyIncomplete: true,
                    searchTerm: identificationNumber,
                    CancellationToken.None);

            Assert.Empty(incomplete);

            // Deactivating a required document makes the record incomplete.
            EmployeeDocumentData personalData = (await GetDocumentsAsync(employeeId, null))
                .Single(document => document.DocumentTypeCode == "PersonalDataDocument");

            await _fixture.DocumentRepository.SetEmployeeDocumentStatusAsync(
                personalData.EmployeeDocumentId,
                isActive: false,
                personalData.RowVersion,
                _fixture.SuperAdministratorUserId,
                AuthenticationDatabaseFixture.CreateRequestContext("/integration-tests/completeness/deactivate"),
                CancellationToken.None);

            EmployeeRecordCompletenessData afterDeactivation =
                await GetCompletenessAsync(identificationNumber, onlyIncomplete: true);

            Assert.Equal("Ficha de datos personales", afterDeactivation.MissingDocumentTypes);
        });
    }

    [Theory]
    [InlineData("Expired", -1)]
    [InlineData("ExpiringSoon", 0)]
    [InlineData("ExpiringSoon", 30)]
    [InlineData("Valid", 31)]
    [InlineData("NoExpiration", null)]
    public async Task GetEmployeeDocuments_FiltersByExpirationStatus(
        string expirationStatus,
        int? expectedDaysFromToday)
    {
        await RunWithEmployeeAsync(async (employeeId, _) =>
        {
            int?[] offsets = [-1, 0, 30, 31, null];

            foreach (int? offset in offsets)
            {
                await CreateDocumentAsync(
                    employeeId,
                    "Other",
                    offset is int days ? Today.AddDays(days) : null);
            }

            IReadOnlyList<EmployeeDocumentData> documents =
                await GetDocumentsAsync(employeeId, expirationStatus);

            Assert.Contains(
                documents,
                document => document.ExpirationDate?.Date
                    == (expectedDaysFromToday is int days ? Today.AddDays(days) : null));

            Assert.All(
                documents,
                document => Assert.Equal(
                    expirationStatus,
                    Classify(document.ExpirationDate)));
        });
    }

    private static string Classify(DateTime? expirationDate)
    {
        if (expirationDate is null)
        {
            return "NoExpiration";
        }

        DateTime date = expirationDate.Value.Date;

        return date < Today
            ? "Expired"
            : date <= Today.AddDays(30) ? "ExpiringSoon" : "Valid";
    }

    private async Task<EmployeeRecordCompletenessData> GetCompletenessAsync(
        string identificationNumber,
        bool onlyIncomplete)
    {
        IReadOnlyList<EmployeeRecordCompletenessData> records =
            await _fixture.DocumentRepository.GetEmployeeRecordCompletenessAsync(
                _fixture.SuperAdministratorUserId,
                departmentId: null,
                onlyIncomplete,
                searchTerm: identificationNumber,
                CancellationToken.None);

        return Assert.Single(records);
    }

    private Task<IReadOnlyList<EmployeeDocumentData>> GetDocumentsAsync(
        int employeeId,
        string? expirationStatus)
    {
        return _fixture.DocumentRepository.GetEmployeeDocumentsAsync(
            _fixture.SuperAdministratorUserId,
            employeeId,
            documentTypeId: null,
            isActive: true,
            isVisibleToEmployee: null,
            createdFromUtc: null,
            createdToUtc: null,
            searchTerm: null,
            expirationStatus,
            CancellationToken.None);
    }

    private async Task CreateDocumentAsync(
        int employeeId,
        string documentTypeCode,
        DateTime? expirationDate)
    {
        IReadOnlyList<DocumentTypeData> types =
            await _fixture.DocumentRepository.GetDocumentTypesAsync(
                _fixture.SuperAdministratorUserId,
                isActive: true,
                CancellationToken.None);

        DocumentTypeData type = Assert.Single(
            types,
            documentType => documentType.DocumentTypeCode == documentTypeCode);

        await _fixture.DocumentRepository.CreateEmployeeDocumentAsync(
            employeeId,
            type.DocumentTypeId,
            title: $"{documentTypeCode} {expirationDate:yyyy-MM-dd}",
            description: "Created by completeness integration tests.",
            originalFileName: "document.pdf",
            storageProvider: "IntegrationTests",
            storageKey: "integration-tests/" + Guid.NewGuid().ToString("N"),
            contentType: "application/pdf",
            fileSizeBytes: 128,
            fileHash: Enumerable.Range(1, 32).Select(value => (byte)value).ToArray(),
            issuedDate: null,
            expirationDate: expirationDate,
            isVisibleToEmployee: true,
            actorUserId: _fixture.SuperAdministratorUserId,
            requestContext: AuthenticationDatabaseFixture.CreateRequestContext("/integration-tests/completeness/create"),
            cancellationToken: CancellationToken.None);
    }

    private async Task RunWithEmployeeAsync(Func<int, string, Task> test)
    {
        string departmentCode = "RC" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        string identificationNumber = "RCT" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

        await CleanupAsync(departmentCode, identificationNumber);

        try
        {
            DepartmentData department = await _fixture.DepartmentRepository.CreateDepartmentAsync(
                departmentCode,
                "Record Completeness Tests",
                "Created by integration tests.",
                _fixture.SuperAdministratorUserId,
                AuthenticationDatabaseFixture.CreateRequestContext("/integration-tests/completeness/department"),
                CancellationToken.None);

            await _fixture.CreateActiveEmployeeForDepartmentAsync(
                department.DepartmentId,
                identificationNumber);

            int employeeId = await _fixture.GetEmployeeIdByIdentificationNumberAsync(identificationNumber);

            await test(employeeId, identificationNumber);
        }
        finally
        {
            await CleanupAsync(departmentCode, identificationNumber);
        }
    }

    private async Task CleanupAsync(string departmentCode, string identificationNumber)
    {
        await _fixture.RemoveDocumentTestDataAsync(identificationNumber);
        await _fixture.RemoveDepartmentTestDataAsync(departmentCode, identificationNumber);
    }
}
