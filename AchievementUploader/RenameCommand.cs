using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class RenameCommand
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static Command Create()
    {
        var app = new Option<uint>("--app-id") { Required = true, Description = "Target Steam AppID" };
        var backup = new Option<FileInfo>("--backup") { Required = true, Description = "Editor schema saved with sync --backup before renaming" };
        var map = new Option<FileInfo>("--map") { Required = true, Description = "JSON object mapping existing achievement API names to new names" };
        var apply = new Option<string?>("--apply") { Description = "Rename in place using the reviewed plan hash" };
        var useLogin = LoginCommand.UseLogin();
        var command = new Command("rename", "Rename achievements on their existing Steamworks records. Defaults to a dry run.")
        {
            app, backup, map, apply, useLogin
        };
        command.SetAction(async (result, token) =>
        {
            try
            {
                var id = result.GetRequiredValue(app);
                var archive = await ReadAsync<EditorSchema>(result.GetRequiredValue(backup), token);
                if (archive.AppId != id || id == 0)
                {
                    throw new InvalidDataException($"The backup does not match AppID {id}.");
                }

                var names = await ReadAsync<Dictionary<string, string>>(result.GetRequiredValue(map), token);
                using var client = new SteamApiClient(result.GetValue(useLogin)
                    ? PortalSession.Load(id)
                    : PortalSession.FromEnvironment(id));
                await client.RenameAsync(archive, names, result.GetValue(apply), token);
                return 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Rename stopped. {ex.Message}");
                return 1;
            }
        });
        return command;
    }

    internal static async Task<T> ReadAsync<T>(FileInfo input, CancellationToken token) where T : class =>
        JsonSerializer.Deserialize<T>(await File.ReadAllBytesAsync(input.FullName, token), Options)
        ?? throw new InvalidDataException($"Empty file '{input.Name}'.");
}
