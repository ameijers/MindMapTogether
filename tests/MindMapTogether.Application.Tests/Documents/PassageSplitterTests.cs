using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Tests.Documents;

public sealed class PassageSplitterTests
{
    private static readonly string Paragraph = string.Join(' ', Enumerable.Repeat("word", 80));

    [Fact]
    public void Heading_starts_a_new_passage_and_names_it()
    {
        var passages = Split($"# Plan\n\n{Paragraph}\n\n## Costs\nFirst line.\n\n{Paragraph}");

        passages.Select(passage => (passage.Id, passage.Section)).ShouldBe([("p1", "Plan"), ("p2", "Costs")]);
        passages[1].Text.ShouldStartWith("## Costs\n\nFirst line.");
    }

    [Fact]
    public void Very_small_parts_stay_together()
    {
        var passage = Split("# One\n\nShort.\n\n# Two\n\nAlso short.").ShouldHaveSingleItem();


        // Otherwise the source would point to the first section only.
        passage.Section.ShouldBe("One and the sections after it");
        passage.Text.ShouldContain("Also short.");
    }

    [Fact]
    public void Title_directly_above_a_heading_is_not_the_section()
    {
        Split($"# Report\n\n## Summary\n\n{Paragraph}").ShouldHaveSingleItem().Section.ShouldBe("Summary");
    }

    [Fact]
    public void Passage_stays_on_one_page_and_keeps_the_heading_of_the_page_before()
    {
        var passages = PassageSplitter.Split(
            [new DocumentPage(1, "# Risks\n\nFirst."), new DocumentPage(2, "Second."), new DocumentPage(3, "  ")]);

        passages.ShouldBe(
        [
            new DocumentPassage("p1", "# Risks\n\nFirst.", 1, "Risks"),
            new DocumentPassage("p2", "Second.", 2, "Risks"),
        ]);
    }

    [Fact]
    public void Long_text_is_cut_into_pieces_without_losing_anything()
    {
        var text = string.Join(' ', Enumerable.Range(1, 3_000).Select(number => $"Sentence {number}."));

        var passages = Split(text);

        passages.ShouldAllBe(passage => passage.Text.Length <= PassageSplitter.MaxLength && passage.Text.EndsWith('.'));
        string.Join(' ', passages.Select(passage => passage.Text)).ShouldBe(text);
        passages.Select(passage => passage.Id).ShouldBeUnique();
    }

    [Fact]
    public void Text_without_any_space_is_also_cut()
    {
        var passages = Split(string.Concat(Enumerable.Repeat("🚀", 3_000)));

        passages.ShouldAllBe(passage => passage.Text.Length <= PassageSplitter.MaxLength);
        string.Concat(passages.Select(passage => passage.Text)).ShouldBe(string.Concat(Enumerable.Repeat("🚀", 3_000)));
        passages.ShouldAllBe(passage => !char.IsLowSurrogate(passage.Text[0]));
    }

    [Fact]
    public void Empty_document_has_no_passages() => Split(" \r\n\r\n \t").ShouldBeEmpty();

    private static IReadOnlyList<DocumentPassage> Split(string text) =>
        PassageSplitter.Split([new DocumentPage(null, text)]);
}
