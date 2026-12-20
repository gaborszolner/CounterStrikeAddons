using System.Text.Json.Serialization;

namespace AdminMenu.Entries
{
    public class BannedEntry : Entry
    {
        [JsonPropertyName("bannedby")]
        public string BannedBy { get; set; } = string.Empty;

        [JsonPropertyName("expiration")]
        public DateTime Expiration { get; set; } = DateTime.MaxValue;

        [JsonPropertyName("bannedat")]
        public DateTime? BannedAt { get; set; }
    }

    public static class BanList
    {
        public const int UnbanMonthRange = 3;

        // Entries created before bannedat existed get the given time, returns true if any entry changed
        public static bool FillMissingBannedAt(Dictionary<string, BannedEntry>? bans, DateTime now)
        {
            bool changed = false;
            foreach (var ban in bans?.Values ?? Enumerable.Empty<BannedEntry>())
            {
                if (ban.BannedAt is null)
                {
                    ban.BannedAt = now;
                    changed = true;
                }
            }
            return changed;
        }

        public static List<KeyValuePair<string, BannedEntry>> GetRecentBans(Dictionary<string, BannedEntry>? bans, DateTime now)
        {
            var since = now.AddMonths(-UnbanMonthRange);
            return (bans ?? [])
                .Where(ban => ban.Value.BannedAt >= since)
                .OrderByDescending(ban => ban.Value.BannedAt)
                .ToList();
        }

        // Matches the stored name or SteamID, ignoring case
        public static List<KeyValuePair<string, BannedEntry>> FilterBans(List<KeyValuePair<string, BannedEntry>> bans, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return bans;

            return bans
                .Where(ban => ban.Value.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    || ban.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }
}