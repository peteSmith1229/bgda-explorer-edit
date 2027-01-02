using JetBlackEngineLib.Core;

namespace JetBlackEngineLib.Tests;

/// <summary>Names put in a sentence.</summary>
public class WordingTests
{
    [TestCase("", new string[0])]
    [TestCase("a", new[] { "a" })]
    [TestCase("a and b", new[] { "a", "b" })]
    [TestCase("a, b and c", new[] { "a", "b", "c" })]
    public void NamesAreListed(string text, string[] names) => Assert.That(Wording.List(names), Is.EqualTo(text));

    [Test]
    public void TooManyNames_AreCounted()
    {
        var names = new[] { "a", "b", "c", "d" };
        Assert.That(Wording.List(names, 4), Is.EqualTo("a, b, c and d"));
        Assert.That(Wording.List(names, 3), Is.EqualTo("a, b, c and 1 other"));
        Assert.That(Wording.List(names, 2), Is.EqualTo("a, b and 2 others"));
    }
}
