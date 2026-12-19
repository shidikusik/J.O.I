# J.O.I user guide

## First launch

1. The **welcome wizard** opens automatically the first time.
2. **API key** — paste your `nvapi-…` key from <https://build.nvidia.com>
   (API Keys → Generate) and press **Verify key**. The key is encrypted with
   Windows DPAPI for your Windows account only.
3. **Model** — pick one of the suggestions (the list is fetched live when the
   endpoint allows it) or type any model id available to your key, e.g.
   `meta/llama-3.1-70b-instruct`.
4. **Start talking.**

If you ever skip the key, the chat shows a setup banner instead of failing
silently — open Settings (⚙) at any time.

## Daily use

| Action | How |
|---|---|
| New conversation | **＋ New** in the sidebar |
| Search | sidebar search box (titles + message text) |
| Rename / delete | buttons above the conversation list |
| Stop a reply | **■ Stop** while JOI is writing |
| Microphone | **🎤 Mic** button, or `Ctrl+Alt+M` — speak, JOI fills the input box |
| Spoken replies | tick **Voice replies** above the chat |
| Show / hide window | `Ctrl+Alt+J`, tray click, or tray double-click |
| Always on top | 📌 in the title bar |
| Compact mode | 🗕 in the title bar (small floating window) |
| Settings | ⚙ button (title bar area) — key, model, voice, memory, database |

## How memory works

After each reply JOI quietly:

1. **Extracts** up to six memories from the latest messages (facts, preferences,
   goals, habits, events, projects, …).
2. **Deduplicates** — an identical statement is stored once.
3. **Resolves contradictions** — if the user corrects something about the same
   subject, the new statement replaces the old one.
4. **Summarizes** long conversations (every 24 messages) so old context stays
   available without bloating the prompt.

On the next chat, the most relevant memories (keyword × importance × recency)
enter the system prompt, together with a relationship context and the earlier
conversation summary — all inside a fixed token budget.

**Erasing memories** (Settings → Long-term memory) always creates a database
backup first and asks for confirmation.

## Where your data lives

```
%LOCALAPPDATA%\JOI\
  data\joi.db          chats, memories, settings
  data\backups\        automatic pre-migration backups
  logs\joi.log         application log (never contains your API key)
```

## Troubleshooting

| Symptom | Fix |
|---|---|
| “API key is missing” banner | Settings → paste key → **Save & verify** |
| “401 / unauthorized” | Regenerate the key on build.nvidia.com; the old one may be revoked |
| “429 / rate limited” | Wait a moment — JOI already retries transient errors with backoff |
| Model not found | Settings → **Fetch available models**, or type the exact model id |
| No microphone | Windows Settings → Privacy → Microphone; ensure a recognizer language is installed |
| No voices for replies | Windows Settings → Time & Language → Speech → manage voices |
| Chat feels amnesiac | Settings → run an integrity check; check the memory count |

The integration test suite (`tests/JOI.IntegrationTests`) doubles as a
connectivity diagnostic: set `JOI_NIM_API_KEY` and run it.
