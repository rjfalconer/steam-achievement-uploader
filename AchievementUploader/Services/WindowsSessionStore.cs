#if WINDOWS
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

internal sealed class WindowsSessionStore(string? directory = null)
{
    internal static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamAchievementUploader");

    private readonly string _directory = directory ?? Path.Combine(DataDirectory, "Sessions");

    private string FileName(uint appId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        return Path.Combine(_directory, appId.ToString(CultureInfo.InvariantCulture) + ".dpapi");
    }

    private static byte[] Purpose(uint appId) =>
        Encoding.UTF8.GetBytes(FormattableString.Invariant($"SteamAchievementUploader/session/v1/{appId}"));

    internal void Save(uint appId, SteamSession session)
    {
        if (session.AppId != appId.ToString(CultureInfo.InvariantCulture))
        {
            throw new InvalidOperationException("Refusing to save a session for another AppID.");
        }

        var target = FileName(appId);
        Directory.CreateDirectory(_directory);
        var temporary = Path.Combine(_directory, Path.GetRandomFileName());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(session);
        try
        {
            var encrypted = ProtectedData.Protect(bytes, Purpose(appId), DataProtectionScope.CurrentUser);
            using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(encrypted);
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            File.Delete(temporary);
        }
    }

    internal SteamSession Read(uint appId)
    {
        var path = FileName(appId);
        var error = $"No usable saved session for AppID {appId}. Run login --app-id {appId}.";
        try
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), Purpose(appId), DataProtectionScope.CurrentUser);
            try
            {
                var session = JsonSerializer.Deserialize<SteamSession>(bytes);
                if (session?.AppId != appId.ToString(CultureInfo.InvariantCulture))
                {
                    throw new InvalidOperationException(error);
                }

                return PortalSession.Create(appId, session.SessionId, session.SteamLoginSecure, error, encoded: false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(error);
        }
    }

    internal void Forget(uint appId)
    {
        var path = FileName(appId);
        if (Directory.Exists(_directory))
        {
            File.Delete(path);
        }
    }
}
#endif
