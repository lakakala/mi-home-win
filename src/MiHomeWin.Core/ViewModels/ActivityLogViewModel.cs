using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;

namespace MiHomeWin.Core.ViewModels;

public partial class ActivityLogViewModel : ObservableObject
{
    private readonly List<ActivityLogEntry> _allEntries = [];

    public ObservableCollection<ActivityLogEntry> FilteredEntries { get; } = [];

    [ObservableProperty]
    private ActivityCategory _selectedCategory = ActivityCategory.All;

    [ObservableProperty]
    private int _totalCount;

    public event EventHandler? EntriesUpdated;

    public void LoadInitialLogs(IEnumerable<ActivityLogEntry> entries)
    {
        _allEntries.Clear();
        _allEntries.AddRange(entries.OrderByDescending(e => e.Timestamp));
        RefreshFilter();
    }

    public void AddEntry(ActivityLogEntry entry)
    {
        _allEntries.Insert(0, entry);
        RefreshFilter();
    }

    [RelayCommand]
    public void SelectCategory(ActivityCategory category)
    {
        SelectedCategory = category;
    }

    [RelayCommand]
    public void ClearLogs()
    {
        _allEntries.Clear();
        RefreshFilter();
    }

    private void RefreshFilter()
    {
        FilteredEntries.Clear();
        var items = SelectedCategory == ActivityCategory.All
            ? _allEntries
            : _allEntries.Where(e => e.Category == SelectedCategory);

        foreach (var item in items)
        {
            FilteredEntries.Add(item);
        }

        TotalCount = _allEntries.Count;
        EntriesUpdated?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedCategoryChanged(ActivityCategory value) => RefreshFilter();
}
