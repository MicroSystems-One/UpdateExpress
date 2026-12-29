namespace UpdateExpress.Services.Pdf;

/// <summary>
/// Splits report prose so a PDF page break does not cut one sentence in half.
/// </summary>
internal static class PdfSentenceLayout
{
    internal static IReadOnlyList<string> Split(string? text)
    {
        string remaining = (text ?? "").Replace('\n', ' ').Trim();
        var sentences = new List<string>();
        if (remaining.Length == 0)
            return sentences;

        int start = 0;
        for (int i = 0; i < remaining.Length; i++)
        {
            char c = remaining[i];
            if (c is not ('.' or '!' or '?'))
                continue;
            bool end = i == remaining.Length - 1;
            bool nextSpace = !end && char.IsWhiteSpace(remaining[i + 1]);
            if (!end && !nextSpace)
                continue;
            string sentence = remaining[start..(i + 1)].Trim();
            if (sentence.Length > 0)
                sentences.Add(sentence);
            start = i + 1;
        }

        if (start < remaining.Length)
        {
            string tail = remaining[start..].Trim();
            if (tail.Length > 0)
                sentences.Add(tail);
        }

        return sentences;
    }
}
