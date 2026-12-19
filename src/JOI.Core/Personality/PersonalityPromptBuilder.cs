using System.Text;
using JOI.Core.Models;

namespace JOI.Core.Personality;

/// <summary>Builds the final system prompt: permanent character + dynamic context.</summary>
public sealed class PersonalityPromptBuilder
{
    public const int MaxMemoriesInPrompt = 8;
    public const int MaxRelationshipChars = 700;
    public const int MaxSummaryChars = 1200;

    /// <summary>Character block. Overridable for tests.</summary>
    public string BasePrompt { get; set; } = PersonalityPrompt.Base;

    public string Build(
        IReadOnlyList<MemoryEntry>? memories = null,
        string? relationshipContext = null,
        string? conversationSummary = null)
    {
        var sb = new StringBuilder(BasePrompt.Trim());

        if (memories is { Count: > 0 })
        {
            sb.AppendLine();
            sb.AppendLine("## What you already know about the user");
            var taken = 0;
            foreach (var m in memories)
            {
                if (m.IsDeleted || string.IsNullOrWhiteSpace(m.Content)) continue;
                sb.Append("- ");
                sb.Append(m.Content.Trim());
                if (!string.IsNullOrWhiteSpace(m.Subject))
                {
                    sb.Append(" (subject: ").Append(m.Subject.Trim()).Append(')');
                }
                sb.Append(" [").Append(m.Category).Append(", importance ").Append(m.Importance).Append(']').AppendLine();
                if (++taken >= MaxMemoriesInPrompt) break;
            }
        }

        if (!string.IsNullOrWhiteSpace(relationshipContext))
        {
            sb.AppendLine();
            sb.AppendLine("## Relationship context");
            sb.AppendLine(relationshipContext.Trim());
        }

        if (!string.IsNullOrWhiteSpace(conversationSummary))
        {
            sb.AppendLine();
            sb.AppendLine("## Earlier context of this conversation");
            sb.AppendLine(TrimMiddle(conversationSummary.Trim(), MaxSummaryChars));
        }

        return sb.ToString();
    }

    /// <summary>Keeps head and tail of a long text, cutting the middle.</summary>
    internal static string TrimMiddle(string text, int maxChars)
    {
        if (text.Length <= maxChars) return text;
        var head = text[..(maxChars * 2 / 3)];
        var tail = text[^(maxChars - head.Length - 20)..];
        return head + "\n…\n" + tail;
    }
}
