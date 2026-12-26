namespace AdminMenu
{
    // File operations for workshop maps. The server crashes if appworkshop_730.acf lists a workshop item whose files are
    // missing, so the acf entry must always be removed before (or together with) the map folder.
    public static class WorkshopFiles
    {
        public static void AppendMapToList(string mapListFilePath, string mapName, string? workshopId)
        {
            var line = workshopId is null ? mapName : $"{mapName}:{workshopId}";

            var directory = Path.GetDirectoryName(mapListFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var prefix = string.Empty;
            if (File.Exists(mapListFilePath))
            {
                var existing = File.ReadAllText(mapListFilePath);
                if (existing.Length > 0 && !existing.EndsWith('\n'))
                {
                    prefix = Environment.NewLine;
                }
            }

            File.AppendAllText(mapListFilePath, prefix + line + Environment.NewLine);
        }

        // Returns false if the workshop folder did not exist.
        public static bool DeleteWorkshopMap(string contentDirectory, string acfFilePath, string workshopId)
        {
            RemoveItemsFromAcf(acfFilePath, [workshopId]);

            var mapFolder = Path.Combine(contentDirectory, workshopId);
            if (!Directory.Exists(mapFolder))
            {
                return false;
            }

            Directory.Delete(mapFolder, true);
            return true;
        }

        // Removes the acf entries of workshop items that have no folder anymore. Returns the removed ids.
        public static List<string> RemoveStaleAcfEntries(string contentDirectory, string acfFilePath)
        {
            if (!File.Exists(acfFilePath))
            {
                return [];
            }

            var staleIds = GetAcfItemIds(File.ReadAllText(acfFilePath))
                .Where(id => !Directory.Exists(Path.Combine(contentDirectory, id)))
                .ToList();
            RemoveItemsFromAcf(acfFilePath, staleIds);
            return staleIds;
        }

        public static void RemoveItemsFromAcf(string acfFilePath, IEnumerable<string> workshopIds)
        {
            if (!File.Exists(acfFilePath))
            {
                return;
            }

            var content = File.ReadAllText(acfFilePath);
            var updated = workshopIds.Aggregate(content, RemoveAcfBlock);
            if (updated != content)
            {
                File.WriteAllText(acfFilePath, updated);
            }
        }

        // Workshop item ids that have a `"id" { ... }` block in any section.
        public static List<string> GetAcfItemIds(string content)
        {
            var ids = new List<string>();
            var index = 0;
            while ((index = content.IndexOf('"', index)) >= 0)
            {
                var end = content.IndexOf('"', index + 1);
                if (end < 0)
                {
                    break;
                }

                var token = content[(index + 1)..end];
                var next = end + 1;
                while (next < content.Length && char.IsWhiteSpace(content[next]))
                {
                    next++;
                }

                if (token.Length > 0 && token.All(char.IsDigit) && next < content.Length && content[next] == '{' && !ids.Contains(token))
                {
                    ids.Add(token);
                }
                index = end + 1;
            }
            return ids;
        }

        // Downloaded size of each workshop item from the WorkshopItemsInstalled section.
        public static Dictionary<string, long> GetInstalledSizes(string content)
        {
            var sizes = new Dictionary<string, long>();
            var sectionStart = content.IndexOf("\"WorkshopItemsInstalled\"", StringComparison.Ordinal);
            if (sectionStart < 0)
            {
                return sizes;
            }

            var section = GetBlock(content, content.IndexOf('{', sectionStart));
            foreach (System.Text.RegularExpressions.Match item in System.Text.RegularExpressions.Regex.Matches(section, "\"(\\d+)\"\\s*\\{([^{}]*)\\}"))
            {
                var size = System.Text.RegularExpressions.Regex.Match(item.Groups[2].Value, "\"size\"\\s+\"(\\d+)\"");
                if (size.Success && long.TryParse(size.Groups[1].Value, out var bytes))
                {
                    sizes[item.Groups[1].Value] = bytes;
                }
            }
            return sizes;
        }

        public static (long TotalBytes, List<string> MissingIds) GetMapListSize(IEnumerable<string> workshopIds, IReadOnlyDictionary<string, long> installedSizes)
        {
            long total = 0;
            var missing = new List<string>();
            foreach (var id in workshopIds.Distinct())
            {
                if (installedSizes.TryGetValue(id, out var bytes))
                    total += bytes;
                else
                    missing.Add(id);
            }
            return (total, missing);
        }

        public static string FormatSize(long bytes, IFormatProvider? culture = null)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return unit == 0 ? $"{bytes} B" : string.Format(culture, "{0:0.0} {1}", value, units[unit]);
        }

        private static string GetBlock(string content, int braceIndex)
        {
            if (braceIndex < 0)
            {
                return string.Empty;
            }

            var depth = 0;
            for (var i = braceIndex; i < content.Length; i++)
            {
                if (content[i] == '{') depth++;
                else if (content[i] == '}' && --depth == 0)
                    return content[braceIndex..(i + 1)];
            }
            return content[braceIndex..];
        }

        // Removes every `"key" { ... }` block (in any section) from a Valve KeyValues text.
        public static string RemoveAcfBlock(string content, string key)
        {
            var token = $"\"{key}\"";
            var searchFrom = 0;
            while (true)
            {
                var keyIndex = content.IndexOf(token, searchFrom, StringComparison.Ordinal);
                if (keyIndex < 0)
                {
                    return content;
                }

                var braceIndex = keyIndex + token.Length;
                while (braceIndex < content.Length && char.IsWhiteSpace(content[braceIndex]))
                {
                    braceIndex++;
                }

                // Skip occurrences that are values (e.g. "appid" "730") rather than block keys.
                if (braceIndex >= content.Length || content[braceIndex] != '{')
                {
                    searchFrom = keyIndex + token.Length;
                    continue;
                }

                var depth = 0;
                var endIndex = -1;
                for (var i = braceIndex; i < content.Length; i++)
                {
                    if (content[i] == '{') depth++;
                    else if (content[i] == '}' && --depth == 0)
                    {
                        endIndex = i;
                        break;
                    }
                }

                if (endIndex < 0)
                {
                    return content;
                }

                // Also remove the indentation and line break preceding the key.
                var startIndex = keyIndex;
                while (startIndex > 0 && (content[startIndex - 1] == '\t' || content[startIndex - 1] == ' '))
                {
                    startIndex--;
                }
                if (startIndex > 0 && content[startIndex - 1] == '\n') startIndex--;
                if (startIndex > 0 && content[startIndex - 1] == '\r') startIndex--;

                content = content.Remove(startIndex, endIndex + 1 - startIndex);
                searchFrom = startIndex;
            }
        }
    }
}
