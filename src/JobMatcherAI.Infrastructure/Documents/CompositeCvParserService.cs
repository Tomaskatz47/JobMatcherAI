using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using JobMatcherAI.Application.Common.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace JobMatcherAI.Infrastructure.Documents;

public sealed class CompositeCvParserService : ICvParserService
{
    public async Task<string> ExtractTextAsync(
        Stream fileStream,
        string fileName,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fileStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not (".pdf" or ".docx"))
        {
            throw new NotSupportedException(
                $"El formato de archivo '{extension}' no está soportado. Solo se admiten archivos .pdf y .docx.");
        }

        await using var buffer = new MemoryStream();
        await fileStream.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        return extension switch
        {
            ".pdf" => ExtractPdfText(buffer, ct),
            ".docx" => ExtractDocxText(buffer, ct),
            _ => throw new NotSupportedException($"Extensión no soportada: {extension}")
        };
    }

    private static string ExtractPdfText(Stream stream, CancellationToken ct)
    {
        using var document = PdfDocument.Open(stream);
        var pageTexts = new List<string>();

        foreach (var page in document.GetPages())
        {
            ct.ThrowIfCancellationRequested();

            var words = page.GetWords().ToList();
            if (words.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(page.Text))
                {
                    pageTexts.Add(page.Text.Trim());
                }

                continue;
            }

            var pageText = ReconstructPageLines(words);
            if (!string.IsNullOrWhiteSpace(pageText))
            {
                pageTexts.Add(pageText);
            }
        }

        return string.Join("\n\n", pageTexts).Trim();
    }

    private static string ReconstructPageLines(List<Word> words)
    {
        var sortedByVertical = words
            .OrderByDescending(w => (w.BoundingBox.Top + w.BoundingBox.Bottom) * 0.5)
            .ThenBy(w => w.BoundingBox.Left)
            .ToList();

        var lines = new List<PdfLineBucket>();

        foreach (var word in sortedByVertical)
        {
            var centerY = (word.BoundingBox.Top + word.BoundingBox.Bottom) * 0.5;
            var height = Math.Max(1.0, word.BoundingBox.Height);

            PdfLineBucket? matchingLine = null;
            var bestDelta = double.MaxValue;

            foreach (var line in lines)
            {
                var tolerance = Math.Max(3.5, Math.Max(line.AverageHeight, height) * 0.55);
                var delta = Math.Abs(line.CenterY - centerY);
                if (delta <= tolerance && delta < bestDelta)
                {
                    matchingLine = line;
                    bestDelta = delta;
                }
            }

            if (matchingLine is not null)
            {
                matchingLine.Add(word, centerY, height);
            }
            else
            {
                lines.Add(new PdfLineBucket(word, centerY, height));
            }
        }

        var orderedLines = lines
            .OrderByDescending(l => l.CenterY)
            .ToList();

        var sb = new StringBuilder();
        PdfLineBucket? previousLine = null;

        foreach (var line in orderedLines)
        {
            var lineText = string.Join(
                " ",
                line.Words
                    .OrderBy(w => w.BoundingBox.Left)
                    .Select(w => w.Text)
                    .Where(t => !string.IsNullOrWhiteSpace(t)));

            if (string.IsNullOrWhiteSpace(lineText))
            {
                continue;
            }

            if (previousLine is not null)
            {
                var verticalGap = previousLine.CenterY - line.CenterY;
                sb.Append(verticalGap > previousLine.AverageHeight * 1.8 ? "\n\n" : "\n");
            }

            sb.Append(lineText);
            previousLine = line;
        }

        return sb.ToString();
    }

    private static string ExtractDocxText(Stream stream, CancellationToken ct)
    {
        using var document = WordprocessingDocument.Open(stream, isEditable: false);
        var body = document.MainDocumentPart?.Document?.Body;
        if (body is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var previousWasBlank = true;

        foreach (var paragraph in body.Descendants<Paragraph>())
        {
            ct.ThrowIfCancellationRequested();

            var paragraphBuilder = new StringBuilder();
            foreach (var element in paragraph.Descendants())
            {
                switch (element)
                {
                    case Text text:
                        paragraphBuilder.Append(text.Text);
                        break;
                    case Break:
                        paragraphBuilder.Append('\n');
                        break;
                    case TabChar:
                        paragraphBuilder.Append('\t');
                        break;
                }
            }

            var paragraphText = paragraphBuilder.ToString().Trim();
            if (string.IsNullOrEmpty(paragraphText))
            {
                if (!previousWasBlank && sb.Length > 0)
                {
                    sb.Append('\n');
                    previousWasBlank = true;
                }

                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            sb.Append(paragraphText);
            previousWasBlank = false;
        }

        return sb.ToString().Trim();
    }

    private sealed class PdfLineBucket
    {
        private double _sumCenterY;
        private double _sumHeight;

        public PdfLineBucket(Word firstWord, double centerY, double height)
        {
            Words.Add(firstWord);
            _sumCenterY = centerY;
            _sumHeight = height;
        }

        public List<Word> Words { get; } = [];

        public double CenterY => _sumCenterY / Words.Count;

        public double AverageHeight => _sumHeight / Words.Count;

        public void Add(Word word, double centerY, double height)
        {
            Words.Add(word);
            _sumCenterY += centerY;
            _sumHeight += height;
        }
    }
}
