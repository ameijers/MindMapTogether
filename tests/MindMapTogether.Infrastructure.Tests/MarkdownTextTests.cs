using MindMapTogether.Infrastructure.Export;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class MarkdownTextTests
{
    [Fact]
    public void Reads_paragraphs_headings_lists_quotes_and_code()
    {
        var blocks = MarkdownText.Read(
            "# Plan\nFirst line\nsame paragraph\n\n- one\n  - two\n3. three\n> quoted\n```\ncode here\n```");

        blocks.Select(block => (block.Kind, block.Level)).ShouldBe(
        [
            (MarkdownBlockKind.Heading, 0),
            (MarkdownBlockKind.Paragraph, 0),
            (MarkdownBlockKind.Bullet, 0),
            (MarkdownBlockKind.Bullet, 1),
            (MarkdownBlockKind.Numbered, 0),
            (MarkdownBlockKind.Quote, 0),
            (MarkdownBlockKind.Code, 0),
        ]);
        blocks[1].Runs.ShouldHaveSingleItem().Text.ShouldBe("First line same paragraph");
        blocks[4].Number.ShouldBe(3);
        blocks[6].Runs.ShouldHaveSingleItem().Text.ShouldBe("code here");
    }

    [Fact]
    public void Reads_bold_italic_code_and_links()
    {
        var runs = MarkdownText.Inline("A **bold** and *italic* `x` [site](https://example.com) here");

        runs.ShouldContain(run => run.Text == "bold" && run.IsBold && !run.IsItalic);
        runs.ShouldContain(run => run.Text == "italic" && run.IsItalic);
        runs.ShouldContain(run => run.Text == "x" && run.IsCode);
        runs.ShouldContain(run => run.Text == "site" && run.Link == new Uri("https://example.com"));
    }

    [Fact]
    public void Leaves_marks_without_a_partner_and_unsafe_links_as_text()
    {
        MarkdownText.Plain("5 * 3 = 15, snake_case and **open").ShouldBe("5 * 3 = 15, snake_case and **open");
        MarkdownText.Inline("[click](javascript:alert(1))").ShouldAllBe(run => run.Link == null);
    }

    [Fact]
    public void Plain_text_keeps_lists_together_and_paragraphs_apart()
    {
        MarkdownText.Plain("Intro with **bold**\n\n- a\n- [b](https://example.com)\n\nEnd")
            .ShouldBe("Intro with bold\n\n- a\n- b (https://example.com/)\n\nEnd");
    }
}
