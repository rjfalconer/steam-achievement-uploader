using System.Security.Cryptography;
using System.Text.Json.Serialization;
using AchievementUploader.Models;
using ImageMagick;

namespace AchievementUploader.Services;

internal sealed record IconUpload(string ApiName, bool Locked, string FileName, string MediaType, [property: JsonIgnore] byte[] Bytes)
{
    // The bytes sent are exactly those reviewed, even if a file changes mid-batch.
    public string Sha256 { get; } = Convert.ToHexString(SHA256.HashData(Bytes));

    internal static IconUpload[] Read(DefinitionPackage package, string folder, CancellationToken token)
    {
        var rows = package.Achievements.Select(row => new Achievement { Id = row.ApiName }).ToArray();
        SteamworksBulkExport.AssignIcons(rows, folder, token);
        var icons = new List<IconUpload>();
        foreach (var row in rows)
        {
            foreach (var (path, locked) in new[] { (row.IconPath, false), (row.UnachievedIconPath, true) })
            {
                if (path is null) continue;
                token.ThrowIfCancellationRequested();
                var bytes = File.ReadAllBytes(path);
                var type = new MagickImageInfo(bytes).Format switch
                {
                    MagickFormat.Jpeg => "image/jpeg",
                    MagickFormat.Png => "image/png",
                    _ => throw new InvalidDataException($"Expected a JPEG or PNG for '{row.Id}'.")
                };
                icons.Add(new(row.Id, locked, Path.GetFileName(path), type, bytes));
            }
        }

        if (icons.Count == 0) throw new InvalidDataException("No matching icons found in --images.");
        return icons.ToArray();
    }
}
