using System.Buffers.Binary;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using MindMapTogether.Application.Export;
using MindMapTogether.Domain.Maps;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace MindMapTogether.Infrastructure.Export;

/// <summary>
/// The Outcome as a report in Word: a title page, the Outcome, the image of the map, and the whole map
/// and its sources as an appendix. Uses Word's own heading styles, so the navigation pane and a table of
/// contents work.
/// </summary>
internal static class WordExporter
{
    // A4 with margins of 2 cm, in twentieths of a point.
    private const int PageWidth = 11_906;
    private const int PageHeight = 16_838;
    private const int Margin = 1_134;

    private const long EmuPerTwip = 635;
    private const long EmuPerPixel = 9_525;
    private const long MaxImageWidth = (PageWidth - (2 * Margin)) * EmuPerTwip;
    private const long MaxImageHeight = (PageHeight - (2 * Margin) - 1_500) * EmuPerTwip;

    private const string Accent = "2B579A";
    private const string Muted = "605E5C";
    private const int IndentPerLevel = 360;

    public static byte[] Create(MapReport report, byte[]? image)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            document.PackageProperties.Title = ExportText.Line(report.Map.Title);
            document.PackageProperties.Creator = "MindMapTogether";
            document.PackageProperties.Created = report.CreatedAt.UtcDateTime;

            var main = document.AddMainDocumentPart();
            main.AddNewPart<StyleDefinitionsPart>().Styles = CreateStyles();

