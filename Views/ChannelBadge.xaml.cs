using System.Windows.Input;
using ohmscilloscope.ViewModels;

namespace ohmscilloscope.Views;

/// <summary>
/// Round button with the channel number in the channel's color, filled while the channel
/// is visible. Used in the channel list and for the trigger, X and Y channel selectors.
/// </summary>
public partial class ChannelBadge : ContentView
{
    public static readonly BindableProperty ChannelProperty = BindableProperty.Create(
        nameof(Channel),
        typeof(ChannelViewModel),
        typeof(ChannelBadge),
        propertyChanged: (bindable, _, newValue) => ((ChannelBadge)bindable).Badge.BindingContext = newValue);

    public static readonly BindableProperty CommandProperty = BindableProperty.Create(
        nameof(Command),
        typeof(ICommand),
        typeof(ChannelBadge),
        propertyChanged: (bindable, _, newValue) => ((ChannelBadge)bindable).TapRecognizer.Command = (ICommand?)newValue);

    public ChannelBadge()
    {
        InitializeComponent();
    }

    /// <summary>The channel shown; the badge's content binds to it.</summary>
    public ChannelViewModel? Channel
    {
        get => (ChannelViewModel?)GetValue(ChannelProperty);
        set => SetValue(ChannelProperty, value);
    }

    /// <summary>Executed when the badge is tapped.</summary>
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }
}
