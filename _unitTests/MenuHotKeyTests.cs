namespace _unitTests
{
    [TestClass]
    public class MenuHotKeyTests
    {
        [TestMethod]
        [DataRow("/3", 3)]
        [DataRow("!1", 1)]
        [DataRow(" /9 ", 9)]
        [DataRow("\"!3\"", 3)]
        [DataRow("\"/7\"", 7)]
        public void BindAndChatWindowTextSelectsMenuKey(string argString, int expectedKey)
        {
            Assert.IsTrue(global::MenuHotKey.MenuHotKey.TryGetMenuKey(argString, out var key));
            Assert.AreEqual(expectedKey, key);
        }

        [TestMethod]
        [DataRow("/0")]
        [DataRow("/10")]
        [DataRow("3")]
        [DataRow("\"3\"")]
        [DataRow("/3 hello")]
        [DataRow("\"!3 hello\"")]
        [DataRow("\"!3")]
        [DataRow("")]
        public void OtherTextIsNotHandled(string argString)
        {
            Assert.IsFalse(global::MenuHotKey.MenuHotKey.TryGetMenuKey(argString, out _));
        }
    }
}
