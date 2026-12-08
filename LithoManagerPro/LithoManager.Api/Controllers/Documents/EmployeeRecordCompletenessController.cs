using LithoManager.Api.Authorization;
using LithoManager.Api.Extensions;
using LithoManager.Application.Features.Documents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LithoManager.Api.Controllers.Documents;

public sealed record EmployeeRecordCompletenessResponse(
    int EmployeeId,
    string IdentificationNumber,
    string FirstName,
    string LastName,
    int DepartmentId,
    string DepartmentName,
    int RequiredCount,
    int CompliantCount,
    bool IsComplete,
    IReadOnlyList<string> MissingDocumentTypes,
    IReadOnlyList<int> MissingDocumentTypeIds,
    IReadOnlyList<string> ExpiredDocumentTypes,
    IReadOnlyList<string> ExpiringSoonDocumentTypes,
    DateOnly? NextExpirationDate);

/// <summary>
/// Which employees have an incomplete record: required document types
/// (DocumentTypes.IsRequired) that are missing, expired or about to expire.
/// </summary>
[ApiController]
[Route("api/documents/record-completeness")]
[Authorize(Policy = AuthorizationPolicyNames.DocumentAdministration)]
public sealed class EmployeeRecordCompletenessController : ControllerBase
{
    private readonly IGetEmployeeRecordCompletenessService _service;

    public EmployeeRecordCompletenessController(
        IGetEmployeeRecordCompletenessService service)
    {
        ArgumentNullException.ThrowIfNull(service);

        _service = service;
    }

    [HttpGet]
    [Produces("application/json")]
    public async Task<ActionResult<IReadOnlyList<EmployeeRecordCompletenessResponse>>>
        GetEmployeeRecordCompleteness(
            [FromQuery] int? departmentId,
            [FromQuery] bool onlyIncomplete,
            [FromQuery] string? searchTerm,
            CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        if (!this.TryPrepareDocumentMutationContext(
                correlationId,
                out int actorUserId,
                out _,
                out ActionResult? unauthorizedResult))
        {
            return unauthorizedResult!;
        }

        EmployeeRecordCompletenessResult result = await _service.GetAsync(
            new GetEmployeeRecordCompletenessQuery(
                actorUserId,
                departmentId,
                onlyIncomplete,
                searchTerm),
            cancellationToken);

        if (!result.IsSuccessful)
        {
            return this.CreateDocumentFailureResponse(result.ErrorCode, correlationId);
        }

        return Ok(result.Records.Select(Map).ToList());
    }

    private static EmployeeRecordCompletenessResponse Map(
        EmployeeRecordCompletenessData record)
    {
        return new EmployeeRecordCompletenessResponse(
            record.EmployeeId,
            record.IdentificationNumber,
            record.FirstName,
            record.LastName,
            record.DepartmentId,
            record.DepartmentName,
            record.RequiredCount,
            record.CompliantCount,
            record.IsComplete,
            Split(record.MissingDocumentTypes, ", "),
            Split(record.MissingDocumentTypeIds, ",").Select(int.Parse).ToList(),
            Split(record.ExpiredDocumentTypes, ", "),
            Split(record.ExpiringSoonDocumentTypes, ", "),
            record.NextExpirationDate is DateTime date
                ? DateOnly.FromDateTime(date)
                : null);
    }

    private static IReadOnlyList<string> Split(string? value, string separator)
    {
        return string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
