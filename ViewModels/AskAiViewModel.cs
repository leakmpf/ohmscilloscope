using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Models;
using ohmscilloscope.Services;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// The Ask AI menu: a chat with the scope assistant. The assistant answers with a video that
/// ships with the app, because the scope's WiFi has no internet.
/// </summary>
public partial class AskAiViewModel : ObservableObject
{
    /// <summary>The answer video in <c>Resources/Raw</c>.</summary>
    public const string AnswerFileName = "AskAI.mp4";

    private const string GreetingText = "Hi, I am your scope assistant. Ask me anything about your signal!";
    private const string AnswerText   = "Great question! I found the perfect answer for you.";
    private const string NoAnswerText = "Sorry, I could not show you the answer.";

    private readonly IFileLauncher _fileLauncher;

    // -------------------------------------------------------------------------
    // Bindable state (source-generated properties)
    // -------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string entryText = "";

    // -------------------------------------------------------------------------
    // Models and derived state
    // -------------------------------------------------------------------------

    /// <summary>The conversation, oldest first.</summary>
    public ObservableCollection<AskAiMessage> Messages { get; } = [new(GreetingText, IsFromUser: false)];

    public AskAiViewModel(IFileLauncher fileLauncher)
    {
        _fileLauncher = fileLauncher;
    }

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    private bool CanSend() => !string.IsNullOrWhiteSpace(EntryText);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        Messages.Add(new(EntryText.Trim(), IsFromUser: true));
        EntryText = "";
        Messages.Add(new(AnswerText, IsFromUser: false));

        if (!await _fileLauncher.OpenPackageFileAsync(AnswerFileName))
            Messages.Add(new(NoAnswerText, IsFromUser: false));
    }
}
