namespace WinScrub.Tests;

[TestClass]
public sealed class CoreInfoTests
{
    [TestMethod]
    public void ProductName_IsWinScrub()
    {
        Assert.AreEqual("WinScrub", Core.CoreInfo.ProductName);
    }

    [TestMethod]
    public void Version_IsNotEmpty()
    {
        Assert.IsFalse(string.IsNullOrWhiteSpace(Core.CoreInfo.Version));
    }
}
