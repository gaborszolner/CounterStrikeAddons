namespace _unitTests.AdminMenu
{
    [TestClass]
    public class PlayerCommandTests
    {
        [TestMethod]
        public void PlayerNameFilterMatchesSubstringsIgnoringCaseAndPreservesDuplicates()
        {
            string[] players = ["Alice Smith", "Malice", "Bob", "ALICE SMITH"];

            var matches = global::AdminMenu.AdminMenu.FilterPlayers(players, name => name, "LiCe").ToArray();

            CollectionAssert.AreEqual(new[] { "Alice Smith", "Malice", "ALICE SMITH" }, matches);
        }

        [TestMethod]
        public void PlayerNameFilterReturnsAllForEmptyFilterAndNoneForNoMatch()
        {
            string[] players = ["Alice", "Bob"];

            CollectionAssert.AreEqual(players, global::AdminMenu.AdminMenu.FilterPlayers(players, name => name, "").ToArray());
            Assert.AreEqual(0, global::AdminMenu.AdminMenu.FilterPlayers(players, name => name, "Charlie").Count());
        }

        [TestMethod]
        [DataRow("!KICK Alice Smith", "!kick", "Alice Smith", 2)]
        [DataRow(" !ban ", "!ban", "", 2)]
        [DataRow("!kill Alice", "!kill", "Alice", 2)]
        [DataRow("!slap Alice", "!slap", "Alice", 2)]
        [DataRow("!dropweapon Alice", "!dropweapon", "Alice", 2)]
        [DataRow("!setteam Alice", "!setteam", "Alice", 2)]
        [DataRow("!rename Alice", "!rename", "Alice", 2)]
        [DataRow("!mute Alice", "!mute", "Alice", 2)]
        [DataRow("!unmute Alice", "!unmute", "Alice", 2)]
        [DataRow("!respawn Alice", "!respawn", "Alice", 3)]
        [DataRow("!setadmin Bob", "!setadmin", "Bob", 3)]
        public void PlayerCommandParsesNameAndRequiredAdminLevel(string input, string expectedCommand, string expectedName, int expectedLevel)
        {
            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParsePlayerCommand(input, out var command, out var name, out var level));
            Assert.AreEqual(expectedCommand, command);
            Assert.AreEqual(expectedName, name);
            Assert.AreEqual(expectedLevel, level);
        }

        [TestMethod]
        public void PlayerCommandUsesConfiguredAdminLevel()
        {
            var levels = new global::AdminMenu.AdminLevelsConfig { Kick = 4, Respawn = 1 };

            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParsePlayerCommand("!kick Alice", levels, out _, out _, out var kickLevel));
            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParsePlayerCommand("!respawn Alice", levels, out _, out _, out var respawnLevel));
            Assert.AreEqual(4, kickLevel);
            Assert.AreEqual(1, respawnLevel);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("!kickall Alice")]
        [DataRow("kick Alice")]
        [DataRow("!admin")]
        public void OtherChatMessagesAreNotPlayerCommands(string input)
        {
            Assert.IsFalse(global::AdminMenu.AdminMenu.TryParsePlayerCommand(input, out _, out _, out _));
        }
    }
}
