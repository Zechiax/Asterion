using System.Net;
using Asterion.ComponentBuilders;
using Asterion.Services.Messages;
using Discord.Net;

namespace Asterion.Test.Lists;

[TestFixture]
public class GameVersionInputTests
{
    private static readonly string[] Known = ["1.20.1", "1.21", "1.21.1", "1.21.11", "26.3"];

    [Test]
    public void EmptyInheritsAndAllAllowsEverything()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SettingsPanelBuilder.ParseGameVersionInput("  ", Known).Filter, Is.Null);
            Assert.That(SettingsPanelBuilder.ParseGameVersionInput(null, Known).Filter, Is.Null);
            Assert.That(SettingsPanelBuilder.ParseGameVersionInput("ALL", Known).Filter, Is.Empty);
            Assert.That(SettingsPanelBuilder.ParseGameVersionInput("*", Known).Filter, Is.Empty);
        }
    }

    [Test]
    public void SplitsAndRemovesDuplicates()
    {
        var input = SettingsPanelBuilder.ParseGameVersionInput("1.21.1, 26.3;1.21.1  1.20.1", Known);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(input.Filter, Is.EqualTo(new[] { "1.21.1", "26.3", "1.20.1" }));
            Assert.That(input.Invalid, Is.Empty);
            Assert.That(input.TooMany, Is.False);
        }
    }

    [Test]
    public void RejectsUnknownVersionsAndPatternsThatMatchNothing()
    {
        var input = SettingsPanelBuilder.ParseGameVersionInput("1.21.x, 1.22.x, 1.21.99, fabric!", Known);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(input.Invalid, Is.EquivalentTo(new[] { "1.22.x", "1.21.99", "fabric!" }));
            Assert.That(input.TooMany, Is.False);
        }
    }

    [Test]
    public void WithoutKnownVersionsOnlyTheFormatIsChecked()
    {
        var input = SettingsPanelBuilder.ParseGameVersionInput("1.21.99, 1.22.x", null);

        Assert.That(input.Invalid, Is.Empty);
    }

    [Test]
    public void FlagsTooManyVersionsSeparatelyFromInvalid()
    {
        var many = Enumerable.Range(1, SettingsPanelBuilder.MaxGameVersions + 2).Select(i => $"1.21.{i}").ToArray();
        var input = SettingsPanelBuilder.ParseGameVersionInput(string.Join(", ", many), many);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(input.Invalid, Is.Empty);
            Assert.That(input.TooMany, Is.True);
        }
    }

    [TestCase("", true, null)]
    [TestCase("3", true, 3)]
    [TestCase("0", false, null)]
    [TestCase("51", false, null)]
    [TestCase("abc", false, null)]
    public void ParsesKeptMessages(string input, bool valid, int? keep)
    {
        Assert.That(ServerSettingsPanelBuilder.ParseKeepMessages(input), Is.EqualTo((valid, keep)));
    }

    [TestCase("https://modrinth.com/mod/sodium", true)]
    [TestCase("https://modrinth.com/mod/sodium/version/mc1.21.1-0.6.0", true)]
    [TestCase("https://modrinth.com/mod/AANobbMI", true)]
    [TestCase("https://modrinth.com/mod/sodium-extra", false)]
    [TestCase("https://modrinth.com/user/sodium", false)]
    [TestCase("https://example.com/mod/sodium", false)]
    [TestCase(null, false)]
    public void RecognisesProjectUrls(string? url, bool expected)
    {
        Assert.That(BotMessageCleaner.IsProjectUrl(url, "AANobbMI", "sodium"), Is.EqualTo(expected));
    }

    [Test]
    public void ClassifiesPermanentVsTransientDeleteErrors()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BotMessageCleaner.IsPermanentDeleteFailure(
                new HttpException(HttpStatusCode.NotFound, null!)), Is.True);
            Assert.That(BotMessageCleaner.IsPermanentDeleteFailure(
                new HttpException(HttpStatusCode.Forbidden, null!)), Is.True);
            Assert.That(BotMessageCleaner.IsPermanentDeleteFailure(
                new HttpException(HttpStatusCode.InternalServerError, null!)), Is.False);
            Assert.That(BotMessageCleaner.IsPermanentDeleteFailure(
                new HttpException(HttpStatusCode.TooManyRequests, null!)), Is.False);
            Assert.That(BotMessageCleaner.IsPermanentDeleteFailure(
                new HttpRequestException("timeout")), Is.False);
        }
    }
}
