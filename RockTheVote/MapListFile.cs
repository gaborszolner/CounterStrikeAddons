namespace RockTheVote
{
    public static class MapListFile
    {
        // Renames a map list entry and keeps its workshop ID and position. Returns false if nothing was changed.
        public static bool TryRenameMap(string mapFile, string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName) || newName.Contains(':') || newName.Any(char.IsWhiteSpace) || oldName.Equals(newName, StringComparison.Ordinal))
                return false;

            var lines = File.ReadAllLines(mapFile);
            int index = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("//"))
                    continue;

                var name = trimmed.Split(':', 2)[0].Trim();
                if (name.Equals(oldName, StringComparison.OrdinalIgnoreCase) && index < 0)
                    index = i;
                // Renaming would create a duplicate entry
                else if (name.Equals(newName, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            if (index < 0)
                return false;

            var parts = lines[index].Trim().Split(':', 2);
            lines[index] = parts.Length == 2 ? $"{newName}:{parts[1].Trim()}" : newName;
            File.WriteAllLines(mapFile, lines);
            return true;
        }
    }
}
