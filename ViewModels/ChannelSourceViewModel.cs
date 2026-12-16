using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// Base of the cursor and measure menus: both work on one source channel, chosen by tapping
/// its badge. Like the trigger source, only a visible channel can be the source.
/// </summary>
public abstract partial class ChannelSourceViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedChannel))]
    private int channelIndex;

    protected ChannelSourceViewModel(DisplaySettings display, IReadOnlyList<ChannelViewModel> channels)
    {
        Display  = display;
        Channels = channels;
    }

    public ChannelViewModel SelectedChannel => Channels[Math.Clamp(ChannelIndex, 0, Channels.Count - 1)];

    protected DisplaySettings Display { get; }
    protected IReadOnlyList<ChannelViewModel> Channels { get; }

    /// <summary>
    /// Moves the source off a hidden channel onto a visible one. With all channels hidden
    /// it stays where it is, and its badge shows that channel greyed out.
    /// </summary>
    public void EnsureVisibleChannel()
    {
        if (!SelectedChannel.IsVisible)
            CycleChannel();
    }

    partial void OnChannelIndexChanged(int value) => OnSourceChanged();

    /// <summary>Called after the source channel changed.</summary>
    protected abstract void OnSourceChanged();

    [RelayCommand]
    private void CycleChannel() =>
        ChannelIndex = ChannelViewModel.NextVisibleIndex(Channels, ChannelIndex) ?? ChannelIndex;
}
