using Microsoft.UI.Xaml.Controls;
using MiHomeWin.Core.Models;

namespace MiHomeWin.App.Controls;

public sealed record DeviceTypeOption(DeviceType Type, string Label);

public sealed partial class AddMockDeviceDialog : ContentDialog
{
    private static readonly List<DeviceTypeOption> TypeOptions =
    [
        new(DeviceType.CeilingLight, "智能吸顶灯（灯光）"),
        new(DeviceType.LightStrip, "追光氛围灯带（灯光）"),
        new(DeviceType.DeskLamp, "读写护眼台灯（灯光）"),
        new(DeviceType.AirConditioner, "米家变频空调（环境）"),
        new(DeviceType.AirPurifier, "空气净化器（环境）"),
        new(DeviceType.Curtain, "智能电动窗帘（窗帘）"),
        new(DeviceType.RobotVacuum, "全能扫拖机器人（家电）"),
        new(DeviceType.SmartSpeaker, "小爱智能音箱（影音）"),
        new(DeviceType.SmartPlug, "智能电量插座（家电）"),
        new(DeviceType.TempHumiditySensor, "温湿度传感器（环境）")
    ];

    public string DeviceNameResult => string.IsNullOrWhiteSpace(NameInput.Text) ? "新米家智能设备" : NameInput.Text.Trim();
    public string SelectedRoomIdResult => (RoomCombo.SelectedItem as Room)?.Id ?? "living";
    public DeviceType SelectedTypeResult => (TypeCombo.SelectedItem as DeviceTypeOption)?.Type ?? DeviceType.CeilingLight;
    public bool PinToFavoritesResult => FavoriteCheck.IsChecked == true;

    public AddMockDeviceDialog(IEnumerable<Room> rooms)
    {
        InitializeComponent();
        var actualRooms = rooms.Where(r => !r.IsSpecialFilter).ToList();
        RoomCombo.ItemsSource = actualRooms;
        if (actualRooms.Count > 0) RoomCombo.SelectedIndex = 0;

        TypeCombo.ItemsSource = TypeOptions;
        TypeCombo.SelectedIndex = 0;
    }
}
