using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// Base of the cursor and measure menus: both work on one source channel, chosen by tapping
/// its badge or one of the <see cref="Choices"/> buttons. Like the trigger source, only a
/// visible channel can be the source.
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
        Choices  = channels.Select(channel => new ChannelChoice(channel)).ToArray();
        UpdateChoices();
    }

    public ChannelViewModel SelectedChannel => Channels[Math.Clamp(ChannelIndex, 0, Channels.Count - 1)];

    protected DisplaySettings Display { get; }
    protected IReadOnlyList<ChannelViewModel> Channels { get; }

    /// <summary>One selector button per channel; the selected one is the source.</summary>
    public IReadOnlyList<ChannelChoice> Choices { get; }

    /// <summary>
    /// Moves the source off a hidden channel onto a visible one. With all channels hidden
    /// it stays where it is, and its badge shows that channel greyed out.
    /// </summary>
    public void EnsureVisibleChannel()
    {
        if (!SelectedChannel.IsVisible)
            CycleChannel();
    }

    partial void OnChannelIndexChanged(int value)
    {
        UpdateChoices();
        OnSourceChanged();
    }

    /// <summary>Called after the source channel changed.</summary>
    protected abstract void OnSourceChanged();

    [RelayCommand]
    private void CycleChannel() =>
        ChannelIndex = ChannelViewModel.NextVisibleIndex(Channels, ChannelIndex) ?? ChannelIndex;

    /// <summary>Makes <paramref name="channelIndex"/> the source; a hidden channel is ignored.</summary>
    [RelayCommand]
    private void SelectChannel(int channelIndex)
    {
        if (channelIndex >= 0 && channelIndex < Channels.Count && Channels[channelIndex].IsVisible)
            ChannelIndex = channelIndex;
    }

    private void UpdateChoices()
    {
        for (int index = 0; index < Choices.Count; index++)
            Choices[index].IsSelected = index == ChannelIndex;
    }
}
