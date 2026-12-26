// SPDX-License-Identifier: GPL-3.0-only
using Microsoft.UI.Xaml.Controls;

namespace EncoDeck.App.Views;

/// <summary>Opt-in health and audio features.</summary>
public sealed partial class LabsPage : Page
{
    public ViewModels.SettingsViewModel Settings => App.Instance.Settings;
    public ViewModels.DeviceViewModel Device => App.Instance.Device;

    public LabsPage()
    {
        InitializeComponent();
    }
}
