using global::RockTheVote;

namespace _unitTests.RockTheVote
{
    [TestClass]
    public class RtvStateTests
    {
        [TestMethod]
        public void TryRenameMap_ReplacesNameAndKeepsWorkshopIdAndPosition()
        {
            WithMapFile(["// comment", "de_dust2", "de_westwood2_cs2:3085660207", "de_mirage"], mapFile =>
            {
                Assert.IsTrue(MapListFile.TryRenameMap(mapFile, "DE_WESTWOOD2_CS2", "de_westwood2"));

                CollectionAssert.AreEqual(new[] { "// comment", "de_dust2", "de_westwood2:3085660207", "de_mirage" }, File.ReadAllLines(mapFile));
            });
        }

        [TestMethod]
        public void TryRenameMap_FixesCaseOnly()
        {
            WithMapFile(["Drawbridge:3070192462"], mapFile =>
            {
                Assert.IsTrue(MapListFile.TryRenameMap(mapFile, "Drawbridge", "drawbridge"));

                CollectionAssert.AreEqual(new[] { "drawbridge:3070192462" }, File.ReadAllLines(mapFile));
            });
        }

        [TestMethod]
        [DataRow("de_mirage", "missing entry")]
        [DataRow("de_dust2", "would duplicate an existing entry")]
        [DataRow("bad name", "invalid name")]
        public void TryRenameMap_LeavesFileUnchangedWhenRenameIsNotPossible(string newName, string reason)
        {
            string[] original = ["de_dust2", "de_westwood2_cs2:3085660207"];
            WithMapFile(original, mapFile =>
            {
                string oldName = reason == "missing entry" ? "de_nuke" : "de_westwood2_cs2";

                Assert.IsFalse(MapListFile.TryRenameMap(mapFile, oldName, newName), reason);
                CollectionAssert.AreEqual(original, File.ReadAllLines(mapFile));
            });
        }

        [TestMethod]
        public void SaveAndLoad_KeepsRecentMaps()
        {
            var path = Path.Combine(Path.GetTempPath(), $"rtvState-{Guid.NewGuid():N}.json");
            try
            {
                new RtvState { RecentMaps = ["de_dust2", "de_westwood2"] }.Save(path);

                CollectionAssert.AreEqual(new[] { "de_dust2", "de_westwood2" }, RtvState.Load(path).RecentMaps);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Load_MissingFileReturnsEmptyState()
        {
            var state = RtvState.Load(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json"));

            Assert.IsEmpty(state.RecentMaps);
        }

        private static void WithMapFile(string[] lines, Action<string> action)
        {
            var path = Path.Combine(Path.GetTempPath(), $"maplist-{Guid.NewGuid():N}.txt");
            File.WriteAllLines(path, lines);
            try
            {
                action(path);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
