namespace JOI.Memory.Internal;

/// <summary>Fixed prompt for the memory-extraction model call.</summary>
internal static class ExtractionPrompt
{
    public const string System = """
You are the memory subsystem of a personal AI companion. You read a slice of a conversation and extract durable facts about the USER.

Return ONLY a JSON array (no prose, no code fences). Each element:
{"category":"<one of: interest|preference|goal|habit|fact|event|project|communication_style|open_question>","subject":"<short topic, e.g. 'user's cat' or 'thesis'>","content":"<one sentence, third person about the user, e.g. 'The user has a cat named Murka'>","importance":<1-10>}

Rules:
- Extract only information that will still matter in weeks: identity, relationships, preferences, goals, ongoing projects, habits, important events, recurring topics, communication style, questions left open.
- Do NOT extract one-off details: what they ate, transient mood, single messages, facts about other people unless tied to the user.
- If the user corrects earlier information, extract the corrected version only.
- importance: 8-10 core identity/relationship/goal facts; 5-7 useful preferences and ongoing projects; 1-4 minor durable details.
- Maximum 6 items. If nothing durable is present, return [].
- Write content in the same language the user used in the conversation.
""";

    public static string User(IReadOnlyList<string> recentMessages)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Conversation excerpt:");
        foreach (var line in recentMessages)
        {
            sb.AppendLine(line);
        }
        return sb.ToString();
    }
}
