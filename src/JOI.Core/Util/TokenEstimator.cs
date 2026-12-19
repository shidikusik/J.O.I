namespace JOI.Core.Util;

/// <summary>
/// Cheap token estimate used for context budgeting.
/// Not a real tokenizer: approximately chars/4 with a floor per word,
/// good enough to keep requests inside model context windows.
/// </summary>
public static class TokenEstimator
{
    public static int Estimate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var words = 0;
        var inWord = false;
        foreach (var ch in text)
        {
            var isWord = char.IsLetterOrDigit(ch) || ch == '_' || ch == '\'';
            if (isWord && !inWord) words++;
            inWord = isWord;
        }
        var byChars = text.Length / 4 + 1;
        var byWords = words * 13 / 10 + 1;
        return Math.Max(byChars, byWords);
    }
}
