using Asterion.ComponentBuilders;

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
}
