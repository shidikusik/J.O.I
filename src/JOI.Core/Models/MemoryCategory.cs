namespace JOI.Core.Models;

/// <summary>Well-known memory categories. The extractor may only use these values.</summary>
public static class MemoryCategory
{
    public const string Interest = "interest";
    public const string Preference = "preference";
    public const string Goal = "goal";
    public const string Habit = "habit";
    public const string Fact = "fact";
    public const string Event = "event";
    public const string Project = "project";
    public const string CommunicationStyle = "communication_style";
    public const string OpenQuestion = "open_question";

    public static readonly IReadOnlyList<string> All =
    [
        Interest, Preference, Goal, Habit, Fact, Event, Project, CommunicationStyle, OpenQuestion
    ];

    public static bool IsValid(string? category) =>
        !string.IsNullOrWhiteSpace(category) && All.Contains(category.Trim().ToLowerInvariant());
}
