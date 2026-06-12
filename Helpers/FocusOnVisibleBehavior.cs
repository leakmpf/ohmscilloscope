using System.ComponentModel;

namespace ohmscilloscope.Helpers;

/// <summary>
/// Focuses an Entry as soon as it becomes visible. Used for the tap-to-edit
/// value displays, whose Entries sit inside DataTemplates where the
/// code-behind cannot reach them by x:Name.
/// </summary>
public class FocusOnVisibleBehavior : Behavior<Entry>
{
    protected override void OnAttachedTo(Entry entry)
    {
        base.OnAttachedTo(entry);
        entry.PropertyChanged += OnEntryPropertyChanged;
    }

    protected override void OnDetachingFrom(Entry entry)
    {
        entry.PropertyChanged -= OnEntryPropertyChanged;
        base.OnDetachingFrom(entry);
    }

    private static void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Entry.IsVisible) && sender is Entry { IsVisible: true } entry)
            entry.Dispatcher.Dispatch(() => entry.Focus());
    }
}
