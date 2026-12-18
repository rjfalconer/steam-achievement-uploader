using System.Text.Json;
using System.Text.Json.Serialization;
using AchievementUploader.Models;

namespace AchievementUploader;

internal static class DraftFiles
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<SteamAchievementPermission>(allowIntegerValues: false) },
    };

    internal static async Task<T> ReadAsync<T>(FileInfo input, CancellationToken token) where T : class =>
        JsonSerializer.Deserialize<T>(await File.ReadAllBytesAsync(input.FullName, token), Options)
        ?? throw new InvalidDataException($"Empty file '{input.Name}'.");

    internal static async Task WriteAsync<T>(FileInfo output, T value, CancellationToken token)
    {
        await using var file = output.Open(FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(file, value, Options, token);
    }
}
