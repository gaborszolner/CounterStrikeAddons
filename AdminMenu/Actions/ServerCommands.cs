using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Menu;
using SharedLibrary;
using System.Globalization;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        internal const int MaxMoney = 65535;
        internal const float MaxRoundTimeMinutes = 60f;
        internal const int MaxBuyTimeSeconds = 3600;
        private const int ServerCommandInputTimeoutSeconds = 60;

        private enum ServerCommandInput
        {
            Money,
            RoundTime,
            BuyTime
        }

        private static readonly Dictionary<string, (ServerCommandInput Kind, DateTime Expiration)> _pendingServerCommandInput = [];
        private static readonly object _pendingServerCommandInputLock = new();

        private static bool CanUseServerCommands(int adminLevel)
        {
            var levels = AdminLevels;
            return adminLevel >= new[] { levels.SetHP, levels.SetMoney, levels.SetRoundTime, levels.SetBuyTime }.Min();
        }

        private static int GetServerCommandLevel(ServerCommandInput kind) => kind switch
        {
            ServerCommandInput.Money => AdminLevels.SetMoney,
            ServerCommandInput.RoundTime => AdminLevels.SetRoundTime,
            _ => AdminLevels.SetBuyTime
        };

        private void ServerCommandsAction(CCSPlayerController adminPlayer, ChatMenuOption option)
        {
            int adminLevel = GetAdminLevel(adminPlayer);
            var levels = AdminLevels;

            var menu = new CenterHtmlMenu(Msg.Get("MenuServerCommands"), this);
            if (adminLevel >= levels.SetHP)
                menu.AddMenuOption(Msg.Get("MenuSetHP"), SetHPAction);
            if (adminLevel >= levels.SetMoney)
                menu.AddMenuOption(Msg.Get("MenuSetMoney"), (player, _) => StartServerCommandInput(player, ServerCommandInput.Money));
            if (adminLevel >= levels.SetRoundTime)
                menu.AddMenuOption(Msg.Get("MenuSetRoundTime"), (player, _) => StartServerCommandInput(player, ServerCommandInput.RoundTime));
            if (adminLevel >= levels.SetBuyTime)
                menu.AddMenuOption(Msg.Get("MenuSetBuyTime"), (player, _) => StartServerCommandInput(player, ServerCommandInput.BuyTime));

            MenuManager.OpenCenterHtmlMenu(this, adminPlayer, menu);
        }

        private void StartServerCommandInput(CCSPlayerController adminPlayer, ServerCommandInput kind)
        {
            MenuManager.GetActiveMenu(adminPlayer)?.Close();

            var adminSteam2 = adminPlayer.AuthorizedSteamID?.SteamId2;
            if (adminSteam2 is null)
                return;

            lock (_pendingServerCommandInputLock)
            {
                _pendingServerCommandInput[adminSteam2] = (kind, Utils.GetServerTime().AddSeconds(ServerCommandInputTimeoutSeconds));
            }

            string prompt = kind switch
            {
                ServerCommandInput.Money => Msg.Get("SetMoneyPrompt", MaxMoney, ServerCommandInputTimeoutSeconds),
                ServerCommandInput.RoundTime => Msg.Get("SetRoundTimePrompt", MaxRoundTimeMinutes, ServerCommandInputTimeoutSeconds),
                _ => Msg.Get("SetBuyTimePrompt", MaxBuyTimeSeconds, ServerCommandInputTimeoutSeconds)
            };
            adminPlayer.PrintToChat($"{PluginPrefix} {prompt}");
        }

        private bool TryHandleServerCommandInput(CCSPlayerController adminPlayer, string input)
        {
            var adminSteam2 = adminPlayer.AuthorizedSteamID?.SteamId2;
            if (adminSteam2 is null)
                return false;

            ServerCommandInput kind;
            lock (_pendingServerCommandInputLock)
            {
                if (!_pendingServerCommandInput.TryGetValue(adminSteam2, out var pending))
                    return false;

                if (pending.Expiration < Utils.GetServerTime())
                {
                    _pendingServerCommandInput.Remove(adminSteam2);
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("ServerCommandInputExpired")}");
                    return false;
                }
                kind = pending.Kind;
            }

            input = input.Trim();
            if (input.Equals("!cancel", StringComparison.OrdinalIgnoreCase))
            {
                RemovePendingServerCommandInput(adminSteam2);
                adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("ServerCommandInputCancelled")}");
                return true;
            }

            if (string.IsNullOrWhiteSpace(input) || input.StartsWith('!'))
                return false;

            // The admin level may have changed since the menu was opened
            if (GetAdminLevel(adminPlayer) < GetServerCommandLevel(kind))
            {
                RemovePendingServerCommandInput(adminSteam2);
                adminPlayer.PrintToChat(Msg.Get("NotAdminError"));
                return true;
            }

            if (kind == ServerCommandInput.Money)
            {
                if (!TryParseMoney(input, out int money))
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("SetMoneyInvalid", MaxMoney)}");
                    return true;
                }
                RemovePendingServerCommandInput(adminSteam2);
                SetMoneyForAll(adminPlayer, money);
            }
            else if (kind == ServerCommandInput.RoundTime)
            {
                if (!TryParseRoundTimeMinutes(input, out float minutes))
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("SetRoundTimeInvalid", MaxRoundTimeMinutes)}");
                    return true;
                }
                RemovePendingServerCommandInput(adminSteam2);
                SetRoundTime(adminPlayer, minutes);
            }
            else
            {
                if (!TryParseBuyTimeSeconds(input, out int seconds))
                {
                    adminPlayer.PrintToChat($"{PluginPrefix} {Msg.Get("SetBuyTimeInvalid", MaxBuyTimeSeconds)}");
                    return true;
                }
                RemovePendingServerCommandInput(adminSteam2);
                SetBuyTime(adminPlayer, seconds);
            }

            return true;
        }

        private static void RemovePendingServerCommandInput(string adminSteam2)
        {
            lock (_pendingServerCommandInputLock)
            {
                _pendingServerCommandInput.Remove(adminSteam2);
            }
        }

        internal static bool TryParseMoney(string input, out int money)
            => int.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out money) && money <= MaxMoney;

        internal static bool TryParseRoundTimeMinutes(string input, out float minutes)
        {
            bool parsed = float.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out minutes);
            return parsed && minutes > 0 && minutes <= MaxRoundTimeMinutes;
        }

        internal static bool TryParseBuyTimeSeconds(string input, out int seconds)
            => int.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) && seconds > 0 && seconds <= MaxBuyTimeSeconds;

        private static void SetMoneyForAll(CCSPlayerController adminPlayer, int money)
        {
            // Without raising mp_maxmoney the game clamps the account back to the limit
            var maxMoney = ConVar<int>.Find("mp_maxmoney");
            if (maxMoney is not null && maxMoney.Value < money)
                Server.ExecuteCommand($"mp_maxmoney {money}");

            foreach (var player in PlayerHelper.GetAllPlayers())
            {
                var moneyServices = player.InGameMoneyServices;
                if (moneyServices is null)
                    continue;

                moneyServices.Account = money;
                Utilities.SetStateChanged(player, "CCSPlayerController", "m_pInGameMoneyServices");
            }

            SharedLibrary.ChatHelper.PrintToChatAll(Msg.Get("MoneySetForAll", adminPlayer.PlayerName, money));
        }

        private static void SetRoundTime(CCSPlayerController adminPlayer, float minutes)
        {
            string value = minutes.ToString(CultureInfo.InvariantCulture);
            Server.ExecuteCommand($"mp_roundtime {value}");
            Server.ExecuteCommand($"mp_roundtime_defuse {value}");
            Server.ExecuteCommand($"mp_roundtime_hostage {value}");
            SharedLibrary.ChatHelper.PrintToChatAll(Msg.Get("RoundTimeSet", adminPlayer.PlayerName, value));
        }

        private static void SetBuyTime(CCSPlayerController adminPlayer, int seconds)
        {
            Server.ExecuteCommand($"mp_buytime {seconds}");
            SharedLibrary.ChatHelper.PrintToChatAll(Msg.Get("BuyTimeSet", adminPlayer.PlayerName, seconds));
        }
    }
}
