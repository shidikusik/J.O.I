using System.Globalization;
using System.Text;

namespace JOI.Core.Util;

/// <summary>Shared text tokenization for memory retrieval and search.</summary>
public static class TextNormalizer
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "and", "or", "but", "of", "to", "in", "on", "at", "for", "with",
        "is", "are", "was", "were", "be", "been", "am", "it", "this", "that", "these", "those",
        "i", "you", "he", "she", "we", "they", "me", "him", "her", "us", "them", "my", "your",
        "his", "its", "our", "their", "as", "by", "from", "so", "if", "then", "than", "too",
        "very", "can", "will", "just", "do", "does", "did", "not", "no", "yes", "have", "has",
        "had", "what", "when", "where", "who", "how", "why", "about", "into", "out", "up", "down",
        "и", "в", "на", "с", "по", "для", "от", "до", "из", "к", "о", "об", "что", "как", "это",
        "я", "ты", "он", "она", "мы", "вы", "они", "мне", "тебе", "ему", "ей", "нам", "вам", "им",
        "мой", "твой", "его", "её", "наш", "ваш", "их", "не", "да", "нет", "бы", "же", "ли", "а"
    };

    /// <summary>Splits text into normalized word tokens, dropping stopwords and punctuation.</summary>
    public static IReadOnlyList<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        var normalized = text.Normalize(NormalizationForm.FormKD);
        var result = new List<string>();
        var current = new StringBuilder();

        void Flush()
        {
            if (current.Length == 0) return;
            var word = current.ToString().ToLowerInvariant();
            current.Clear();
            if (word.Length < 2 || StopWords.Contains(word)) return;
            result.Add(word);
        }

        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '\'')
            {
                current.Append(ch);
            }
            else
            {
                Flush();
            }
        }
        Flush();
        return result;
    }

    /// <summary>Case/diacritic-insensitive key used to deduplicate memories.</summary>
    public static string MemoryKey(string category, string subject, string content)
    {
        var key = (category + "|" + subject + "|" + content).ToLowerInvariant().Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(key.Length);
        foreach (var ch in key)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string NormalizeSearch(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormKD);
}
