using WorldExplorer.Controls;

namespace JetBlackEngineLib.Tests;

/// <summary>How a text made elsewhere is cut into a short line and the rest (<see cref="TextSummary"/>).</summary>
[TestFixture]
public class TextSummaryTests
{
    private const string Long = "The heroes meet at the inn. Then they leave for the crypt, which is far below the town and full of bones, and none of them comes back before the morning, when the sun is up again.";

    [Test]
    public void AShortTextIsShownWhole()
    {
        Assert.That(TextSummary.Split("Three players are on."), Is.EqualTo(("Three players are on.", "")));
        Assert.That(TextSummary.Split(null), Is.EqualTo(("", "")));
        Assert.That(TextSummary.Split("  "), Is.EqualTo(("", "")));
    }

    [Test]
    public void ALongTextIsItsFirstSentenceAndTheRestBehindIt()
    {
        var (summary, more) = TextSummary.Split(Long);
        Assert.That(summary, Is.EqualTo("The heroes meet at the inn."));
        Assert.That(more, Does.Contain("back before the morning"));
    }

    [Test]
    public void AListIsNotCutOffTheLineThatAnnouncesIt()
    {
        const string files = "Saving writes, in place:\nC:\\Games\\Baldur's Gate Dark Alliance\\BG\\SLES_506.72\n" +
                             "C:\\Games\\Baldur's Gate Dark Alliance\\BG\\DATA\\GTEXT.LMP (the refusal's texts, in every language)";
        Assert.That(files, Has.Length.GreaterThan(TextSummary.ShortEnough));
        Assert.That(TextSummary.Split(files), Is.EqualTo((files, "")));
    }

    [Test]
    public void NothingIsLost()
    {
        foreach (var text in new[] { Long, Long.Replace(". Then", ", and then"), "See BG/DATA/TAVERN.GOB for the level. " + Long })
        {
            var (summary, more) = TextSummary.Split(text);
            Assert.That(summary, Is.Not.Empty);
            foreach (var word in text.Split(' ')) Assert.That(summary + " " + more, Does.Contain(word));
        }

        Assert.That(TextSummary.Split("See BG/DATA/TAVERN.GOB for the level. " + Long).Summary, Does.StartWith("See BG/DATA/TAVERN.GOB for the level."));
    }
}
