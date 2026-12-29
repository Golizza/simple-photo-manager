using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// The files of one shooting day in the grid of the import screen, with a check box for the whole day.
/// </summary>
public sealed partial class ImportDayGroup : ObservableObject
{
    private readonly Action<ImportDayGroup, bool> _setAll;

    /// <summary>
    /// Creates the group of one day.
    /// </summary>
    /// <param name="title">The date shown as the heading, for example "21/12/2026".</param>
    /// <param name="items">The cells of the day, in the order shown.</param>
    /// <param name="setAll">Called with <see langword="true"/> to tick or <see langword="false"/> to untick every cell of the day.</param>
    internal ImportDayGroup(string title, IReadOnlyList<ImportPhotoCell> items, Action<ImportDayGroup, bool> setAll)
    {
        Title = title;
        Items = items;
        CountText = string.Format(CultureInfo.CurrentCulture, Strings.Import_DayCount, items.Count);
        _setAll = setAll;
    }

    /// <summary>
    /// Gets the date shown as the heading.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the number of files of the day in words.
    /// </summary>
    public string CountText { get; }

    /// <summary>
    /// Gets the cells of the day.
    /// </summary>
    public IReadOnlyList<ImportPhotoCell> Items { get; }

    /// <summary>
    /// Gets or sets the state of the day check box: <see langword="true"/> when every cell is ticked,
    /// <see langword="false"/> when none is, <see langword="null"/> when some are. Setting it ticks every cell
    /// unless every cell is already ticked, in which case it unticks every cell.
    /// </summary>
    public bool? IsChecked
    {
        get
        {
            var selected = Items.Count(cell => cell.IsSelected);
            if (selected == 0)
            {
                return false;
            }

            return selected == Items.Count ? true : null;
        }
        set
        {
            // The value from the check box is ignored on purpose: a click on a partly ticked day ticks the whole day.
            _setAll(this, IsChecked != true);
            Refresh();
        }
    }

    /// <summary>
    /// Tells the view that the state of the day check box may have changed.
    /// </summary>
    internal void Refresh() => OnPropertyChanged(nameof(IsChecked));
}
