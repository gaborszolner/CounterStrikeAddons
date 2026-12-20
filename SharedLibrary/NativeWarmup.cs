using System.Diagnostics;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API.Modules.Memory;
using Microsoft.Extensions.Logging;

namespace SharedLibrary
{
    public static class NativeWarmup
    {
        // Server.PrintToChatAll goes through VirtualFunctions, whose static initializer scans the server binary for every
        // signature at its first use. That stalls the server in the middle of the game, so it is done during plugin load.
        public static void Run(ILogger? logger, string moduleName)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                RuntimeHelpers.RunClassConstructor(typeof(VirtualFunctions).TypeHandle);
                logger?.LogInformation("[{ModuleName}] Native functions initialized in {ElapsedMs} ms", moduleName, stopwatch.ElapsedMilliseconds);
            }
            catch (TypeInitializationException ex)
            {
                logger?.LogError(ex, "[{ModuleName}] Failed to initialize native functions", moduleName);
            }
        }
    }
}
