namespace JOI.Data;

/// <summary>Versioned schema. Each migration id is a complete SQL script.</summary>
public static class Schema
{
    public static string MigrationSql(int version) => version switch
    {
        1 => V1,
        _ => throw new ArgumentOutOfRangeException(nameof(version), $"Unknown schema version {version}")
    };

    private const string V1 = """
CREATE TABLE IF NOT EXISTS Conversations (
    Id              TEXT PRIMARY KEY NOT NULL,
    Title           TEXT NOT NULL,
    CreatedAt       TEXT NOT NULL,
    UpdatedAt       TEXT NOT NULL,
    LastMessageAt   TEXT NULL,
    MessageCount    INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS Messages (
    Id              TEXT PRIMARY KEY NOT NULL,
    ConversationId  TEXT NOT NULL,
    Role            INTEGER NOT NULL,
    Content         TEXT NOT NULL,
    CreatedAt       TEXT NOT NULL,
    TokenEstimate   INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY (ConversationId) REFERENCES Conversations(Id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_messages_conversation_created ON Messages(ConversationId, CreatedAt);
CREATE INDEX IF NOT EXISTS idx_messages_content ON Messages(Content);

CREATE TABLE IF NOT EXISTS Memories (
    Id                      TEXT PRIMARY KEY NOT NULL,
    Category                TEXT NOT NULL,
    Subject                 TEXT NOT NULL DEFAULT '',
    Content                 TEXT NOT NULL,
    Importance              INTEGER NOT NULL DEFAULT 5,
    CreatedAt               TEXT NOT NULL,
    UpdatedAt               TEXT NOT NULL,
    SourceConversationId    TEXT NULL,
    IsDeleted               INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_memories_category_importance ON Memories(Category, Importance DESC);
CREATE INDEX IF NOT EXISTS idx_memories_updated ON Memories(UpdatedAt DESC);
CREATE INDEX IF NOT EXISTS idx_memories_subject ON Memories(Category, Subject);
CREATE INDEX IF NOT EXISTS idx_memories_content ON Memories(Content);

CREATE TABLE IF NOT EXISTS MemoryCategories (
    Name            TEXT PRIMARY KEY NOT NULL,
    Description     TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS ConversationSummaries (
    ConversationId  TEXT PRIMARY KEY NOT NULL,
    Summary         TEXT NOT NULL,
    UpdatedAt       TEXT NOT NULL,
    TokenEstimate   INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY (ConversationId) REFERENCES Conversations(Id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS UserPreferences (
    Key             TEXT PRIMARY KEY NOT NULL,
    Value           TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS AppSettings (
    Key             TEXT PRIMARY KEY NOT NULL,
    Value           TEXT NOT NULL,
    UpdatedAt       TEXT NOT NULL
);

INSERT OR IGNORE INTO MemoryCategories(Name, Description) VALUES
    ('interest', 'Things the user enjoys'),
    ('preference', 'Likes, dislikes, habits of choice'),
    ('goal', 'What the user is working towards'),
    ('habit', 'Recurring routines'),
    ('fact', 'Durable facts about the user'),
    ('event', 'Important events in the user''s life'),
    ('project', 'Ongoing projects'),
    ('communication_style', 'How the user prefers to talk'),
    ('open_question', 'Threads left open in earlier conversations');
""";
}
