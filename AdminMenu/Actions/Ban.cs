using AdminMenu.Entries;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using Microsoft.Extensions.Logging;
using SharedLibrary;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        private void BanAction(CCSPlayerController adminPlayer, string filter = "")
        {
            ShowPlayerListMenu(adminPlayer, false, false, (CCSPlayerController targetPlayer) =>
            {
                ChooseBanTimePlayer(adminPlayer, targetPlayer);
            }, filter, Msg.Get("MenuBan"), AdminLevels.Ban);
        }

        private void ChooseBanTimePlayer(CCSPlayerController adminPlayer, CCSPlayerController player)
        {
            if (player == null || player.AuthorizedSteamID == null)
            {
                Logger?.LogError($"{PluginPrefix} Player or SteamID is invalid.");
                return;
            }

            var banTimeMenu = new CenterHtmlMenu(Msg.Get("BanMenuTitle"), this);
            banTimeMenu.AddMenuOption(Msg.Get("Ban1Min"), (CCSPlayerController controller, ChatMenuOption option) =>
            {
                BanPlayer(adminPlayer, player, Utils.GetServerTime().AddMinutes(1));
            });
            banTimeMenu.AddMenuOption(Msg.Get("Ban10Min"), (CCSPlayerController controller, ChatMenuOption option) =>
            {
                BanPlayer(adminPlayer, player, Utils.GetServerTime().AddMinutes(10));
            });
            banTimeMenu.AddMenuOption(Msg.Get("Ban1Day"), (CCSPlayerController controller, ChatMenuOption option) =>
            {
                BanPlayer(adminPlayer, player, Utils.GetServerTime().AddDays(1));
            });
            banTimeMenu.AddMenuOption(Msg.Get("Ban1Week"), (CCSPlayerController controller, ChatMenuOption option) =>
            {
                BanPlayer(adminPlayer, player, Utils.GetServerTime().AddDays(7));
            });
            banTimeMenu.AddMenuOption(Msg.Get("BanPermanent"), (CCSPlayerController controller, ChatMenuOption option) =>
            {
                BanPlayer(adminPlayer, player, DateTime.MaxValue);
            });

            banTimeMenu.PostSelectAction = PostSelectAction.Close;
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, banTimeMenu);
        }

        private void BanPlayer(CCSPlayerController adminPlayer, CCSPlayerController player, DateTime banTime)
        {
            try
            {
                string steamId = player.AuthorizedSteamID.SteamId2;
                var bannedList = LoadBannedEntries() ?? [];

                var newEntry = new BannedEntry
                {
                    Identity = steamId,
                    Name = player.PlayerName,
                    BannedBy = adminPlayer.PlayerName,
                    Expiration = banTime,
                    BannedAt = Utils.GetServerTime()
                };

                _bannedEntry ??= [];
                _bannedEntry[steamId] = newEntry;
                bannedList[steamId] = newEntry;
                Utils.WriteToFile(bannedList, _bannedFilePath);

                player.Disconnect(NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKBANADDED);
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("PlayerBanned", player.PlayerName, adminPlayer.PlayerName, banTime)}");
                Logger?.LogInformation($"{PluginPrefix} {player.PlayerName} has been banned by {adminPlayer.PlayerName} until {banTime}.");
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error banning player: {ex.Message}");
            }
        }

        private Dictionary<string, BannedEntry>? LoadBannedEntries()
        {
            var bans = Utils.LoadDataFromFile<BannedEntry>(_bannedFilePath);
            if (BanList.FillMissingBannedAt(bans, Utils.GetServerTime()))
                Utils.WriteToFile(bans, _bannedFilePath);
            return bans;
        }

        private void UnbanAction(CCSPlayerController adminPlayer, string filter = "")
        {
            var recentBans = BanList.GetRecentBans(LoadBannedEntries(), Utils.GetServerTime());
            if (recentBans.Count == 0)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("NoRecentBans", BanList.UnbanMonthRange)}");
                return;
            }

            recentBans = BanList.FilterBans(recentBans, filter);
            if (recentBans.Count == 0)
            {
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("PlayerNotFound", filter)}");
                return;
            }

            var unbanMenu = new CenterHtmlMenu(Msg.Get("MenuUnban"), this);
            foreach (var ban in recentBans)
            {
                string steamId = ban.Key;
                string name = string.IsNullOrWhiteSpace(ban.Value.Name) ? steamId : ban.Value.Name;
                unbanMenu.AddMenuOption($"{name} ({ban.Value.BannedAt:yyyy-MM-dd})", (CCSPlayerController controller, ChatMenuOption option) =>
                {
                    UnbanPlayer(adminPlayer, steamId, name);
                });
            }

            unbanMenu.PostSelectAction = PostSelectAction.Close;
            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, unbanMenu);
        }

        private void UnbanPlayer(CCSPlayerController adminPlayer, string steamId, string name)
        {
            try
            {
                lock (_dictionaryLock)
                {
                    var bannedList = LoadBannedEntries() ?? [];
                    if (!bannedList.Remove(steamId))
                    {
                        adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("BanNotFound", name)}");
                        _bannedEntry = bannedList;
                        return;
                    }

                    Utils.WriteToFile(bannedList, _bannedFilePath);
                    _bannedEntry = LoadBannedEntries();
                }

                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("PlayerUnbanned", name, adminPlayer.PlayerName)}");
                Logger?.LogInformation($"{PluginPrefix} {name} ({steamId}) has been unbanned by {adminPlayer.PlayerName}.");
            }
            catch (Exception ex)
            {
                Logger?.LogError($"{PluginPrefix} Error unbanning player: {ex.Message}");
            }
        }
    }
}