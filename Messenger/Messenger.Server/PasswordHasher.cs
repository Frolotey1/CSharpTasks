using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;

public static class PasswordHasher
{
    public static string Hash(string password)
    {
        Span<byte> salt = RandomNumberGenerator.GetBytes(16);
        Span<byte> hash = Rfc2898DeriveBytes.Pbkdf2
        (
            password,
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32
        );

        string saltConvertResult = Convert.ToBase64String(salt);
        string hashConvertResult = Convert.ToBase64String(hash);

        return $"{saltConvertResult}.{hashConvertResult}";
    }

    public static bool Verify(string password, string storedHash)
    {
        string[] parts = storedHash.Split('.');

        if (parts.Length != 2)
            return false;

        Span<byte> salt = Convert.FromBase64String(parts[0]);
        Span<byte> hash = Convert.FromBase64String(parts[1]);

        Span<byte> testHash = Rfc2898DeriveBytes.Pbkdf2
        (
            password,
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32
        );

        return CryptographicOperations.FixedTimeEquals(hash,testHash);
    }
}
