using System.Text.Json;

namespace RockTheVote
{
    // Persisted between plugin reloads and server restarts
    public class RtvState
    {
        public List<string> RecentMaps { get; set; } = [];

        public static RtvState Load(string path)
        {
            if (!File.Exists(path))
                return new RtvState();

            var state = JsonSerializer.Deserialize<RtvState>(File.ReadAllText(path)) ?? new RtvState();
            state.RecentMaps ??= [];
            return state;
        }

        public void Save(string path)
            => File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
