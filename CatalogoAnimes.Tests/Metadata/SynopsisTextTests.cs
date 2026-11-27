using CatalogoAnimes.Web.Components;

namespace CatalogoAnimes.Tests.Metadata;

public class SynopsisTextTests
{
    [Fact]
    public void SeparatesOnlineParagraphsAndDecodesEntities()
    {
        var paragraphs = SynopsisText.Paragraphs(
            "<p>Primeiro &amp; segundo.</p><div>Outra linha.<br />Mesmo parágrafo.</div>", manual: false);

        Assert.Equal(new[] { "Primeiro & segundo.", "Outra linha.\nMesmo parágrafo." }, paragraphs);
    }

    [Fact]
    public void PreservesManualTextAndSplitsBlankLines()
    {
        var paragraphs = SynopsisText.Paragraphs("  A &amp; B.\r\n  \r\nC.<br>  ", manual: true);

        Assert.Equal(new[] { "A &amp; B.", "C.<br>" }, paragraphs);
    }
}
