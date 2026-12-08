using System.Security.Cryptography;
using LithoManager.Application.Abstractions.Security;

namespace LithoManager.Application.Security;

/// <summary>
/// Cryptographically random temporary passwords that always satisfy the
/// password policy: one character from each class, the rest from all of
/// them, shuffled. Characters that are easy to confuse when read aloud or
/// copied by hand (0/O, 1/l/I) are excluded.
/// </summary>
public sealed class TemporaryPasswordGenerator : ITemporaryPasswordGenerator
{
    public const int Length = 16;

    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lowercase = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%*-_+=?";
    private const string All = Uppercase + Lowercase + Digits + Symbols;

    public string Generate()
    {
        char[] password = new char[Length];

        password[0] = Pick(Uppercase);
        password[1] = Pick(Lowercase);
        password[2] = Pick(Digits);
        password[3] = Pick(Symbols);

        for (int index = 4; index < Length; index++)
        {
            password[index] = Pick(All);
        }

        // Fisher-Yates shuffle so the guaranteed classes are not always
        // in the first four positions.
        for (int index = Length - 1; index > 0; index--)
        {
            int swap = RandomNumberGenerator.GetInt32(index + 1);
            (password[index], password[swap]) = (password[swap], password[index]);
        }

        return new string(password);
    }

    private static char Pick(string characters)
    {
        return characters[RandomNumberGenerator.GetInt32(characters.Length)];
    }
}
