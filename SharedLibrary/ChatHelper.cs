using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace SharedLibrary
{
    public static class ChatHelper
    {
        // Server.PrintToChatAll uses CounterStrikeSharp's VirtualFunctions, whose first use scans the server binary for
        // every signature. That stalls the server long enough for the engine to disconnect the player whose command
        // triggered it, so the message is sent to each player with the direct native PrintToChat instead.
        public static void PrintToChatAll(string message)
        {
            foreach (var player in Utilities.GetPlayers())
            {
                if (player.IsValid && !player.IsBot && player.Connected == PlayerConnectedState.Connected)
                    player.PrintToChat(message);
            }
        }
    }
}
