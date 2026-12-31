    
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Konscious.Security.Cryptography;

namespace ClassIsland.Services;

/// <summary>
/// Settings 本地密码的 Argon2id 哈希记录。
/// </summary>
public sealed class SettingsPasswordHashRecord
{
    public int FormatVersion { get; set; } = 1;

    public string Kdf { get; set; } = "argon2id";

    public string Salt { get; set; } = string.Empty;

    public string Hash { get; set; } = string.Empty;

    public int MemorySize { get; set; } = 19 * 1024;

    public int Iterations { get; set; } = 2;

    public int DegreeOfParallelism { get; set; } = 1;
}

/// <summary>
/// Settings 本地密码哈希服务。
/// 只负责密码哈希，不负责凭据存储和事务恢复。
/// </summary>
public sealed class SettingsPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;

    private const int MemorySize = 19 * 1024;
    private const int Iterations = 2;
    private const int DegreeOfParallelism = 1;

    /// <summary>
    /// 创建新的 Argon2id 密码哈希记录。
    /// </summary>
    public async Task<SettingsPasswordHashRecord> HashAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (password.Length == 0)
        {
            throw new ArgumentException(
                "密码不能为空。",
                nameof(password));
        }

        var passwordBytes = Encoding.UTF8.GetBytes(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);

        try
        {
            var hash = await Task.Run(
                () => DeriveHash(passwordBytes, salt),
                cancellationToken).ConfigureAwait(false);

            return new SettingsPasswordHashRecord
            {
                FormatVersion = 1,
                Kdf = "argon2id",
                Salt = Convert.ToBase64String(salt),
                Hash = Convert.ToBase64String(hash),
                MemorySize = MemorySize,
                Iterations = Iterations,
                DegreeOfParallelism = DegreeOfParallelism
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    /// <summary>
    /// 验证密码。无法识别或不支持的记录一律验证失败。
    /// </summary>
    public async Task<bool> VerifyAsync(
        string password,
        SettingsPasswordHashRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(record);

        if (!IsSupportedRecord(record))
        {
            return false;
        }

        byte[] salt;
        byte[] expectedHash;

        try
        {
            salt = Convert.FromBase64String(record.Salt);
            expectedHash = Convert.FromBase64String(record.Hash);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length != SaltSize || expectedHash.Length != HashSize)
        {
            return false;
        }

        var passwordBytes = Encoding.UTF8.GetBytes(password);

        try
        {
            var actualHash = await Task.Run(
                () => DeriveHash(passwordBytes, salt),
                cancellationToken).ConfigureAwait(false);

            try
            {
                return CryptographicOperations.FixedTimeEquals(
                    actualHash,
                    expectedHash);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(actualHash);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(expectedHash);
        }
    }

    private static bool IsSupportedRecord(
        SettingsPasswordHashRecord record)
    {
        return record.FormatVersion == 1
               && string.Equals(
                   record.Kdf,
                   "argon2id",
                   StringComparison.Ordinal)
               && record.MemorySize == MemorySize
               && record.Iterations == Iterations
               && record.DegreeOfParallelism == DegreeOfParallelism;
    }

    private static byte[] DeriveHash(byte[] password, byte[] salt)
    {
        using var argon2 = new Argon2id(password)
        {
            Salt = salt,
            MemorySize = MemorySize,
            Iterations = Iterations,
            DegreeOfParallelism = DegreeOfParallelism
        };

        return argon2.GetBytes(HashSize);
    }
}