            var body = new Body();
            main.Document = new Document(body);
            var writer = new Writer(main, body);
            writer.Write(report, image);
            body.Append(new SectionProperties(
                new PageSize { Width = PageWidth, Height = PageHeight },
                new PageMargin
                {
                    Top = Margin,
                    Bottom = Margin,
                    Left = Margin,
                    Right = Margin,
                    Header = 708,
                    Footer = 708,
                    Gutter = 0,
                }));
        }

        return stream.ToArray();
    }

    /// <summary>Width and height of a PNG, from its header. Null when it is not a usable PNG.</summary>
    internal static (int Width, int Height)? SizeOf(byte[] png)
    {
        if (png.Length < 24 || png[12] != 'I' || png[13] != 'H' || png[14] != 'D' || png[15] != 'R')
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        return width > 0 && height > 0 ? (width, height) : null;
    }

    private static Styles CreateStyles() =>
        new(
            new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(
                    new RunFonts { Ascii = "Segoe UI", HighAnsi = "Segoe UI", ComplexScript = "Segoe UI", EastAsia = "Segoe UI" },
                    new FontSize { Val = "21" },
                    new FontSizeComplexScript { Val = "21" },
                    new Languages { Val = "en-GB" })),
                new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(
                    new SpacingBetweenLines { After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto }))),
            new Style(new StyleName { Val = "Normal" }, new PrimaryStyle())
            {
                Type = StyleValues.Paragraph,
                StyleId = "Normal",
                Default = true,
            },
            Heading("Title", "Title", outline: null, size: "56", before: "0", after: "240"),
            Heading("Heading1", "heading 1", outline: 0, size: "32", before: "360", after: "120"),
            Heading("Heading2", "heading 2", outline: 1, size: "26", before: "240", after: "80"),
            new Style(
                new StyleName { Val = "Quote" },
                new BasedOn { Val = "Normal" },
                new PrimaryStyle(),
                new StyleParagraphProperties(new Indentation { Left = "567" }),
                new StyleRunProperties(new Italic(), new Color { Val = Muted }))
            {
                Type = StyleValues.Paragraph,
                StyleId = "Quote",
            },
            new Style(
                new StyleName { Val = "Hyperlink" },
                new StyleRunProperties(new Color { Val = Accent }, new Underline { Val = UnderlineValues.Single }))
            {
                Type = StyleValues.Character,
                StyleId = "Hyperlink",
            });

    private static Style Heading(string id, string name, int? outline, string size, string before, string after)
    {
        var paragraph = new StyleParagraphProperties(
            new KeepNext(), new SpacingBetweenLines { Before = before, After = after });
        if (outline is { } level)
        {
            paragraph.Append(new OutlineLevel { Val = level });
        }

        return new Style(
            new StyleName { Val = name },
            new BasedOn { Val = "Normal" },
            new NextParagraphStyle { Val = "Normal" },
            new PrimaryStyle(),
            paragraph,
            new StyleRunProperties(
                new Bold(), new Color { Val = Accent }, new FontSize { Val = size },
                new FontSizeComplexScript { Val = size }))
        {
            Type = StyleValues.Paragraph,
            StyleId = id,
        };
    }

    private sealed class Writer(MainDocumentPart main, Body body)
    {
        public void Write(MapReport report, byte[]? image)
        {
            TitlePage(report);

            var outcome = report.Outcome;
            if (!string.IsNullOrWhiteSpace(outcome.Summary))
            {
                Heading(ExportText.Summary);
                Notes(outcome.Summary, indent: 0, muted: false);
            }

            Items(ExportText.KeyIdeas, outcome.KeyIdeas);
            Items(ExportText.Decisions, outcome.Decisions);
            OpenQuestions(report);
            NextSteps(outcome.NextSteps);
            Image(report, image);

            Heading(ExportText.Outline, pageBreakBefore: true);
            Outline(report.Root, depth: 0);
            Links(report.Links);
            Sources(report.Sources);
        }

        private void TitlePage(MapReport report)
        {
            body.Append(Paragraph(ExportText.Line(report.Map.Title), style: "Title"));
            if (!string.IsNullOrWhiteSpace(report.Map.Goal))
            {
                foreach (var paragraph in Paragraphs(report.Map.Goal))
                {
                    body.Append(Paragraph(paragraph));
                }
            }

            body.Append(Paragraph(ExportText.Facts(report.Map, report.State, report.CreatedAt), muted: true));
            body.Append(Paragraph(ExportText.People(report.Map), muted: true));
            if (ExportText.OpenSuggestions(report.OpenSuggestions) is { } open)
            {
                body.Append(Paragraph(open, style: "Quote"));
            }
        }

        private void Items(string heading, IReadOnlyList<OutcomeItem> items)
        {
            if (items.Count == 0)
            {
                return;
            }

            Heading(heading);
            foreach (var item in items)
            {
                body.Append(Bullet(item.Text, item.Detail, depth: 0));
            }
        }

        private void OpenQuestions(MapReport report)
        {
            var questions = report.Outcome.OpenQuestions;
            var risks = report.OtherRisks;
            if (questions.Count == 0 && risks.Count == 0)
            {
                return;
            }

            Heading(ExportText.OpenQuestions);
            foreach (var item in questions)
            {
                body.Append(Bullet(item.Text, item.Detail, depth: 0));
            }

            foreach (var risk in risks)
            {
                body.Append(Bullet($"Risk: {risk.Label}", detail: null, depth: 0));
            }
        }

        private void NextSteps(IReadOnlyList<NextStep> steps)
        {
            if (steps.Count == 0)
            {
                return;
            }

            Heading(ExportText.NextSteps);
            var border = new Func<OpenXmlElement, OpenXmlElement>(element =>
            {
                ((BorderType)element).Val = BorderValues.Single;
                ((BorderType)element).Size = 4;
                ((BorderType)element).Color = "C8C6C4";
                return element;
            });
            var table = new Table(
                new TableProperties(
                    new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
                    new TableBorders(
                        border(new TopBorder()), border(new LeftBorder()), border(new BottomBorder()),
                        border(new RightBorder()), border(new InsideHorizontalBorder()),
                        border(new InsideVerticalBorder())),
                    new TableCellMarginDefault(
                        new TopMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                        new TableCellLeftMargin { Width = 100, Type = TableWidthValues.Dxa },
                        new BottomMargin { Width = "60", Type = TableWidthUnitValues.Dxa },
                        new TableCellRightMargin { Width = 100, Type = TableWidthValues.Dxa })),
                new TableGrid(
                    new GridColumn { Width = "5600" }, new GridColumn { Width = "2200" },
                    new GridColumn { Width = "1838" }));

            table.Append(Row(isHeader: true, ExportText.Step, ExportText.Owner, ExportText.Due));
            foreach (var step in steps)
            {
                table.Append(Row(
                    isHeader: false, step.Text, step.Owner ?? string.Empty,
                    step.DueDate is { } due ? ExportText.Date(due) : string.Empty));
            }

            body.Append(table);
            body.Append(new Paragraph());
        }

        private static TableRow Row(bool isHeader, params string[] cells)
        {
            var row = new TableRow();
            if (isHeader)
            {
                row.Append(new TableRowProperties(new TableHeader()));
            }

            foreach (var cell in cells)
            {
                var run = new Run();
                if (isHeader)
                {
                    run.Append(new RunProperties(new Bold()));
                }

                run.Append(new Text(ExportText.Line(cell)) { Space = SpaceProcessingModeValues.Preserve });
                row.Append(new TableCell(
                    new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "0" }), run)));
            }

            return row;
        }

        private void Image(MapReport report, byte[]? image)
        {
            if (image is null || SizeOf(image) is not var (width, height))
            {
                return;
            }

            Heading(ExportText.Image, pageBreakBefore: true);
            var part = main.AddImagePart(ImagePartType.Png);
            using (var data = new MemoryStream(image))
            {
                part.FeedData(data);
            }

            var cx = width * EmuPerPixel;
            var cy = height * EmuPerPixel;
            var scale = Math.Min(1.0, Math.Min((double)MaxImageWidth / cx, (double)MaxImageHeight / cy));
            cx = (long)(cx * scale);
            cy = (long)(cy * scale);

            var description = $"Image of the map {ExportText.Line(report.Map.Title)}";
            var drawing = new Drawing(new DW.Inline(
                new DW.Extent { Cx = cx, Cy = cy },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = 1U, Name = "Map", Description = description },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(new A.GraphicData(new PIC.Picture(
                    new PIC.NonVisualPictureProperties(
                        new PIC.NonVisualDrawingProperties { Id = 0U, Name = "map.png" },
                        new PIC.NonVisualPictureDrawingProperties()),
                    new PIC.BlipFill(
                        new A.Blip { Embed = main.GetIdOfPart(part) },
                        new A.Stretch(new A.FillRectangle())),
                    new PIC.ShapeProperties(
                        new A.Transform2D(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = cx, Cy = cy }),
                        new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                {
                    Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture",
                }))
            {
                DistanceFromTop = 0U,
                DistanceFromBottom = 0U,
                DistanceFromLeft = 0U,
                DistanceFromRight = 0U,
            });
            body.Append(new Paragraph(
                new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
                new Run(drawing)));
        }

        private void Outline(ReportNode node, int depth)
        {
            var label = ExportText.Kind(node.Node) is { } kind ? $"{node.Node.Label} ({kind})" : node.Node.Label;
            body.Append(Bullet(label, detail: null, depth, isBold: depth == 0));
            var indent = ((depth + 1) * IndentPerLevel) + 240;
            if (ExportText.Task(node.Node) is { } task)
            {
                body.Append(Paragraph(task, muted: false, indent: indent));
            }

            if (ExportText.Tags(node.Node) is { } tags)
            {
                body.Append(Paragraph(tags, muted: true, indent: indent));
            }

            if (ExportText.AlsoUnder(node) is { } alsoUnder)
            {
                body.Append(Paragraph(alsoUnder, muted: true, indent: indent));
            }

            if (!string.IsNullOrWhiteSpace(node.Node.Body))
            {
                Notes(node.Node.Body, indent, muted: true);
            }

            foreach (var (group, members) in node.ChildrenByGroup())
            {
                var memberDepth = depth + 1;
                if (group is not null)
                {
                    body.Append(Bullet(ExportText.Group(group), detail: null, memberDepth));
                    memberDepth++;
                }

                foreach (var child in members)
                {
                    Outline(child, memberDepth);
                }
            }
        }

        private void Links(IReadOnlyList<ReportLink> links)
        {
            if (links.Count == 0)
            {
                return;
            }

            Heading(ExportText.Links);
            foreach (var link in links)
            {
                body.Append(Bullet(
                    $"{link.From.Label} {ExportText.Relation(link.Relation)} {link.To.Label}", detail: null, depth: 0));
            }
        }

        private void Sources(IReadOnlyList<SourceRef> sources)
        {
            if (sources.Count == 0)
            {
                return;
            }

            Heading(ExportText.Sources);
            var number = 1;
            foreach (var source in sources)
            {
                var paragraph = new Paragraph(
                    new ParagraphProperties(new KeepNext(), new SpacingBetweenLines { After = "60" }),
                    TextRun($"{number++}. {ExportText.Source(source)}"));
                if (ExportText.WebAddress(source.Url) is { } address)
                {
                    var relation = main.AddHyperlinkRelationship(address, isExternal: true);
                    paragraph.Append(TextRun(" "));
                    paragraph.Append(new Hyperlink(
                        new Run(new RunProperties(new RunStyle { Val = "Hyperlink" }), Text(address.Host)))
                    {
                        Id = relation.Id,
                    });
                }

                body.Append(paragraph);
                if (!string.IsNullOrWhiteSpace(source.Snippet))
                {
                    body.Append(Paragraph(ExportText.Line(source.Snippet), style: "Quote"));
                }
            }
        }

        /// <summary>Text with Markdown in it, such as an explanation, with its formatting.</summary>
        private void Notes(string text, int indent, bool muted)
        {
            foreach (var block in MarkdownText.Read(text))
            {
                body.Append(Block(block, indent, muted));
            }
        }

        private Paragraph Block(MarkdownBlock block, int indent, bool muted)
        {
            // The children of paragraph properties have a fixed order.
            var properties = new ParagraphProperties();
            if (block.Kind == MarkdownBlockKind.Quote)
            {
                properties.Append(new ParagraphStyleId { Val = "Quote" });
            }

            var prefix = block.Kind switch
            {
                MarkdownBlockKind.Bullet => "•\t",
                MarkdownBlockKind.Numbered => $"{block.Number}.\t",
                _ => null,
            };
            if (prefix is not null)
            {
                properties.Append(new SpacingBetweenLines { After = "60" });
            }

            var left = indent + (block.Level * IndentPerLevel) + (prefix is null ? 0 : IndentPerLevel);
            if (left > 0)
            {
                properties.Append(prefix is null
                    ? new Indentation { Left = left.ToString() }
                    : new Indentation { Left = left.ToString(), Hanging = "240" });
            }

            var paragraph = new Paragraph(properties);
            if (prefix is not null)
            {
                paragraph.Append(TextRun(prefix, muted: muted));
            }

            foreach (var run in block.Runs)
            {
                paragraph.Append(FormattedRun(run, muted, isBold: block.Kind == MarkdownBlockKind.Heading));
            }

            return paragraph;
        }

        private OpenXmlElement FormattedRun(MarkdownRun part, bool muted, bool isBold)
        {
            // The children of run properties have a fixed order too.
            var properties = new RunProperties();
            if (part.Link is not null)
            {
                properties.Append(new RunStyle { Val = "Hyperlink" });
            }

            if (part.IsCode)
            {
                properties.Append(new RunFonts { Ascii = "Consolas", HighAnsi = "Consolas", ComplexScript = "Consolas" });
            }

            if (part.IsBold || isBold)
            {
                properties.Append(new Bold());
            }

            if (part.IsItalic)
            {
                properties.Append(new Italic());
            }

            if (muted && part.Link is null)
            {
                properties.Append(new Color { Val = Muted });
            }

            var run = new Run(properties);
            var lines = part.Text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    run.Append(new Break());
                }

                run.Append(Text(lines[i]));
            }

            if (part.Link is { } address)
            {
                return new Hyperlink(run) { Id = main.AddHyperlinkRelationship(address, isExternal: true).Id };
            }

            return run;
        }

        private void Heading(string text, bool pageBreakBefore = false)
        {
            var properties = new ParagraphProperties(new ParagraphStyleId { Val = "Heading1" });
            if (pageBreakBefore)
            {
                properties.Append(new PageBreakBefore());
            }

            body.Append(new Paragraph(properties, TextRun(text)));
        }

        private static Paragraph Bullet(string text, string? detail, int depth, bool isBold = false)
        {
            var left = (depth + 1) * IndentPerLevel;
            var paragraph = new Paragraph(
                new ParagraphProperties(
                    new SpacingBetweenLines { After = "60" },
                    new Indentation { Left = left.ToString(), Hanging = "240" }),
                TextRun("•\t"),
                TextRun(ExportText.Line(text), isBold));
            if (!string.IsNullOrWhiteSpace(detail))
            {
                paragraph.Append(TextRun($": {ExportText.Line(detail)}", muted: true));
            }

            return paragraph;
        }

        private static Paragraph Paragraph(string text, string? style = null, bool muted = false, int indent = 0)
        {
            var properties = new ParagraphProperties();
            if (style is not null)
            {
                properties.Append(new ParagraphStyleId { Val = style });
            }

            if (indent > 0)
            {
                properties.Append(new Indentation { Left = indent.ToString() });
            }

            var paragraph = new Paragraph(properties);
            var lines = ExportText.Clean(text).Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    paragraph.Append(new Run(new Break()));
                }

                paragraph.Append(TextRun(lines[i], muted: muted));
            }

            return paragraph;
        }

        private static Run TextRun(string text, bool isBold = false, bool muted = false)
        {
            var run = new Run();
            if (isBold || muted)
            {
                var properties = new RunProperties();
                if (isBold)
                {
                    properties.Append(new Bold());
                }

                if (muted)
                {
                    properties.Append(new Color { Val = Muted });
                }

                run.Append(properties);
            }

            run.Append(Text(text));
            return run;
        }

        private static Text Text(string text) =>
            new(ExportText.Clean(text)) { Space = SpaceProcessingModeValues.Preserve };

        /// <summary>Paragraphs of a longer text, split on empty lines.</summary>
        private static string[] Paragraphs(string text) =>
            ExportText.Clean(text).Replace("\r\n", "\n")
                .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
