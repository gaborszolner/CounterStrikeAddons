global using Msg = SharedLibrary.Msg<global::AdminMenu.AdminMenu>;

﻿using AdminMenu.Entries;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using Microsoft.Extensions.Logging;
using SharedLibrary;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        public override string ModuleName => "AdminMenu";
        public override string ModuleVersion => "2.1";
        public override string ModuleAuthor => "Sinistral";
        public override string ModuleDescription => "AdminMenu";

        public readonly string PluginPrefix = $"[Admin]";

        private static string _adminsFilePath = string.Empty;
        private static string _bannedFilePath = string.Empty;
        private static string _weaponRestrictFilePath = string.Empty;
        private string _statDirectory => Path.Combine(ModuleDirectory, "..", "GameStatistic");
        private string _playerStatFileFullPath => Path.Combine(_statDirectory, StatisticHelper.PlayerStatFileName);
        private static string _mapListFilePath = string.Empty;
        private static bool _isWarmup = false;
        private const float WelcomeMessageDelaySeconds = 3.0f;

        // The warmup events are not fired before the first player joins after a server start,
        // so the game rules are the source of truth whenever they are available.
        private static bool IsWarmup =>
            Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault()?.GameRules?.WarmupPeriod
            ?? _isWarmup;
        private static Dictionary<string, WeaponRestrictEntry>? _weaponRestrictEntry;
        private static Dictionary<string, AdminEntry>? _adminEntry;
        private static Dictionary<string, BannedEntry>? _bannedEntry;
        private static AdminMenuConfig _config = new();
        private static readonly DeathMuteTracker _deathMuteTracker = new();
        private static Dictionary<string, PendingRenameEntry>? _pendingRename = [];
        private static readonly object _pendingRenameLock = new();
        private static readonly object _dictionaryLock = new();

        // Vote system tracking
        private static VoteState? _activeVote = null;
        private static Dictionary<string, int> _voteVoters = []; // SteamID2 -> OptionIndex
        private static Dictionary<string, long> _voteCooldown = []; // SteamID2 -> CooldownEndTime (ticks)
        private static readonly object _voteLock = new();

        public override void Load(bool hotReload)
        {
            RegisterEventHandler<EventPlayerConnectFull>(OnPlayerConnectFull);
            RegisterEventHandler<EventPlayerDeath>(OnPlayerDeath);
            RegisterEventHandler<EventPlayerSpawned>(OnPlayerSpawned);
            RegisterEventHandler<EventPlayerChat>(OnPlayerChat);
            RegisterEventHandler<EventRoundAnnounceWarmup>(OnRoundAnnounceWarmup);
            RegisterEventHandler<EventWarmupEnd>(OnWarmupEnd);
            RegisterEventHandler<EventItemPickup>(OnItemPickup);
            RegisterEventHandler<EventItemEquip>(OnItemEquip);
            AddCommandListener("!admin", (player, args) => { ShowMainMenu(player); return HookResult.Continue; });


            Utils.LogPrefix = PluginPrefix;
            _adminsFilePath = Path.Combine(ModuleDirectory, "..", "..", "configs", "admins.json");
            _bannedFilePath = Path.Combine(ModuleDirectory, "..", "..", "configs", "banned.json");
            _weaponRestrictFilePath = Path.Combine(ModuleDirectory, "..", "..", "configs", "weaponRestrict.json");
            _mapListFilePath = Path.Combine(ModuleDirectory, "..", "RockTheVote", "maplist.txt");
            _config = ConfigLoader.Load<AdminMenuConfig>(ModuleDirectory, "AdminMenuConfig.json");
            SharedLibrary.Localizer.Initialize(_config.Language);
            Msg.Preload();

            _adminEntry = Utils.LoadDataFromFile<AdminEntry>(_adminsFilePath);
            _bannedEntry = LoadBannedEntries();
            _weaponRestrictEntry = Utils.LoadDataFromFile<WeaponRestrictEntry>(_weaponRestrictFilePath);
        }

        private HookResult OnPlayerSpawned(EventPlayerSpawned @event, GameEventInfo info)
        {
            var targetPlayer = @event.Userid;

            if (targetPlayer is not null && !targetPlayer.IsBot && targetPlayer.IsValid)
            {
                if (!_config.AllowSameName &&
                    PlayerHelper.GetAllPlayers().Any(p =>
                        p.PlayerName == targetPlayer.PlayerName &&
                        p.SteamID != targetPlayer.SteamID))
                {
                    AddCounterToPlayerName(targetPlayer);
                }
            }

            return HookResult.Continue;
        }

        private HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
        {
            var targetPlayer = @event.Userid;

            if (_config.MuteAfterDeathInSecounds > 0 && !IsWarmup && targetPlayer is not null && targetPlayer.IsValid && !targetPlayer.IsBot)
            {
                var steamId = targetPlayer.SteamID;
                var token = _deathMuteTracker.Begin(steamId, (targetPlayer.VoiceFlags & VoiceFlags.Muted) != 0);
                targetPlayer.VoiceFlags |= VoiceFlags.Muted;
                AddTimer(_config.MuteAfterDeathInSecounds, () =>
                {
                    try
                    {
                        if (!_deathMuteTracker.TryComplete(steamId, token))
                            return;

                        if (targetPlayer.IsValid)
                        {
                            targetPlayer.VoiceFlags = RestoreMuteFlag(targetPlayer.VoiceFlags, token.WasMutedBeforeDeath);
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger?.LogError($"{PluginPrefix} Error unmuting player after death: {ex.Message}");
                    }
                });
            }

            return HookResult.Continue;
        }

        private static VoiceFlags RestoreMuteFlag(VoiceFlags currentFlags, bool shouldBeMuted)
        {
            return shouldBeMuted
                ? currentFlags | VoiceFlags.Muted
                : currentFlags & ~VoiceFlags.Muted;
        }

        private HookResult OnWarmupEnd(EventWarmupEnd @event, GameEventInfo info)
        {
            _isWarmup = false;

            var storedStats =
                StatisticHelper.LoadMonthsStats(_statDirectory, _config.DateRangeForStatisticsInMonth)
                ?? [];

            double ctSumScore = Math.Round(StatisticHelper.GetSumScores(storedStats, PlayerHelper.GetAllCounterTerrorist()), 1);
            double tSumScore = Math.Round(StatisticHelper.GetSumScores(storedStats, PlayerHelper.GetAllTerrorist()), 1);

            if (ctSumScore == 0 || tSumScore == 0)
            {
                return HookResult.Continue;
            }

            var currentDifferentPercentage = StatisticHelper.GetPercentageDifference(ctSumScore, tSumScore);

            if (PlayerHelper.GetAllNonSpecPlayers().Count() >= _config.MinimumPlayerCountToStatistic &&
                _config.AutoTeamShuffleOnRoundStart &&
                _config.AutoTeamShuffleMinDifferentPercentage <= currentDifferentPercentage)
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {ChatColors.Yellow}{Msg.Get("AutoShuffleCurrentDiff")} {ChatColors.Red}{currentDifferentPercentage:F2}%{ChatColors.Yellow}, {Msg.Get("AutoShuffleActivated")}");
                TeamShuffleAction(null, null);
                StatisticHelper.PrintTeamStat(StatisticHelper.LoadMonthsStats(_statDirectory, _config.DateRangeForStatisticsInMonth));
            }

            return HookResult.Continue;
        }

        private HookResult OnRoundAnnounceWarmup(EventRoundAnnounceWarmup @event, GameEventInfo info)
        {
            _isWarmup = true;
            lock (_dictionaryLock)
            {
                _config = ConfigLoader.Load<AdminMenuConfig>(ModuleDirectory, "AdminMenuConfig.json");
            }
            SharedLibrary.Localizer.Initialize(_config.Language);
            Msg.Preload();
            return HookResult.Continue;
        }

        private HookResult OnItemEquip(EventItemEquip @event, GameEventInfo info)
        {
            ThrowForbiddenWeapon(@event.Userid);
            return HookResult.Continue;
        }

        private HookResult OnItemPickup(EventItemPickup @event, GameEventInfo info)
        {
            ThrowForbiddenWeapon(@event.Userid);
            return HookResult.Continue;
        }

        private HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo info)
        {
            var player = @event.Userid;

            if (player is null || player.IsBot)
            {
                return HookResult.Continue;
            }

            CheckPlayerSteamId(player, 0);

            if (IsBanned(player, out string oldName))
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("PlayerBannedFromServer", player.PlayerName, oldName)}");
                player.Disconnect(NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKBANADDED);
            }
            else
            {
                AddTimer(WelcomeMessageDelaySeconds, () => SendWelcomeMessage(player));
            }

            return HookResult.Continue;
        }

        private void SendWelcomeMessage(CCSPlayerController player)
        {
            if (!player.IsValid || IsWarmup)
            {
                return;
            }

            string welcomeMessage = $"{PluginPrefix} {string.Format(_config.WelcomeMessage, player.PlayerName)}";
            var adminLevel = GetAdminLevel(player);
            if (adminLevel > 1)
            {
                welcomeMessage += $" {Msg.Get("JoinSuffixAdmin")}";
            }
            else
            {
                welcomeMessage += $" {Msg.Get("JoinSuffixNotAdmin")}";
            }

            Logger?.LogInformation($"{PluginPrefix} Player connect: {player.PlayerName} - SteamID2: {player.AuthorizedSteamID?.SteamId2} - AdminLevel: {adminLevel}");
            SharedLibrary.ChatHelper.PrintToChatAll(welcomeMessage);
            player.PrintToChat($"{PluginPrefix} {Msg.Get("TypeHelpHint")}");
        }

        private void CheckPlayerSteamId(CCSPlayerController player, int attempts)
        {
            if (player == null || !player.IsValid)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(player.AuthorizedSteamID?.SteamId2))
            {
                return;
            }

            if (attempts >= 5)
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("PlayerNoSteam", player.PlayerName)}");
                player.Disconnect(NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKED_NOSTEAMLOGIN);
                return;
            }

            AddTimer(1.0f, () => CheckPlayerSteamId(player, attempts + 1));
        }

        public HookResult OnPlayerChat(EventPlayerChat @event, GameEventInfo info)
        {
            var player = Utilities.GetPlayerFromUserid(@event.Userid);

            if (player?.AuthorizedSteamID is not null &&
                _pendingRename is not null &&
                _pendingRename.Count != 0 &&
                _pendingRename.ContainsKey(player.AuthorizedSteamID.SteamId2))
            {
                RenamePlayer(player, @event.Text.Trim(), _pendingRename[player.AuthorizedSteamID.SteamId2]);
                return HookResult.Handled;
            }

            if (player is not null && @event?.Text is not null && TryHandleAddMapInput(player, @event.Text))
            {
                return HookResult.Handled;
            }

            if (player is not null && player.IsValid && @event?.Text is not null && TryHandleServerCommandInput(player, @event.Text))
            {
                return HookResult.Handled;
            }

            if (player is not null && player.IsValid && @event?.Text is not null && TryHandlePlayerCommand(player, @event.Text))
            {
                return HookResult.Continue;
            }

            if (@event?.Text.Trim().ToLower() is "!admin")
            {
                ShowMainMenu(player);
            }
            else if (@event?.Text.Trim().ToLower() is "!admins")
            {
                ShowAdmins();
            }
            else if (@event?.Text.Trim().ToLower() is "!mysteamid")
            {
                player?.PrintToChat(Msg.Get("SteamIdDisplay", player?.AuthorizedSteamID?.SteamId2 ?? string.Empty, player?.SteamID.ToString() ?? string.Empty));
            }
            else if (@event?.Text.Trim().ToLower() is "!thetime")
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{Utils.GetServerTime()}");
            }
            else if (@event?.Text.Trim().ToLower() is "!weapons")
            {
                string mapName = Server.MapName.Trim() ?? string.Empty;
                string weaponList = GetRestrictedWeapons(mapName);
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("RestrictedWeaponsOnMap", mapName, weaponList.Replace("weapon_", ""))}");
            }
            else if (@event?.Text.Trim().ToLower() is "!status")
            {
                LogStatuses(player);
            }
            else if (@event?.Text.Trim().StartsWith("!vote", StringComparison.CurrentCultureIgnoreCase) == true)
            {
                string input = @event.Text.Trim();
                string voteContent = input.Length > 5 ? input.Substring(5).Trim() : "";
                StartVote(player, voteContent);
                return HookResult.Handled;
            }
            else if (@event?.Text.Trim().ToLower() is "!currentmap")
            {
                player?.PrintToChat(Server.MapName.Trim() ?? string.Empty);
            }
            else if (@event?.Text.Trim().ToLower() is "!reload")
            {
                ReloadConfigs(player);
            }
            else if (@event?.Text.Trim().ToLower() is "!help")
            {
                if (GetAdminLevel(player) > 2)
                {
                    player?.PrintToChat($"{PluginPrefix} {Msg.Get("HelpCommandsAdmin")}");
                }
                else
                {
                    player?.PrintToChat($"{PluginPrefix} {Msg.Get("HelpCommandsPlayer")}");
                }
            }
            return HookResult.Continue;
        }

        private static void AddCounterToPlayerName(CCSPlayerController player)
        {
            int counter = 1;
            string newPlayerName = player.PlayerName;

            while (PlayerHelper.GetAllPlayers().Any(p => p.PlayerName == newPlayerName + '(' + counter + ')'))
            {
                counter++;
            }
            player.PlayerName = newPlayerName + '(' + counter + ')';

        }

        private static int GetAdminLevel(CCSPlayerController player)
        {
            if (player is null || player.AuthorizedSteamID is null)
            {
                return 0;
            }

            string steamId = player.AuthorizedSteamID.SteamId2;

            if (_adminEntry is null || !_adminEntry.ContainsKey(steamId))
            {
                return 0;
            }
            else
            {
                var entry = _adminEntry[steamId];
                if (entry.Identity != steamId)
                {
                    entry.Identity = steamId;
                    Utils.WriteToFile(_adminEntry, _adminsFilePath);
                }
                return entry.Level;
            }
        }

        private bool IsBanned(CCSPlayerController? player, out string oldName)
        {
            oldName = string.Empty;
            if (player is null || player.AuthorizedSteamID is null)
            {
                return false;
            }

            try
            {
                string steamId = player.AuthorizedSteamID.SteamId2;

                BannedEntry? possibleBanned = null;

                if (_bannedEntry is not null && _bannedEntry.ContainsKey(steamId))
                {
                    possibleBanned = _bannedEntry[steamId];
                    if (possibleBanned.Expiration < Utils.GetServerTime())
                    {
                        _bannedEntry.Remove(steamId);
                        Utils.WriteToFile(_bannedEntry, _bannedFilePath);
                        return false;
                    }
                    else
                    {
                        oldName = possibleBanned.Name;
                        return true;
                    }
                }
                else
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error reading {_bannedFilePath} file: {ex.Message}");
                return false;
            }
        }

        private void ReloadConfigs(CCSPlayerController player)
        {
            if (GetAdminLevel(player) > 2)
            {
                lock (_dictionaryLock)
                {
                    _weaponRestrictEntry = Utils.LoadDataFromFile<WeaponRestrictEntry>(_weaponRestrictFilePath);
                    _adminEntry = Utils.LoadDataFromFile<AdminEntry>(_adminsFilePath);
                    _bannedEntry = LoadBannedEntries();
                    _config = ConfigLoader.Load<AdminMenuConfig>(ModuleDirectory, "AdminMenuConfig.json");
                }
                player.PrintToChat($"{PluginPrefix} {Msg.Get("ConfigsReloaded")}");
            }
        }

        private void LogStatuses(CCSPlayerController player)
        {
            int adminLevel = GetAdminLevel(player);

            if (adminLevel > 2)
            {
                foreach (var statusPlayer in PlayerHelper.GetAllPlayers())
                {
                    string status = $"{PluginPrefix} Player: {statusPlayer.PlayerName} - {statusPlayer.AuthorizedSteamID?.SteamId2}";
                    Server.PrintToConsole(status);
                    Logger?.LogInformation(status);
                }
            }
        }

        private static void ShowAdmins()
        {
            string adminList = Msg.Get("AdminsOnlinePrefix");
            int adminCount = 0;
            foreach (var adminPlayer in PlayerHelper.GetAllPlayers().Where(p => GetAdminLevel(p) > 1))
            {
                adminCount++;
                adminList += $"{adminPlayer.PlayerName}, ";
            }
            adminList = adminList.TrimEnd(' ', ',');

            if (adminCount > 0)
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{adminCount} {adminList}");
            }
        }

        private void ShowMainMenu(CCSPlayerController? adminPlayer)
        {
            if (adminPlayer is null)
            {
                return;
            }

            int adminLevel = GetAdminLevel(adminPlayer);

            if (adminLevel == 0)
            {
                adminPlayer.PrintToChat(Msg.Get("NotAdminError"));
                return;
            }

            var levels = AdminLevels;
            bool mapListExists = File.Exists(_mapListFilePath);

            var mainMenu = new CenterHtmlMenu(Msg.Get("MainMenuTitle"), this);
            if (adminLevel >= levels.Ban)
                mainMenu.AddMenuOption(Msg.Get("MenuBan"), (player, _) => BanAction(player));
            if (adminLevel >= levels.UnBan)
                mainMenu.AddMenuOption(Msg.Get("MenuUnban"), (player, _) => UnbanAction(player));
            if (adminLevel >= levels.Kick)
                mainMenu.AddMenuOption(Msg.Get("MenuKick"), (player, _) => KickAction(player));
            if (adminLevel >= levels.Kill)
                mainMenu.AddMenuOption(Msg.Get("MenuKill"), (player, _) => KillAction(player));
            if (adminLevel >= levels.Slap)
                mainMenu.AddMenuOption(Msg.Get("MenuSlap"), (player, _) => SlapAction(player));
            if (adminLevel >= levels.DropWeapon)
                mainMenu.AddMenuOption(Msg.Get("MenuDropWeapon"), (player, _) => DropWeaponAction(player));
            if (adminLevel >= levels.SetTeam)
                mainMenu.AddMenuOption(Msg.Get("MenuSetTeam"), (player, _) => SetTeamAction(player));
            if (adminLevel >= levels.Rename)
                mainMenu.AddMenuOption(Msg.Get("MenuRename"), (player, _) => RenameAction(player));
            if (adminLevel >= levels.Mute)
                mainMenu.AddMenuOption(Msg.Get("MenuMute"), (player, _) => MuteAction(player));
            if (adminLevel >= levels.UnMute)
                mainMenu.AddMenuOption(Msg.Get("MenuUnMute"), (player, _) => UnMuteAction(player));
            if (adminLevel >= levels.ChangeMap && mapListExists)
                mainMenu.AddMenuOption(Msg.Get("MenuChangeMap"), ChangeMapAction);
            if (adminLevel >= levels.WeaponRestrict)
                mainMenu.AddMenuOption(Msg.Get("MenuWeaponRestrict"), WeaponRestrictAction);
            if (adminLevel >= levels.Respawn)
                mainMenu.AddMenuOption(Msg.Get("MenuRespawn"), (player, _) => RespawnAction(player));
            if (adminLevel >= levels.SetAdmin)
                mainMenu.AddMenuOption(Msg.Get("MenuSetAdmin"), (player, _) => SetAdminAction(player));
            if (CanUseServerCommands(adminLevel))
                mainMenu.AddMenuOption(Msg.Get("MenuServerCommands"), ServerCommandsAction);
            if (adminLevel >= levels.TeamShuffle && File.Exists(_playerStatFileFullPath))
                mainMenu.AddMenuOption(Msg.Get("MenuTeamShuffle"), TeamShuffleAction);
            if (adminLevel >= levels.MapHandler && mapListExists)
                mainMenu.AddMenuOption(Msg.Get("MenuMapHandler"), MapHandlerAction);
            if (adminLevel >= levels.BotHandler)
                mainMenu.AddMenuOption(Msg.Get("MenuBotHandle"), BotHandlerAction);

            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, mainMenu);
        }

        private static AdminLevelsConfig AdminLevels => _config.AdminLevels ?? DefaultAdminLevels;
        private static readonly AdminLevelsConfig DefaultAdminLevels = new();

        private static readonly Dictionary<string, (Func<AdminLevelsConfig, int> Level, Action<AdminMenu, CCSPlayerController, string> Action)> PlayerCommands =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["!ban"] = (l => l.Ban, (plugin, player, filter) => plugin.BanAction(player, filter)),
                ["!unban"] = (l => l.UnBan, (plugin, player, filter) => plugin.UnbanAction(player, filter)),
                ["!kick"] = (l => l.Kick, (plugin, player, filter) => plugin.KickAction(player, filter)),
                ["!kill"] = (l => l.Kill, (plugin, player, filter) => plugin.KillAction(player, filter)),
                ["!slap"] = (l => l.Slap, (plugin, player, filter) => plugin.SlapAction(player, filter)),
                ["!dropweapon"] = (l => l.DropWeapon, (plugin, player, filter) => plugin.DropWeaponAction(player, filter)),
                ["!setteam"] = (l => l.SetTeam, (plugin, player, filter) => plugin.SetTeamAction(player, filter)),
                ["!rename"] = (l => l.Rename, (plugin, player, filter) => plugin.RenameAction(player, filter)),
                ["!mute"] = (l => l.Mute, (plugin, player, filter) => plugin.MuteAction(player, filter)),
                ["!unmute"] = (l => l.UnMute, (plugin, player, filter) => plugin.UnMuteAction(player, filter)),
                ["!respawn"] = (l => l.Respawn, (plugin, player, filter) => plugin.RespawnAction(player, filter)),
                ["!setadmin"] = (l => l.SetAdmin, (plugin, player, filter) => plugin.SetAdminAction(player, filter))
            };

        internal static bool TryParsePlayerCommand(string text, out string command, out string filter, out int minimumLevel)
            => TryParsePlayerCommand(text, AdminLevels, out command, out filter, out minimumLevel);

        internal static bool TryParsePlayerCommand(string text, AdminLevelsConfig levels, out string command, out string filter, out int minimumLevel)
        {
            var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            command = parts.Length > 0 ? parts[0].ToLowerInvariant() : string.Empty;
            filter = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            bool isCommand = PlayerCommands.TryGetValue(command, out var entry);
            minimumLevel = isCommand ? entry.Level(levels) : 0;
            return isCommand;
        }

        private bool TryHandlePlayerCommand(CCSPlayerController adminPlayer, string text)
        {
            if (!TryParsePlayerCommand(text, out var command, out var filter, out var minimumLevel))
                return false;

            if (GetAdminLevel(adminPlayer) < minimumLevel)
            {
                adminPlayer.PrintToChat(Msg.Get("NotAdminError"));
                return true;
            }

            PlayerCommands[command].Action(this, adminPlayer, filter);
            return true;
        }

        internal static IEnumerable<T> FilterPlayers<T>(IEnumerable<T> players, Func<T, string> getName, string filter)
        {
            return players.Where(player => getName(player).Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        private void ShowPlayerListMenu(CCSPlayerController adminPlayer, bool showOnlyAlive, bool showBots,
            Action<CCSPlayerController> playerAction, string filter, string actionName, int minimumLevel)
        {
            int adminPlayerLevel = GetAdminLevel(adminPlayer);

            var eligiblePlayers = Utilities
                .GetPlayers()
                .Where(p => p.IsValid)
                .Where(p => showBots || !p.IsBot)
                .Where(p => !showOnlyAlive || p.PawnIsAlive == true)
                .Where(p => adminPlayerLevel >= GetAdminLevel(p));
            var players = FilterPlayers(eligiblePlayers, p => p.PlayerName, filter).ToList();

            if (!string.IsNullOrEmpty(filter) && players.Count == 0)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("PlayerNotFound", filter)}");
                return;
            }

            void SelectPlayer(CCSPlayerController target)
            {
                if (!target.IsValid)
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("TargetDisconnected")}");
                    return;
                }
                int currentAdminLevel = GetAdminLevel(adminPlayer);
                if (currentAdminLevel < minimumLevel)
                {
                    adminPlayer.PrintToChat(Msg.Get("NotAdminError"));
                    return;
                }
                if (currentAdminLevel < GetAdminLevel(target))
                {
                    adminPlayer.PrintToCenter(Msg.Get("ActionDeniedHigherAdmin", target.PlayerName));
                    return;
                }
                if (showOnlyAlive && !target.PawnIsAlive)
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("PlayerNoLongerAlive", target.PlayerName)}");
                    return;
                }
                playerAction(target);
            }

            void ConfirmPlayer(CCSPlayerController target)
            {
                if (!target.IsValid)
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("TargetDisconnected")}");
                    return;
                }
                var confirmMenu = new CenterHtmlMenu(Msg.Get("ConfirmPlayerAction", actionName, target.PlayerName), this);
                confirmMenu.AddMenuOption(Msg.Get("Yes"), (controller, _) =>
                {
                    MenuManager.GetActiveMenu(controller)?.Close();
                    SelectPlayer(target);
                });
                confirmMenu.AddMenuOption(Msg.Get("No"), (controller, _) => MenuManager.GetActiveMenu(controller)?.Close());
                MenuManager.OpenCenterHtmlMenu(this, adminPlayer, confirmMenu);
            }

            if (!string.IsNullOrEmpty(filter) && players.Count == 1)
            {
                ConfirmPlayer(players[0]);
                return;
            }

            var playerListMenu = new CenterHtmlMenu(Msg.Get("ChoosePlayer"), this);

            foreach (var player in players)
            {
                playerListMenu.AddMenuOption(player.PlayerName, (controller, option) =>
                {
                    if (!string.IsNullOrEmpty(filter))
                        ConfirmPlayer(player);
                    else
                        SelectPlayer(player);
                });
            }

            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, playerListMenu);
        }

    }
}