using System.Security.Claims;
using LithoManager.Api.Authorization;
using LithoManager.Api.Contracts.Security;
using LithoManager.Api.Extensions;
using LithoManager.Application.Features.Authentication.Login;
using LithoManager.Application.Features.Security.UserAdministration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LithoManager.Api.Controllers;

/// <summary>
/// Account administration. There is no public registration: only
/// SuperAdministrator and HumanResourcesAdministrator manage accounts, and
/// the HR administrator only regular ones (HR staff and employees).
/// </summary>
[ApiController]
[Route("api/security/users")]
[Authorize(Policy = AuthorizationPolicyNames.UserAdministration)]
public sealed class UsersController : ControllerBase
{
    private readonly IUserAdministrationService _service;

    public UsersController(IUserAdministrationService service)
    {
        ArgumentNullException.ThrowIfNull(service);

        _service = service;
    }

    [HttpGet]
    [Produces("application/json")]
    public async Task<ActionResult<IReadOnlyList<UserAccountResponse>>> GetUsers(
        [FromQuery] string? searchTerm,
        [FromQuery] string? roleCode,
        [FromQuery] bool? isActive,
        CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        UserAccountsResult result = await _service.GetUsersAsync(
            searchTerm,
            roleCode,
            isActive,
            cancellationToken);

        if (!result.IsSuccessful)
        {
            return CreateFailureResponse(result.ErrorCode, correlationId);
        }

        return Ok(result.Items.Select(UserAdministrationResponseMapper.Map).ToList());
    }

    /// <summary>Roles the signed-in administrator is allowed to assign.</summary>
    [HttpGet("assignable-roles")]
    [Produces("application/json")]
    public ActionResult<AssignableRolesResponse> GetAssignableRoles()
    {
        this.PrepareNoStoreResponse();

        // The JWT uses "role" as the role claim type (see
        // AuthenticationExtensions); read it the same way RequireRole does.
        string roleClaimType =
            (User.Identity as ClaimsIdentity)?.RoleClaimType ?? ClaimTypes.Role;

        string? actorRoleCode = User.FindFirstValue(roleClaimType);

        return Ok(new AssignableRolesResponse(RoleCodes.AssignableBy(actorRoleCode)));
    }

    [HttpPost]
    [Consumes("application/json")]
    [Produces("application/json")]
    public async Task<ActionResult<UserAccountWithTemporaryPasswordResponse>> CreateUser(
        [FromBody] CreateUserAccountRequest request,
        CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        if (!TryPrepareActor(correlationId, out int actorUserId, out AuthenticationRequestContext? context, out ActionResult? unauthorized))
        {
            return unauthorized!;
        }

        UserAccountResult result = await _service.CreateAsync(
            new CreateUserAccountCommand(
                request.EmailAddress,
                request.RoleCode,
                request.EmployeeId,
                actorUserId,
                context!),
            cancellationToken);

        if (!result.IsSuccessful)
        {
            return CreateFailureResponse(result.ErrorCode, correlationId);
        }

        return StatusCode(
            StatusCodes.Status201Created,
            new UserAccountWithTemporaryPasswordResponse(
                UserAdministrationResponseMapper.Map(result.User!),
                result.TemporaryPassword!));
    }

