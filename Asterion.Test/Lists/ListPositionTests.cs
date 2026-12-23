using Asterion.Common;

namespace Asterion.Test.Lists;

[TestFixture]
public class ListPositionTests
{
    [TestCase("3", 3, null)]
    [TestCase("0.123456789012345678", 0, 123456789012345678UL)]
    [TestCase("2.", 2, null)]
    [TestCase("x", 0, null)]
    [TestCase("", 0, null)]
    [TestCase("-4", 0, null)]
    public void ParsesListPosition(string value, int page, ulong? channel)
    {
        Assert.That(ListPosition.Parse(value), Is.EqualTo(new ListPosition(page, channel)));
    }

    [Test]
    public void UnscopedPositionsLookLikeTheOldPageNumbers()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(((ListPosition)2).ToString(), Is.EqualTo("2"));
            Assert.That(new ListPosition(1, 42).ToString(), Is.EqualTo("1.42"));
            Assert.That(ListPosition.Parse(new ListPosition(5, 7).ToString()), Is.EqualTo(new ListPosition(5, 7)));
        }
    }

    [TestCase("42", 42UL, null)]
    [TestCase("42;500", 42UL, 500UL)]
    [TestCase("42;", 42UL, null)]
    public void ParsesOwnerScope(string value, ulong ownerId, ulong? channel)
    {
        Assert.That(OwnerScope.Parse(value), Is.EqualTo(new OwnerScope(ownerId, channel)));
    }

    [Test]
    public void UnscopedOwnerScopeLooksLikePlainOwnerId()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(((OwnerScope)42UL).ToString(), Is.EqualTo("42"));
            Assert.That(new OwnerScope(42, 500).ToString(), Is.EqualTo("42;500"));
            Assert.That(OwnerScope.Parse(new OwnerScope(42, 500).ToString()), Is.EqualTo(new OwnerScope(42, 500)));
        }
    }
}
