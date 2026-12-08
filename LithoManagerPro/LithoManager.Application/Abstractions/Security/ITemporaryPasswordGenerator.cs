namespace LithoManager.Application.Abstractions.Security;

/// <summary>
/// Generates the temporary passwords that administrators hand to users.
/// They must satisfy <see cref="IPasswordPolicy"/>.
/// </summary>
public interface ITemporaryPasswordGenerator
{
    string Generate();
}