    [HttpPatch("{userId:int}/role")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public async Task<ActionResult<UserAccountResponse>> ChangeRole(
        int userId,
        [FromBody] ChangeUserRoleRequest request,
        CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        if (!PayrollControllerExtensions.TryParsePayrollRowVersion(request.ExpectedRowVersion, out byte[] rowVersion))
        {
            return BadRequest(this.CreateInvalidPayrollRowVersionProblem(correlationId));
        }

        if (!TryPrepareActor(correlationId, out int actorUserId, out AuthenticationRequestContext? context, out ActionResult? unauthorized))
        {
            return unauthorized!;
        }

        UserAccountResult result = await _service.ChangeRoleAsync(
            new ChangeUserRoleCommand(userId, request.RoleCode, rowVersion, actorUserId, context!),
            cancellationToken);

        return result.IsSuccessful
            ? Ok(UserAdministrationResponseMapper.Map(result.User!))
            : CreateFailureResponse(result.ErrorCode, correlationId);
    }

    [HttpPatch("{userId:int}/status")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public async Task<ActionResult<UserAccountResponse>> SetStatus(
        int userId,
        [FromBody] SetUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        if (!PayrollControllerExtensions.TryParsePayrollRowVersion(request.ExpectedRowVersion, out byte[] rowVersion))
        {
            return BadRequest(this.CreateInvalidPayrollRowVersionProblem(correlationId));
        }

        if (!TryPrepareActor(correlationId, out int actorUserId, out AuthenticationRequestContext? context, out ActionResult? unauthorized))
        {
            return unauthorized!;
        }

        UserAccountResult result = await _service.SetStatusAsync(
            new SetUserStatusCommand(userId, request.IsActive, rowVersion, actorUserId, context!),
            cancellationToken);

        return result.IsSuccessful
            ? Ok(UserAdministrationResponseMapper.Map(result.User!))
            : CreateFailureResponse(result.ErrorCode, correlationId);
    }

    [HttpPost("{userId:int}/temporary-password")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public async Task<ActionResult<UserAccountWithTemporaryPasswordResponse>> ResetPassword(
        int userId,
        [FromBody] ResetUserPasswordRequest request,
        CancellationToken cancellationToken)
    {
        Guid correlationId = this.PrepareNoStoreResponse();

        if (!PayrollControllerExtensions.TryParsePayrollRowVersion(request.ExpectedRowVersion, out byte[] rowVersion))
        {
            return BadRequest(this.CreateInvalidPayrollRowVersionProblem(correlationId));
        }

        if (!TryPrepareActor(correlationId, out int actorUserId, out AuthenticationRequestContext? context, out ActionResult? unauthorized))
        {
            return unauthorized!;
        }

        UserAccountResult result = await _service.ResetPasswordAsync(
            new ResetUserPasswordCommand(userId, rowVersion, actorUserId, context!),
            cancellationToken);

        if (!result.IsSuccessful)
        {
            return CreateFailureResponse(result.ErrorCode, correlationId);
        }

        return Ok(new UserAccountWithTemporaryPasswordResponse(
            UserAdministrationResponseMapper.Map(result.User!),
            result.TemporaryPassword!));
    }

    private bool TryPrepareActor(
        Guid correlationId,
        out int actorUserId,
        out AuthenticationRequestContext? requestContext,
        out ActionResult? unauthorizedResult)
    {
        requestContext = null;
        unauthorizedResult = null;

        if (!this.TryResolveAuthenticatedUserId(out actorUserId))
        {
            unauthorizedResult = Unauthorized(this.CreateProblemDetails(
                StatusCodes.Status401Unauthorized,
                "Token inválido",
                "No fue posible identificar al usuario.",
                "invalid_token",
                correlationId));

            return false;
        }

        requestContext = this.CreateAuthenticationRequestContext(correlationId);
        return true;
    }

    private ObjectResult CreateFailureResponse(
        UserAdministrationErrorCode errorCode,
        Guid correlationId)
    {
        (int statusCode, string apiErrorCode, string title, string detail) = errorCode switch
        {
            UserAdministrationErrorCode.InvalidRequest =>
                (StatusCodes.Status400BadRequest, "invalid_request", "Solicitud inválida", "Revise los datos enviados."),
            UserAdministrationErrorCode.AccessNotAvailable =>
                (StatusCodes.Status403Forbidden, "access_not_available", "Acceso no disponible", "La cuenta no está habilitada para administrar usuarios."),
            UserAdministrationErrorCode.RoleNotAllowed =>
                (StatusCodes.Status403Forbidden, "role_not_allowed", "Rol no permitido", "Solo un SuperAdministrador puede administrar cuentas de administradores."),
            UserAdministrationErrorCode.RoleNotFound =>
                (StatusCodes.Status404NotFound, "role_not_found", "Rol no encontrado", "El rol indicado no existe o no está activo."),
            UserAdministrationErrorCode.DuplicateEmail =>
                (StatusCodes.Status409Conflict, "duplicate_email", "Correo en uso", "Ya existe un usuario con ese correo."),
            UserAdministrationErrorCode.EmployeeNotFound =>
                (StatusCodes.Status404NotFound, "employee_not_found", "Empleado no encontrado", "El empleado indicado no existe."),
            UserAdministrationErrorCode.EmployeeInactive =>
                (StatusCodes.Status409Conflict, "employee_inactive", "Empleado inactivo", "El empleado indicado no está activo."),
            UserAdministrationErrorCode.EmployeeAlreadyLinked =>
                (StatusCodes.Status409Conflict, "employee_already_linked", "Empleado ya vinculado", "El empleado ya tiene un usuario."),
            UserAdministrationErrorCode.UserNotFound =>
                (StatusCodes.Status404NotFound, "user_not_found", "Usuario no encontrado", "El usuario indicado no existe."),
            UserAdministrationErrorCode.ConcurrencyConflict =>
                (StatusCodes.Status409Conflict, "concurrency_conflict", "El usuario fue modificado", "Actualice la información e intente nuevamente."),
            UserAdministrationErrorCode.SelfModification =>
                (StatusCodes.Status409Conflict, "self_modification", "Acción sobre su propia cuenta", "No puede cambiar el rol, el estado ni la contraseña de su propia cuenta desde aquí."),
            UserAdministrationErrorCode.InvalidState =>
                (StatusCodes.Status409Conflict, "invalid_state", "Estado no válido", "La cuenta ya está en ese estado o debe reactivarse primero."),
            _ =>
                (StatusCodes.Status500InternalServerError, "user_administration_error", "Error al administrar usuarios", "No fue posible completar la operación."),
        };

        return StatusCode(
            statusCode,
            this.CreateProblemDetails(statusCode, title, detail, apiErrorCode, correlationId));
    }
}
