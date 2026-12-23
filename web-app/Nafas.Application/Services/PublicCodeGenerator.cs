using System.Security.Cryptography;

namespace Nafas.Application.Services;

/// <summary>Anonymous report ids like NF-7K2Q9 (no 0/O/1/I/L to avoid misreading).</summary>
public static class PublicCodeGenerator
{
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    public static string Generate(int length = 5)
    {
        Span<char> chars = stackalloc char[length];
        for (var i = 0; i < length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return "NF-" + new string(chars);
    }
}
