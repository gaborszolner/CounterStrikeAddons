using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities;
using CounterStrikeSharp.API.Modules.Menu;
using Microsoft.Extensions.Logging;
using SharedLibrary;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        private void MapHandlerAction(CCSPlayerController adminPlayer, ChatMenuOption option)
        {
            var mapMenu = new CenterHtmlMenu(Msg.Get("MapMenuTitle"), this);

            mapMenu.AddMenuOption(Msg.Get("AddMap"), (controller, _) => StartAddMap(controller));
            mapMenu.AddMenuOption(Msg.Get("DeleteMap"), (controller, _) => ShowDeleteMapMenu(controller));
            mapMenu.AddMenuOption(Msg.Get("CleanMapFiles"), (controller, _) => ShowCleanMapFilesConfirmMenu(controller));
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, mapMenu);
        }

        private List<string>? GetOrphanWorkshopFolders()
        {
            // Without a map list every folder would look orphaned, so refuse to clean.
            if (!File.Exists(_mapListFilePath) || !Directory.Exists(_workshopContentDirectory))
            {
                return null;
            }

            var listedIds = GetMaps(_mapListFilePath).Values
                .Where(id => !string.IsNullOrEmpty(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var currentMapVpk = $"{Server.MapName?.Trim()}.vpk";

            return Directory.GetDirectories(_workshopContentDirectory)
                .Where(dir =>
                {
                    var id = Path.GetFileName(dir);
                    return id.All(char.IsDigit) &&
                           !listedIds.Contains(id) &&
                           Directory.GetFiles(dir, currentMapVpk, SearchOption.AllDirectories).Length == 0;
                })
                .ToList();
        }

        private void ShowCleanMapFilesConfirmMenu(CCSPlayerController adminPlayer)
        {
            // Acf entries without map files crash the server, and removing them deletes nothing on disk
            int staleCount = RemoveStaleAcfEntries(adminPlayer);

            var orphans = GetOrphanWorkshopFolders();
            if (orphans is null)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesUnavailable")}");
                return;
            }
            if (orphans.Count == 0)
            {
                if (staleCount == 0)
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesNothing")}");
                }
                PrintMapListSize(adminPlayer);
                return;
            }

            var confirmMenu = new CenterHtmlMenu(Msg.Get("CleanMapFilesConfirm", orphans.Count), this);
            confirmMenu.AddMenuOption(Msg.Get("Yes"), (controller, _) =>
            {
                MenuManager.GetActiveMenu(controller)?.Close();
                CleanMapFiles(controller);
            });
            confirmMenu.AddMenuOption(Msg.Get("No"), (controller, _) => MenuManager.GetActiveMenu(controller)?.Close());
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, confirmMenu);
        }

        private void CleanMapFiles(CCSPlayerController adminPlayer)
        {
            var orphans = GetOrphanWorkshopFolders();
            if (orphans is null)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesUnavailable")}");
                return;
            }

            var deletedMaps = new List<(string Name, string Id)>();
            foreach (var folder in orphans)
            {
                var id = Path.GetFileName(folder);
                try
                {
                    var mapName = GetWorkshopMapName(folder);
                    WorkshopFiles.DeleteWorkshopMap(_workshopContentDirectory, _workshopAcfFilePath, id);
                    deletedMaps.Add((mapName, id));
                    Logger?.LogInformation($"{PluginPrefix} Orphan workshop map deleted: {mapName} ({id}) from {folder} by {adminPlayer.PlayerName}");
                }
                catch (Exception ex)
                {
                    Logger?.LogError($"{PluginPrefix} Error deleting orphan workshop folder '{folder}': {ex.Message}");
                }
            }

            adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesDone", deletedMaps.Count, orphans.Count - deletedMaps.Count)}");
            foreach (var (name, id) in deletedMaps)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesDeletedMap", name, id)}");
            }
            PrintMapListSize(adminPlayer);
        }

        // Total downloaded size of the workshop maps in the map list, based on the sizes in appworkshop_730.acf
        private void PrintMapListSize(CCSPlayerController adminPlayer)
        {
            try
            {
                if (!File.Exists(_workshopAcfFilePath))
                {
                    return;
                }

                var workshopIds = GetMaps(_mapListFilePath).Values.Where(id => !string.IsNullOrEmpty(id)).Select(id => id!);
                var sizes = WorkshopFiles.GetInstalledSizes(File.ReadAllText(_workshopAcfFilePath));
                var (totalBytes, missing) = WorkshopFiles.GetMapListSize(workshopIds, sizes);

                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesTotalSize", WorkshopFiles.FormatSize(totalBytes, SharedLibrary.Localizer.CurrentCulture))}");
                if (missing.Count > 0)
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesSizeMissing", missing.Count, string.Join(", ", missing))}");
                }
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error calculating map list size from '{_workshopAcfFilePath}': {ex.Message}");
            }
        }

        private int RemoveStaleAcfEntries(CCSPlayerController adminPlayer)
        {
            try
            {
                var removed = WorkshopFiles.RemoveStaleAcfEntries(_workshopContentDirectory, _workshopAcfFilePath);
                if (removed.Count > 0)
                {
                    Logger?.LogInformation($"{PluginPrefix} Removed acf entries without map files: {string.Join(", ", removed)} by {adminPlayer.PlayerName}");
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("CleanMapFilesStaleAcf", removed.Count)}");
                }
                return removed.Count;
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error removing acf entries without map files from '{_workshopAcfFilePath}': {ex.Message}");
                return 0;
            }
        }

        private static string GetWorkshopMapName(string folder)
        {
            try
            {
                var vpk = Directory.GetFiles(folder, "*.vpk", SearchOption.AllDirectories)
                    .OrderBy(f => f.Length)
                    .FirstOrDefault();
                if (vpk is not null)
                {
                    var name = Path.GetFileNameWithoutExtension(vpk);
                    return name.EndsWith("_dir", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
                }
            }
            catch
            {
                // Fall through to the unknown name.
            }
            return "?";
        }

        // ModuleDirectory is csgo\addons\counterstrikesharp\plugins\AdminMenu
        private string _workshopDirectory => Path.GetFullPath(Path.Combine(ModuleDirectory, "..", "..", "..", "..", "workshop"));
        private string _workshopContentDirectory => Path.Combine(_workshopDirectory, "content", "730");
        private string _workshopAcfFilePath => Path.Combine(_workshopDirectory, "appworkshop_730.acf");

        private void ShowDeleteMapMenu(CCSPlayerController adminPlayer)
        {
            var maps = GetMaps(_mapListFilePath);
            if (maps.Count == 0)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("DeleteMapNoMaps")}");
                return;
            }

            var deleteMenu = new CenterHtmlMenu(Msg.Get("DeleteMapTitle"), this);
            foreach (var map in maps)
            {
                var label = map.Value is null ? map.Key : $"{map.Key} ({map.Value})";
                deleteMenu.AddMenuOption(label, (controller, _) => ShowDeleteMapConfirmMenu(controller, map.Key, map.Value));
            }
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, deleteMenu);
        }

        private void ShowDeleteMapConfirmMenu(CCSPlayerController adminPlayer, string mapName, string? workshopId)
        {
            var confirmMenu = new CenterHtmlMenu(Msg.Get("DeleteMapConfirm", mapName), this);
            confirmMenu.AddMenuOption(Msg.Get("Yes"), (controller, _) =>
            {
                MenuManager.GetActiveMenu(controller)?.Close();
                DeleteMap(controller, mapName, workshopId);
            });
            confirmMenu.AddMenuOption(Msg.Get("No"), (controller, _) => MenuManager.GetActiveMenu(controller)?.Close());
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, confirmMenu);
        }

        private void DeleteMap(CCSPlayerController adminPlayer, string mapName, string? workshopId)
        {
            if (string.Equals(Server.MapName?.Trim(), mapName, StringComparison.OrdinalIgnoreCase))
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("DeleteMapIsCurrent", mapName)}");
                return;
            }

            try
            {
                if (!string.IsNullOrEmpty(workshopId) && workshopId.All(char.IsDigit))
                {
                    // The acf entry is removed first, so a failed folder deletion cannot leave an entry without files
                    if (!WorkshopFiles.DeleteWorkshopMap(_workshopContentDirectory, _workshopAcfFilePath, workshopId))
                    {
                        Logger?.LogWarning($"{PluginPrefix} Workshop folder not found for map {mapName}: {Path.Combine(_workshopContentDirectory, workshopId)}");
                    }
                }

                RemoveMapFromList(mapName);

                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("DeleteMapSuccess", mapName)}");
                Logger?.LogInformation($"{PluginPrefix} Map deleted: {mapName} ({workshopId ?? "no workshop id"}) by {adminPlayer.PlayerName}");
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error deleting map '{mapName}': {ex.Message}");
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("DeleteMapError", ex.Message)}");
            }
        }

        private void RemoveMapFromList(string mapName)
        {
            if (!File.Exists(_mapListFilePath))
            {
                return;
            }

            var lines = File.ReadAllLines(_mapListFilePath)
                .Where(line => line.StartsWith(@"//") ||
                               !line.Split(':')[0].Trim().Equals(mapName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            File.WriteAllLines(_mapListFilePath, lines);
        }

        private void StartAddMap(CCSPlayerController adminPlayer)
        {
            if (adminPlayer?.AuthorizedSteamID == null)
            {
                adminPlayer?.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapStartError")}");
                return;
            }

            var adminSteam2 = adminPlayer.AuthorizedSteamID.SteamId2;
            lock (_pendingAddMapLock)
            {
                _pendingAddMap[adminSteam2] = new PendingAddMapEntry
                {
                    Expiration = Utils.GetServerTime().AddSeconds(AddMapTimeoutSeconds)
                };
            }

            MenuManager.GetActiveMenu(adminPlayer)?.Close();
            adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapNamePrompt", AddMapTimeoutSeconds)}");
        }

        private bool TryHandleAddMapInput(CCSPlayerController adminPlayer, string input)
        {
            var adminSteam2 = adminPlayer?.AuthorizedSteamID?.SteamId2;
            if (adminPlayer is null || adminSteam2 is null)
            {
                return false;
            }

            PendingAddMapEntry? pending;
            lock (_pendingAddMapLock)
            {
                if (!_pendingAddMap.TryGetValue(adminSteam2, out pending))
                {
                    return false;
                }

                if (pending.Expiration < Utils.GetServerTime())
                {
                    _pendingAddMap.Remove(adminSteam2);
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapExpired")}");
                    return false;
                }
            }

            input = input.Trim();

            if (input.Equals("!cancel", StringComparison.OrdinalIgnoreCase))
            {
                lock (_pendingAddMapLock)
                {
                    _pendingAddMap.Remove(adminSteam2);
                }
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapCancelled")}");
                return true;
            }

            if (string.IsNullOrWhiteSpace(input) || input.StartsWith('!'))
            {
                return false;
            }

            if (pending.MapName is null)
            {
                if (input.Contains(':') || input.Any(char.IsWhiteSpace))
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapInvalidName")}");
                    return true;
                }

                if (GetMaps(_mapListFilePath).Keys.Any(k => k.Equals(input, StringComparison.OrdinalIgnoreCase)))
                {
                    lock (_pendingAddMapLock)
                    {
                        _pendingAddMap.Remove(adminSteam2);
                    }
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapAlreadyExists", input)}");
                    return true;
                }

                lock (_pendingAddMapLock)
                {
                    pending.MapName = input;
                    pending.Expiration = Utils.GetServerTime().AddSeconds(AddMapTimeoutSeconds);
                }
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapIdPrompt", input, AddMapTimeoutSeconds)}");
                return true;
            }

            string? workshopId = null;
            if (input != "-")
            {
                if (!input.All(char.IsDigit))
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapInvalidId")}");
                    return true;
                }
                workshopId = input;
            }

            lock (_pendingAddMapLock)
            {
                _pendingAddMap.Remove(adminSteam2);
            }

            AddMapToList(adminPlayer, pending.MapName, workshopId);
            return true;
        }

        private void AddMapToList(CCSPlayerController adminPlayer, string mapName, string? workshopId)
        {
            try
            {
                var line = workshopId is null ? mapName : $"{mapName}:{workshopId}";
                // Only the map list is written; the server adds the acf entry itself after downloading the map
                WorkshopFiles.AppendMapToList(_mapListFilePath, mapName, workshopId);

                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapSuccess", line)}");
                Logger?.LogInformation($"{PluginPrefix} Map added to map list: {line} by {adminPlayer.PlayerName}");
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error adding map '{mapName}' to map list: {ex.Message}");
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("AddMapError", ex.Message)}");
            }
        }

        private const int AddMapTimeoutSeconds = 60;
        private static readonly Dictionary<string, PendingAddMapEntry> _pendingAddMap = [];
        private static readonly object _pendingAddMapLock = new();

        private class PendingAddMapEntry
        {
            public string? MapName { get; set; }
            public DateTime Expiration { get; set; }
        }
    }
}
