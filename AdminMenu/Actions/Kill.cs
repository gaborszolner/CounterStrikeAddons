using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;

namespace AdminMenu
{
    public partial class AdminMenu : BasePlugin
    {
        private void KillAction(CCSPlayerController adminPlayer, string filter = "")
        {
            ShowPlayerListMenu(adminPlayer, true, true, (CCSPlayerController targetPlayer) =>
            {
                SharedLibrary.ChatHelper.PrintToChatAll($"{PluginPrefix} {Msg.Get("PlayerKilled", targetPlayer.PlayerName, adminPlayer.PlayerName)}");
                targetPlayer.CommitSuicide(true, true);
                MenuManager.GetActiveMenu(adminPlayer)?.Close();
            }, filter, Msg.Get("MenuKill"), AdminLevels.Kill);
        }
    }
}
