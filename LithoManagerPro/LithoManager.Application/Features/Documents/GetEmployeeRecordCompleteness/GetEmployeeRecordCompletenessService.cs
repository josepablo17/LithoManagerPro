using LithoManager.Application.Abstractions.Persistence;

namespace LithoManager.Application.Features.Documents;

/// <summary>
/// One row per active employee: how many of the required document types
/// are covered by a valid (active, not expired) document, and which ones
/// are missing, expired or about to expire.
/// </summary>
public sealed class EmployeeRecordCompletenessData
{
    public int EmployeeId { get; init; }
    public string IdentificationNumber { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public int RequiredCount { get; init; }
    public int CompliantCount { get; init; }
    public bool IsComplete { get; init; }
    public string? MissingDocumentTypes { get; init; }

    /// <summary>Comma-separated ids, to preselect a type when uploading.</summary>
    public string? MissingDocumentTypeIds { get; init; }

    public string? ExpiredDocumentTypes { get; init; }
    public string? ExpiringSoonDocumentTypes { get; init; }
    public DateTime? NextExpirationDate { get; init; }
}

public sealed record GetEmployeeRecordCompletenessQuery(
    int ActorUserId,
    int? DepartmentId,
    bool OnlyIncomplete,
    string? SearchTerm);

public sealed record EmployeeRecordCompletenessResult(
    bool IsSuccessful,
    DocumentErrorCode ErrorCode,
    IReadOnlyList<EmployeeRecordCompletenessData> Records);

public interface IGetEmployeeRecordCompletenessService
{
    Task<EmployeeRecordCompletenessResult> GetAsync(
        GetEmployeeRecordCompletenessQuery query,
        CancellationToken cancellationToken);
}

public sealed class GetEmployeeRecordCompletenessService
    : IGetEmployeeRecordCompletenessService
{
    private readonly IDocumentRepository _documentRepository;

    public GetEmployeeRecordCompletenessService(
        IDocumentRepository documentRepository)
    {
        ArgumentNullException.ThrowIfNull(documentRepository);

        _documentRepository = documentRepository;
    }

    public async Task<EmployeeRecordCompletenessResult> GetAsync(
        GetEmployeeRecordCompletenessQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        string? searchTerm =
            DocumentValidation.NormalizeOptionalText(query.SearchTerm);

        if (!DocumentValidation.IsValidPositiveId(query.ActorUserId)
            || !DocumentValidation.IsValidOptionalPositiveId(query.DepartmentId)
            || !DocumentValidation.IsValidSearchTerm(searchTerm))
        {
            return new EmployeeRecordCompletenessResult(
                false,
                DocumentErrorCode.InvalidRequest,
                []);
        }

        try
        {
            IReadOnlyList<EmployeeRecordCompletenessData> records =
                await _documentRepository.GetEmployeeRecordCompletenessAsync(
                    query.ActorUserId,
                    query.DepartmentId,
                    query.OnlyIncomplete,
                    searchTerm,
                    cancellationToken);

            return new EmployeeRecordCompletenessResult(
                true,
                DocumentErrorCode.None,
                records);
        }
        catch (DocumentPersistenceException exception)
        {
            return new EmployeeRecordCompletenessResult(
                false,
                exception.ErrorCode,
                []);
        }
    }
}
