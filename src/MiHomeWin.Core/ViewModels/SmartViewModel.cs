using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeWin.Core.Models;
using MiHomeWin.Core.Services;

namespace MiHomeWin.Core.ViewModels;

public partial class SmartViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly ISmartHomeDataService _dataService;

    public ObservableCollection<SmartScene> Scenes { get; } = [];
    public ObservableCollection<AutomationRule> Automations { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingScenes))]
    private bool _isShowingAutomations = true;

    [ObservableProperty]
    private SmartScene? _selectedScene;

    [ObservableProperty]
    private AutomationRule? _selectedAutomation;

    public bool IsShowingScenes => !IsShowingAutomations;

    public event EventHandler? DatasetLoaded;

    public SmartViewModel(ShellViewModel shell, ISmartHomeDataService dataService)
    {
        _shell = shell;
        _dataService = dataService;
    }

    public void LoadDataset(HomeDataset dataset)
    {
        Scenes.Clear();
        foreach (var scene in dataset.Scenes)
        {
            Scenes.Add(scene);
        }

        Automations.Clear();
        foreach (var rule in dataset.Automations)
        {
            Automations.Add(rule);
        }

        SelectedScene = Scenes.FirstOrDefault();
        SelectedAutomation = Automations.FirstOrDefault();
        DatasetLoaded?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public void SwitchToAutomations() => IsShowingAutomations = true;

    [RelayCommand]
    public void SwitchToScenes() => IsShowingAutomations = false;

    [RelayCommand]
    public void RunSelectedScene()
    {
        if (SelectedScene is null) return;
        _shell.HomeVm.ExecuteScene(SelectedScene);
    }

    [RelayCommand]
    public void SimulateSelectedAutomation()
    {
        if (SelectedAutomation is null) return;
        var count = _dataService.ApplyActions(SelectedAutomation.Actions, _shell.HomeVm.AllDevices);
        SelectedAutomation.LastTriggeredText = $"刚刚手动模拟 ({DateTime.Now:HH:mm})";
        _shell.RefreshAllCounts();
        _shell.RecordActivity(ActivityCategory.Scene, $"模拟触发「{SelectedAutomation.Name}」", $"已执行 {count} 台设备动作", "全屋", "Climate");
        _shell.ShowToast($"已模拟触发「{SelectedAutomation.Name}」({count} 台设备已响应)");
    }

    public void NotifyAutomationToggled(AutomationRule rule)
    {
        _shell.RecordActivity(
            ActivityCategory.Scene,
            $"{(rule.IsEnabled ? "启用" : "停用")}自动化「{rule.Name}」",
            rule.Summary,
            "全屋",
            "MiGreen");
        _shell.ShowToast($"自动化「{rule.Name}」{(rule.IsEnabled ? "已开启" : "已暂停")}");
    }
}
