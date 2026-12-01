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
        if (Automations.Count == 0 && Scenes.Count > 0)
        {
            IsShowingAutomations = false;
        }
        DatasetLoaded?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        Scenes.Clear();
        Automations.Clear();
        SelectedScene = null;
        SelectedAutomation = null;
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
    public void TriggerSelectedAutomation()
    {
        if (SelectedAutomation is null) return;
        _ = TriggerSelectedAutomationAsync(SelectedAutomation);
    }

    public async Task<bool> TriggerSelectedAutomationAsync(AutomationRule rule, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rule.Id)) return false;

        try
        {
            var scene = new SmartScene { Id = rule.Id, Name = rule.Name, Subtitle = rule.Summary };
            var ok = await _dataService.ExecuteSceneAsync(scene, cancellationToken);
            if (ok)
            {
                rule.LastTriggeredText = $"刚刚手动触发 ({DateTime.Now:HH:mm})";
                _shell.RecordActivity(ActivityCategory.Scene, $"已触发云端自动化「{rule.Name}」", rule.Summary, "全屋", "Climate");
                _shell.ShowToast($"已向米家云端下发「{rule.Name}」");
            }
            else
            {
                _shell.ShowToast($"自动化「{rule.Name}」为条件触发规则，无法直接手动执行");
            }
            return ok;
        }
        catch (Exception ex)
        {
            _shell.ShowToast($"触发自动化失败：{ex.Message}");
            return false;
        }
    }

    public void NotifyAutomationToggled(AutomationRule rule)
    {
        _shell.RecordActivity(
            ActivityCategory.Scene,
            $"自动化「{rule.Name}」状态更新",
            rule.StatusBadge,
            "全屋",
            "MiGreen");
        _shell.ShowToast($"云端自动化启停请在手机米家 App 中持久化修改");
    }
}
