using global::AdminMenu;

namespace _unitTests.AdminMenu
{
    [TestClass]
    public class WorkshopFilesTests
    {
        private const string DeletedId = "3070192462";
        private const string KeptId = "3070293560";

        private string _root = string.Empty;
        private string _contentDirectory = string.Empty;
        private string _acfPath = string.Empty;
        private string _mapListPath = string.Empty;

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), $"workshop-{Guid.NewGuid():N}");
            _contentDirectory = Path.Combine(_root, "content", "730");
            Directory.CreateDirectory(_contentDirectory);
            _acfPath = Path.Combine(_root, "appworkshop_730.acf");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "RockTheVote", "TestResources", "appworkshop_730.acf"), _acfPath);
            _mapListPath = Path.Combine(_root, "maplist.txt");
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [TestMethod]
        public void GetAcfItemIds_ReturnsWorkshopItemsButNotValues()
        {
            var ids = WorkshopFiles.GetAcfItemIds(File.ReadAllText(_acfPath));

            CollectionAssert.Contains(ids, DeletedId);
            CollectionAssert.Contains(ids, KeptId);
            CollectionAssert.DoesNotContain(ids, "730");
            Assert.AreEqual(ids.Count, ids.Distinct().Count());
        }

        [TestMethod]
        public void DeleteWorkshopMap_RemovesFolderAndEntryFromBothSections()
        {
            Directory.CreateDirectory(Path.Combine(_contentDirectory, DeletedId));
            var before = File.ReadAllText(_acfPath);
            Assert.AreEqual(2, CountBlocks(before, DeletedId));

            Assert.IsTrue(WorkshopFiles.DeleteWorkshopMap(_contentDirectory, _acfPath, DeletedId));

            var after = File.ReadAllText(_acfPath);
            Assert.IsFalse(Directory.Exists(Path.Combine(_contentDirectory, DeletedId)));
            Assert.AreEqual(0, CountBlocks(after, DeletedId));
            Assert.AreEqual(2, CountBlocks(after, KeptId));
            StringAssert.Contains(after, "\"WorkshopItemsInstalled\"");
            StringAssert.Contains(after, "\"WorkshopItemDetails\"");
            Assert.AreEqual(after.Count(c => c == '{'), after.Count(c => c == '}'));
            Assert.AreEqual(WorkshopFiles.GetAcfItemIds(before).Count - 1, WorkshopFiles.GetAcfItemIds(after).Count);
        }

        [TestMethod]
        public void DeleteWorkshopMap_WithoutFolder_StillRemovesAcfEntry()
        {
            Assert.IsFalse(WorkshopFiles.DeleteWorkshopMap(_contentDirectory, _acfPath, DeletedId));

            Assert.AreEqual(0, CountBlocks(File.ReadAllText(_acfPath), DeletedId));
        }

        [TestMethod]
        public void DeleteWorkshopMap_WhenFolderCannotBeDeleted_DoesNotLeaveEntryWithoutFiles()
        {
            if (!OperatingSystem.IsWindows())
            {
                Assert.Inconclusive("Locked files only block deletion on Windows.");
            }

            var folder = Path.Combine(_contentDirectory, DeletedId);
            Directory.CreateDirectory(folder);
            using (new FileStream(Path.Combine(folder, "map.vpk"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Assert.ThrowsExactly<IOException>(() => WorkshopFiles.DeleteWorkshopMap(_contentDirectory, _acfPath, DeletedId));
            }

            // The files still exist, but the server no longer expects them, which is safe
            Assert.IsTrue(File.Exists(Path.Combine(folder, "map.vpk")));
            Assert.AreEqual(0, CountBlocks(File.ReadAllText(_acfPath), DeletedId));
        }

        [TestMethod]
        public void AppendMapToList_WritesOnlyTheMapList()
        {
            File.WriteAllText(_mapListPath, "de_dust2");
            var acfBefore = File.ReadAllBytes(_acfPath);

            WorkshopFiles.AppendMapToList(_mapListPath, "de_new", "1234567890");
            WorkshopFiles.AppendMapToList(_mapListPath, "de_builtin", null);

            CollectionAssert.AreEqual(new[] { "de_dust2", "de_new:1234567890", "de_builtin" }, File.ReadAllLines(_mapListPath));
            CollectionAssert.AreEqual(acfBefore, File.ReadAllBytes(_acfPath));
            Assert.AreEqual(0, CountBlocks(File.ReadAllText(_acfPath), "1234567890"));
        }

        [TestMethod]
        public void RemoveStaleAcfEntries_RemovesOnlyEntriesWithoutFolder()
        {
            Directory.CreateDirectory(Path.Combine(_contentDirectory, KeptId));
            var allIds = WorkshopFiles.GetAcfItemIds(File.ReadAllText(_acfPath));

            var removed = WorkshopFiles.RemoveStaleAcfEntries(_contentDirectory, _acfPath);

            CollectionAssert.AreEquivalent(allIds.Where(id => id != KeptId).ToList(), removed);
            var after = File.ReadAllText(_acfPath);
            CollectionAssert.AreEqual(new[] { KeptId }, WorkshopFiles.GetAcfItemIds(after));
            Assert.AreEqual(2, CountBlocks(after, KeptId));
            StringAssert.Contains(after, "\"appid\"\t\t\"730\"");
        }

        [TestMethod]
        public void RemoveStaleAcfEntries_KeepsFileUnchangedWhenAllFoldersExist()
        {
            foreach (var id in WorkshopFiles.GetAcfItemIds(File.ReadAllText(_acfPath)))
            {
                Directory.CreateDirectory(Path.Combine(_contentDirectory, id));
            }
            var before = File.ReadAllBytes(_acfPath);

            Assert.IsEmpty(WorkshopFiles.RemoveStaleAcfEntries(_contentDirectory, _acfPath));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(_acfPath));
        }

        [TestMethod]
        public void RemoveAcfBlock_IgnoresMatchingValues()
        {
            const string content = "\"Root\"\n{\n\t\"manifest\"\t\t\"123\"\n\t\"123\"\n\t{\n\t\t\"size\"\t\t\"1\"\n\t}\n}";

            var result = WorkshopFiles.RemoveAcfBlock(content, "123");

            Assert.AreEqual("\"Root\"\n{\n\t\"manifest\"\t\t\"123\"\n}", result);
        }

        private static int CountBlocks(string content, string id)
            => System.Text.RegularExpressions.Regex.Matches(content, $"\"{id}\"\\s*\\{{").Count;
    }
}
