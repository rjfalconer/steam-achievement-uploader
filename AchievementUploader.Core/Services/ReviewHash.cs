using System.Security.Cryptography;
using System.Text.Json;

namespace AchievementUploader.Services;

internal static class ReviewHash
{
    internal static string Of<T>(T plan) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan)));
}
