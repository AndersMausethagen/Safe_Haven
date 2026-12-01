using NUnit.Framework;

/// <summary>The start menu's "a newer version is out" (BuildUpdate): the build's stamp, itch's answer, and when a build is behind.</summary>
public sealed class BuildUpdateTests
{
    [Test]
    public void TheStamp_IsReadAsPublishBuildWritesIt()
    {
        BuildUpdate.Stamp stamp = BuildUpdate.Parse("2026-12-01-fb52f2a4b\nand3rs/safe-haven\nhttps://and3rs.itch.io/safe-haven");
        Assert.AreEqual("2026-12-01-fb52f2a4b", stamp.Version);
        Assert.AreEqual("and3rs/safe-haven", stamp.Target);
        Assert.AreEqual("https://and3rs.itch.io/safe-haven", stamp.Page);

        Assert.AreEqual("and3rs/safe-haven", BuildUpdate.Parse("v\r\nand3rs/safe-haven\r\n").Target, "Windows line ends; no page");
        Assert.AreEqual("", BuildUpdate.Parse("v\nand3rs/safe-haven\nhttp://elsewhere").Page, "only an https page is opened");
        Assert.IsNull(BuildUpdate.Parse(""), "nothing to ask without a version");
        Assert.IsNull(BuildUpdate.Parse("v\nnot a target&x=1"), "the target goes into a web address: user/project only");
    }

    [Test]
    public void ItchsAnswer_GivesTheNewestVersion()
    {
        Assert.AreEqual("2026-12-01-fb52f2a4b", BuildUpdate.LatestIn("{\"latest\":\"2026-12-01-fb52f2a4b\"}"));
        Assert.AreEqual("x", BuildUpdate.LatestIn("{ \"latest\" : \"x\" }"));
        Assert.IsNull(BuildUpdate.LatestIn("{\"errors\":[\"invalid target\"]}"));
        Assert.IsNull(BuildUpdate.LatestIn(null));
    }

    [Test]
    public void ABuild_IsBehind_OnlyWhenTheNewestIsAnotherFromTheSameDayOrLater()
    {
        Assert.IsTrue(BuildUpdate.IsBehind("2026-11-30-aaaaaaa", "2026-12-01-bbbbbbb"));
        Assert.IsTrue(BuildUpdate.IsBehind("2026-12-01-aaaaaaa", "2026-12-01-bbbbbbb"), "two pushes in a day: the published one is newest");
        Assert.IsFalse(BuildUpdate.IsBehind("2026-12-01-aaaaaaa", "2026-12-01-aaaaaaa"));
        Assert.IsFalse(BuildUpdate.IsBehind("2026-12-02-aaaaaaa", "2026-12-01-bbbbbbb"), "a build from after the last push");
        Assert.IsFalse(BuildUpdate.IsBehind("2026-12-01-aaaaaaa", null), "no answer says nothing");
        Assert.IsFalse(BuildUpdate.IsBehind(null, "2026-12-01-bbbbbbb"));
    }
}
