using RockTheVotePlugin = global::RockTheVote.RockTheVote;

namespace _unitTests.RockTheVote
{
    [TestClass]
    public class VoteMenuLabelTests
    {
        [TestMethod]
        public void FormatVoteOption_MapWithVotes_ShowsCountInParentheses()
        {
            var votes = new List<(string Map, long Order)> { ("de_mirage", 0), ("DE_MIRAGE", 1), ("de_dust2", 2) };

            Assert.AreEqual("de_mirage (2)", RockTheVotePlugin.FormatVoteOption("de_mirage", votes));
        }

        [TestMethod]
        public void FormatVoteOption_MapWithoutVotes_ShowsOnlyName()
        {
            var votes = new List<(string Map, long Order)> { ("de_dust2", 1) };

            Assert.AreEqual("de_mirage", RockTheVotePlugin.FormatVoteOption("de_mirage", votes));
        }
    }
}
