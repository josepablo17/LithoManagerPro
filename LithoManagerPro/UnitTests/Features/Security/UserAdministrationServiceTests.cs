using LithoManager.Application.Abstractions.Security;
using LithoManager.Application.Features.Authentication.Login;
using LithoManager.Application.Features.Security.UserAdministration;
using LithoManager.Application.Security;
using LithoManager.UnitTests.TestDoubles.Persistence;
using LithoManager.UnitTests.TestDoubles.Security;
using LithoManager.UnitTests.TestDoubles.Time;
using Xunit;

namespace LithoManager.UnitTests.Features.Security;

public sealed class UserAdministrationServiceTests
{
    private const int ActorUserId = 1;

    private static readonly DateTimeOffset Now =
        new(2026, 11, 27, 15, 0, 0, TimeSpan.Zero);

    private static readonly byte[] RowVersion = [0, 0, 0, 0, 0, 0, 0, 1];

    private static readonly AuthenticationRequestContext RequestContext =
        new(Guid.Parse("44444444-4444-4444-4444-444444444444"), "127.0.0.1", "tests", "/api/security/users");

    private readonly FakeUserAdministrationRepository _repository = new();
    private readonly FakePasswordService _passwordService = new() { HashToReturn = "hashed" };

    [Fact]
    public async Task CreateAsync_ValidRequest_HashesATemporaryPasswordAndReturnsItOnce()
    {
        UserAccountResult result = await CreateService().CreateAsync(
            new CreateUserAccountCommand("  Ana.Rojas@LithoManager.local ", "employee", 7, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.True(result.IsSuccessful);
        Assert.NotNull(result.TemporaryPassword);

        // Only the hash reaches the database.
        Assert.Equal("hashed", _repository.PasswordHash);
        Assert.Equal(result.TemporaryPassword, _passwordService.PasswordReceivedForHash);

        Assert.Equal("ana.rojas@lithomanager.local", _repository.CreatedEmailAddress);
        Assert.Equal(RoleCodes.Employee, _repository.CreatedRoleCode);
        Assert.Equal(7, _repository.CreatedEmployeeId);
        Assert.Equal(Now.UtcDateTime.AddHours(72), _repository.TemporaryPasswordExpiresAtUtc);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("ana rojas@lithomanager.local")]
    [InlineData("ana@localhost")]
    [InlineData("")]
    public async Task CreateAsync_InvalidEmail_IsRejectedBeforeThePersistenceLayer(string emailAddress)
    {
        UserAccountResult result = await CreateService().CreateAsync(
            new CreateUserAccountCommand(emailAddress, RoleCodes.Employee, null, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAdministrationErrorCode.InvalidRequest, result.ErrorCode);
        Assert.Equal(0, _repository.CallCount);
    }

    [Fact]
    public async Task CreateAsync_UnknownRole_IsRejected()
    {
        UserAccountResult result = await CreateService().CreateAsync(
            new CreateUserAccountCommand("ana@lithomanager.local", "Root", null, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAdministrationErrorCode.InvalidRequest, result.ErrorCode);
        Assert.Equal(0, _repository.CallCount);
    }

    [Fact]
    public async Task CreateAsync_DatabaseRejectsTheRole_ReturnsRoleNotAllowedWithoutPassword()
    {
        _repository.ExceptionToThrow = new UserAdministrationPersistenceException(
            UserAdministrationErrorCode.RoleNotAllowed,
            "Only a SuperAdministrator can administer administrator accounts.",
            new InvalidOperationException());

        UserAccountResult result = await CreateService().CreateAsync(
            new CreateUserAccountCommand("ana@lithomanager.local", RoleCodes.SuperAdministrator, null, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAdministrationErrorCode.RoleNotAllowed, result.ErrorCode);
        Assert.Null(result.TemporaryPassword);
    }

    [Fact]
    public async Task SetStatusAsync_OwnAccount_IsRejectedBeforeThePersistenceLayer()
    {
        UserAccountResult result = await CreateService().SetStatusAsync(
            new SetUserStatusCommand(ActorUserId, false, RowVersion, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAdministrationErrorCode.SelfModification, result.ErrorCode);
        Assert.Equal(0, _repository.CallCount);
    }

    [Theory]
    [InlineData(true, UserAccountAction.Activate)]
    [InlineData(false, UserAccountAction.Deactivate)]
    public async Task SetStatusAsync_MapsToTheMatchingAction(bool isActive, UserAccountAction expected)
    {
        UserAccountResult result = await CreateService().SetStatusAsync(
            new SetUserStatusCommand(10, isActive, RowVersion, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.True(result.IsSuccessful);
        Assert.Equal(expected, _repository.Action);
        Assert.Null(result.TemporaryPassword);
        Assert.Null(_repository.PasswordHash);
    }

    [Fact]
    public async Task ChangeRoleAsync_NormalizesTheRoleCode()
    {
        await CreateService().ChangeRoleAsync(
            new ChangeUserRoleCommand(10, "humanresourcesstaff", RowVersion, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAccountAction.ChangeRole, _repository.Action);
        Assert.Equal(RoleCodes.HumanResourcesStaff, _repository.RoleCode);
    }

    [Fact]
    public async Task ChangeRoleAsync_WithoutRowVersion_IsRejected()
    {
        UserAccountResult result = await CreateService().ChangeRoleAsync(
            new ChangeUserRoleCommand(10, RoleCodes.Employee, null, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.Equal(UserAdministrationErrorCode.InvalidRequest, result.ErrorCode);
        Assert.Equal(0, _repository.CallCount);
    }

    [Fact]
    public async Task ResetPasswordAsync_IssuesANewTemporaryPassword()
    {
        UserAccountResult result = await CreateService().ResetPasswordAsync(
            new ResetUserPasswordCommand(10, RowVersion, ActorUserId, RequestContext),
            CancellationToken.None);

        Assert.True(result.IsSuccessful);
        Assert.Equal(UserAccountAction.ResetPassword, _repository.Action);
        Assert.NotNull(result.TemporaryPassword);
        Assert.Equal("hashed", _repository.PasswordHash);
        Assert.Equal(Now.UtcDateTime.AddHours(72), _repository.TemporaryPasswordExpiresAtUtc);
    }

    [Fact]
    public async Task CreateAsync_GeneratorThatBreaksThePolicy_FailsInsteadOfIssuingAWeakPassword()
    {
        UserAdministrationService service = CreateService(new FixedPasswordGenerator("weak"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(
            new CreateUserAccountCommand("ana@lithomanager.local", RoleCodes.Employee, null, ActorUserId, RequestContext),
            CancellationToken.None));

        Assert.Equal(0, _repository.CallCount);
    }

    [Theory]
    [InlineData(RoleCodes.SuperAdministrator, 4)]
    [InlineData(RoleCodes.HumanResourcesAdministrator, 2)]
    [InlineData(RoleCodes.HumanResourcesStaff, 0)]
    [InlineData(null, 0)]
    public void AssignableBy_FollowsTheAdministrationRules(string? actorRoleCode, int expectedCount)
    {
        IReadOnlyList<string> roles = RoleCodes.AssignableBy(actorRoleCode);

        Assert.Equal(expectedCount, roles.Count);

        if (actorRoleCode == RoleCodes.HumanResourcesAdministrator)
        {
            Assert.DoesNotContain(RoleCodes.SuperAdministrator, roles);
            Assert.DoesNotContain(RoleCodes.HumanResourcesAdministrator, roles);
        }
    }

    private UserAdministrationService CreateService(
        ITemporaryPasswordGenerator? generator = null)
    {
        return new UserAdministrationService(
            _repository,
            _passwordService,
            new PasswordPolicy(),
            generator ?? new TemporaryPasswordGenerator(),
            new FixedTimeProvider(Now));
    }

    private sealed class FixedPasswordGenerator(string password) : ITemporaryPasswordGenerator
    {
        public string Generate() => password;
    }
}

public sealed class TemporaryPasswordGeneratorTests
{
    [Fact]
    public void Generate_AlwaysSatisfiesThePasswordPolicy()
    {
        TemporaryPasswordGenerator generator = new();
        PasswordPolicy policy = new();
        HashSet<string> generated = [];

        for (int index = 0; index < 500; index++)
        {
            string password = generator.Generate();

            Assert.Equal(TemporaryPasswordGenerator.Length, password.Length);
            Assert.True(policy.IsStrongPassword(password), password);

            // No characters that are easy to confuse when copied by hand.
            Assert.DoesNotContain(password, character => "0O1lI".Contains(character));

            generated.Add(password);
        }

        Assert.Equal(500, generated.Count);
    }
}
