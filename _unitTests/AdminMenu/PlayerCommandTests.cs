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
        [DataRow("!UNBAN Alice", "!unban", "Alice", 2)]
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
        [DataRow("0", 0)]
        [DataRow(" 16000 ", 16000)]
        [DataRow("65535", 65535)]
        public void MoneyInputAcceptsWholeNumbersInRange(string input, int expected)
        {
            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParseMoney(input, out var money));
            Assert.AreEqual(expected, money);
        }

        [TestMethod]
        [DataRow("-1")]
        [DataRow("65536")]
        [DataRow("1.5")]
        [DataRow("abc")]
        public void MoneyInputRejectsInvalidValues(string input)
        {
            Assert.IsFalse(global::AdminMenu.AdminMenu.TryParseMoney(input, out _));
        }

        [TestMethod]
        [DataRow("2", 2f)]
        [DataRow("1.5", 1.5f)]
        [DataRow("1,5", 1.5f)]
        [DataRow("60", 60f)]
        public void RoundTimeInputAcceptsMinutesInRange(string input, float expected)
        {
            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParseRoundTimeMinutes(input, out var minutes));
            Assert.AreEqual(expected, minutes);
        }

        [TestMethod]
        [DataRow("0")]
        [DataRow("-2")]
        [DataRow("60.5")]
        [DataRow("two")]
        public void RoundTimeInputRejectsInvalidValues(string input)
        {
            Assert.IsFalse(global::AdminMenu.AdminMenu.TryParseRoundTimeMinutes(input, out _));
        }

        [TestMethod]
        [DataRow("1", 1)]
        [DataRow(" 45 ", 45)]
        [DataRow("3600", 3600)]
        public void BuyTimeInputAcceptsWholeSecondsInRange(string input, int expected)
        {
            Assert.IsTrue(global::AdminMenu.AdminMenu.TryParseBuyTimeSeconds(input, out var seconds));
            Assert.AreEqual(expected, seconds);
        }

        [TestMethod]
        [DataRow("0")]
        [DataRow("-5")]
        [DataRow("3601")]
        [DataRow("1.5")]
        [DataRow("abc")]
        public void BuyTimeInputRejectsInvalidValues(string input)
        {
            Assert.IsFalse(global::AdminMenu.AdminMenu.TryParseBuyTimeSeconds(input, out _));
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
