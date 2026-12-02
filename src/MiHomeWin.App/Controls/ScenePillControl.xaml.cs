using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MiHomeWin.App.Helpers;
using MiHomeWin.Core.Models;
using Windows.UI;

namespace MiHomeWin.App.Controls;

public sealed partial class ScenePillControl : UserControl
{
    public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(
        nameof(Scene),
        typeof(SmartScene),
        typeof(ScenePillControl),
        new PropertyMetadata(null, OnSceneChanged));

    public SmartScene? Scene
    {
        get => (SmartScene?)GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    public event EventHandler<SmartScene>? SceneInvoked;

    public ScenePillControl()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Render();
    }

    private static void OnSceneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScenePillControl ctrl) ctrl.Render();
    }

    private void Render()
    {
        if (Scene is null) return;
        TitleText.Text = Scene.Name;
        SubtitleText.Text = Scene.Subtitle;
        SceneIcon.Glyph = Scene.IconGlyph;

        var tooltip = string.IsNullOrWhiteSpace(Scene.Subtitle)
            ? Scene.Name
            : $"{Scene.Name}\n{Scene.Subtitle}";
        ToolTipService.SetToolTip(PillButton, tooltip);

        var color = VisualAccentHelper.ParseHexColor(Scene.AccentHex, Colors.MediumAquamarine);
        SceneIcon.Foreground = new SolidColorBrush(color);
        IconBadge.Background = new SolidColorBrush(Color.FromArgb(34, color.R, color.G, color.B));
    }

    private void PillButton_Click(object sender, RoutedEventArgs e)
    {
        if (Scene is not null) SceneInvoked?.Invoke(this, Scene);
    }
}
