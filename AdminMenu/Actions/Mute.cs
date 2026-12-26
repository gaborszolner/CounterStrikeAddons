using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using Microsoft.Extensions.Logging;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        private void MuteAction(CCSPlayerController adminPlayer, string filter = "")
        {
            ShowPlayerListMenu(adminPlayer, false, false, (CCSPlayerController targetPlayer) =>
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{Msg.Get("PlayerMuted", targetPlayer.PlayerName, adminPlayer.PlayerName)}");
                targetPlayer.VoiceFlags = targetPlayer.VoiceFlags |= VoiceFlags.Muted;
                MenuManager.GetActiveMenu(adminPlayer)?.Close();
                Logger?.LogInformation($"{PluginPrefix} {targetPlayer.PlayerName} has been muted by {adminPlayer.PlayerName}.");
            }, filter, Msg.Get("MenuMute"), AdminLevels.Mute);
        }
    }
}
