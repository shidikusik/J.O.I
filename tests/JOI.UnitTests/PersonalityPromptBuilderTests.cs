using JOI.Core.Models;
using JOI.Core.Personality;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class PersonalityPromptBuilderTests
{
    [Test]
    public void Base_prompt_alone_contains_character()
    {
        var pb = new PersonalityPromptBuilder();
        var prompt = pb.Build();
        Assert.True(prompt.Length > 200, "base prompt is substantial");
        Assert.Contains("JOI", prompt);
    }

    [Test]
    public void Memories_relationship_and_summary_are_appended()
    {
        var pb = new PersonalityPromptBuilder();
        var memories = new List<MemoryEntry>
        {
            new() { Content = "User has a dog named Rex", Category = MemoryCategory.Fact, Subject = "dog", Importance = 8 }
        };
        var prompt = pb.Build(memories, "You have talked 3 times.", "Earlier they discussed travel plans.");
        Assert.Contains("What you already know about the user", prompt);
        Assert.Contains("Rex", prompt);
        Assert.Contains("Relationship context", prompt);
        Assert.Contains("travel plans", prompt);
        Assert.Contains("(subject: dog)", prompt);
    }

    [Test]
    public void Only_first_eight_memories_enter_the_prompt()
    {
        var pb = new PersonalityPromptBuilder();
        var memories = Enumerable.Range(1, 20)
            .Select(i => new MemoryEntry { Content = $"fact-{i}", Category = MemoryCategory.Fact, Importance = 5 })
            .ToList();
        var prompt = pb.Build(memories, null, null);
        Assert.Contains("fact-1", prompt);
        Assert.Contains("fact-8", prompt);
        Assert.False(prompt.Contains("fact-9"), "ninth memory excluded");
    }

    [Test]
    public void TrimMiddle_cuts_the_middle_of_long_text()
    {
        var text = new string('x', 500) + "MIDDLE-MARKER" + new string('y', 500);
        var trimmed = PersonalityPromptBuilder.TrimMiddle(text, 200);
        Assert.True(trimmed.Length < 260, $"trimmed length {trimmed.Length}");
        Assert.False(trimmed.Contains("MIDDLE-MARKER"), "middle removed");
        Assert.Contains("…", trimmed);
    }

    [Test]
    public void Long_summary_is_trimmed_in_build()
    {
        var pb = new PersonalityPromptBuilder();
        var huge = new string('z', 5000);
        var prompt = pb.Build(null, null, huge);
        Assert.True(prompt.Length < 6500, $"prompt length {prompt.Length}");
    }
}
