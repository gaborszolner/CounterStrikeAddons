global using Msg = SharedLibrary.Msg<SharedLibrary.Utils>;

using System.Resources;

namespace SharedLibrary
{
    public static class Msg<T>
    {
        private static readonly ResourceManager _rm =
            new ResourceManager($"{typeof(T).Assembly.GetName().Name}.Resources.Messages", typeof(T).Assembly);

        public static string Get(string key, params object[] args)
            => Localizer.Get(_rm, key, args);

        // Loading the satellite resources on first use can stall the server tick, so load them while the server is empty
        public static bool Preload()
        {
            _rm.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true);
            return _rm.GetResourceSet(Localizer.CurrentCulture, true, true) is not null;
        }
    }
}
