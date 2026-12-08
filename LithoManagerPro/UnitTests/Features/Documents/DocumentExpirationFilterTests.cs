using LithoManager.Application.Features.Documents;
using LithoManager.Application.Features.Documents.GetEmployeeDocuments;
using LithoManager.UnitTests.TestDoubles.Persistence;
using Xunit;

namespace LithoManager.UnitTests.Features.Documents;

public sealed class DocumentExpirationFilterTests
{
    [Theory]
    [InlineData("expired", "Expired")]
    [InlineData(" ExpiringSoon ", "ExpiringSoon")]
    [InlineData("VALID", "Valid")]
    [InlineData("noexpiration", "NoExpiration")]
    [InlineData(null, null)]
    [InlineData("", null)]
    public async Task GetAsync_NormalizesTheExpirationStatus(
        string? requested,
        string? expected)
    {
        FakeDocumentRepository repository = new();

        EmployeeDocumentsResult result =
            await new GetEmployeeDocumentsService(repository).GetAsync(
                Query(requested),
                CancellationToken.None);

        Assert.True(result.IsSuccessful);
        Assert.Equal(expected, repository.LastExpirationStatus);
    }

    [Theory]
    [InlineData("Soon")]
    [InlineData("Vencido")]
    public async Task GetAsync_UnknownExpirationStatus_IsRejectedBeforeTheRepository(
        string requested)
    {
        FakeDocumentRepository repository = new();

        EmployeeDocumentsResult result =
            await new GetEmployeeDocumentsService(repository).GetAsync(
                Query(requested),
                CancellationToken.None);

        Assert.Equal(DocumentErrorCode.InvalidRequest, result.ErrorCode);
        Assert.Equal(0, repository.GetEmployeeDocumentsCallCount);
    }

    [Fact]
    public async Task GetEmployeeRecordCompleteness_InvalidDepartment_IsRejected()
    {
        EmployeeRecordCompletenessResult result =
            await new GetEmployeeRecordCompletenessService(new FakeDocumentRepository())
                .GetAsync(
                    new GetEmployeeRecordCompletenessQuery(1, -3, false, null),
                    CancellationToken.None);

        Assert.Equal(DocumentErrorCode.InvalidRequest, result.ErrorCode);
    }

    private static GetEmployeeDocumentsQuery Query(string? expirationStatus)
    {
        return new GetEmployeeDocumentsQuery(
            ActorUserId: 1,
            EmployeeId: null,
            DocumentTypeId: null,
            IsActive: true,
            IsVisibleToEmployee: null,
            CreatedFromUtc: null,
            CreatedToUtc: null,
            SearchTerm: null,
            ExpirationStatus: expirationStatus);
    }
}
