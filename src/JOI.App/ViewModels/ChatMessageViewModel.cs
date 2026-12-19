using JOI.Core.Models;

namespace JOI.App.ViewModels;

/// <summary>One chat bubble; Body is markdown source that grows while streaming.</summary>
public sealed class ChatMessageViewModel : ObservableObject
{
    private string _body;

    public ChatMessageViewModel(ChatMessage message)
    {
        Role = message.Role;
        _body = message.Content;
        TimeText = message.CreatedAt.ToLocalTime().ToString("HH:mm");
    }

    public ChatMessageViewModel(Role role, string body)
    {
        Role = role;
        _body = body;
        TimeText = DateTimeOffset.Now.ToString("HH:mm");
    }

    public Role Role { get; }
    public bool IsUser => Role == Role.User;
    public string TimeText { get; }

    public string Body
    {
        get => _body;
        set => SetProperty(ref _body, value);
    }

    public void Append(string delta)
    {
        _body += delta;
        OnPropertyChanged(nameof(Body));
    }
}
