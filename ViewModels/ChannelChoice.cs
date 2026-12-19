using CommunityToolkit.Mvvm.ComponentModel;

namespace ohmscilloscope.ViewModels;

/// <summary>One button of a channel selector: the channel and whether it is the selected one.</summary>
public partial class ChannelChoice : ObservableObject
{
    [ObservableProperty]
    private bool isSelected;

    public ChannelChoice(ChannelViewModel channel)
    {
        Channel = channel;
    }

    public ChannelViewModel Channel { get; }
}
