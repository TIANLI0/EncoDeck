// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;
using System.Diagnostics;
using EncoDeck.App.Services;
using EncoDeck.App.ViewModels;
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.Windows.Storage.Pickers;

namespace EncoDeck.App.Controls;

public sealed partial class CustomArtworkEditor : UserControl
{
    private static DeviceViewModel Device => App.Instance.Device;
    private static FileDeviceResourceProvider Provider => App.Instance.Host.Resources;
    private readonly Dictionary<DeviceResourceRole, (SettingRow Row, Button Reset)> _rows = [];
    private CancellationTokenSource? _operation;

    public CustomArtworkEditor()
    {
        InitializeComponent();
        AddRow(DeviceResourceRole.PopupAnimation, "CustomArt_Popup", ElementTheme.Light);
        AddRow(DeviceResourceRole.PopupAnimationDark, "CustomArt_PopupDark", ElementTheme.Dark);
        AddRow(DeviceResourceRole.Device, "CustomArt_Device");
        AddRow(DeviceResourceRole.DeviceAnimation, "CustomArt_Motion");
        AddRow(DeviceResourceRole.DeviceAnimationDark, "CustomArt_MotionDark");
        AddRow(DeviceResourceRole.LeftBud, "Artwork_Left/Text");
        AddRow(DeviceResourceRole.RightBud, "Artwork_Right/Text");
        AddRow(DeviceResourceRole.Case, "Artwork_Case/Text");
        Loaded += (_, _) =>
        {
            Device.PropertyChanged += DeviceChanged;
            Provider.Changed += ArtworkChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Device.PropertyChanged -= DeviceChanged;
            Provider.Changed -= ArtworkChanged;
            _operation?.Cancel();
        };
    }

    private void AddRow(DeviceResourceRole role, string label, ElementTheme? preview = null)
    {
        string title = Loc.Get(label);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        Button Action(string key, RoutedEventHandler click)
        {
            var button = new Button { Content = Loc.Get(key) };
            AutomationProperties.SetName(button, $"{title} · {button.Content}");
            button.Click += click;
            actions.Children.Add(button);
            return button;
        }
        if (preview is { } theme) Action("CustomArt_Preview", (_, _) => Preview(theme));
        var import = Action("CustomArt_Import", async (_, _) => await EditAsync(role, import: true, preview));
        ToolTipService.SetToolTip(import, string.Join("  ", CustomArtworkImport.Extensions(role)));
        var reset = Action("CustomArt_Reset", async (_, _) => await EditAsync(role, import: false, preview));
        var row = new SettingRow { Header = title, Action = actions };
        _rows.Add(role, (row, reset));
        (preview is null ? HomeRows : PopupRows).Children.Add(row);
    }

    private void DeviceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not (nameof(DeviceViewModel.ResourceKey) or nameof(DeviceViewModel.DeviceName))) return;
        if (args.PropertyName == nameof(DeviceViewModel.ResourceKey)) _operation?.Cancel();
        Feedback.IsOpen = false;
        Refresh();
    }

    private void ArtworkChanged(object? sender, EventArgs args) =>
        DispatcherQueue.TryEnqueue(() => { if (IsLoaded) Refresh(); });

    private void Refresh()
    {
        bool available = Device.ResourceKey is not null;
        DeviceHint.Text = available ? Loc.Format("CustomArt_Hint", Device.DeviceName) : Loc.Get("CustomArt_ChooseDevice");
        Editor.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        ResetAll.IsEnabled = false;
        if (!available) return;
        foreach (var (role, (row, reset)) in _rows)
        {
            var file = Device.Artwork(role);
            reset.IsEnabled = file is { Origin: DeviceResourceOrigin.Custom, FromDefaultVariant: false };
            if (reset.IsEnabled) ResetAll.IsEnabled = true;
            row.Description = file switch
            {
                { FromDefaultVariant: true } => Loc.Get("CustomArt_Inherited"),
                { Origin: DeviceResourceOrigin.Custom } => Loc.Format("CustomArt_Local", file.PackName ?? Path.GetFileName(file.Path)),
                { Origin: DeviceResourceOrigin.Downloaded or DeviceResourceOrigin.Official } => Loc.Get("CustomArt_Online"),
                not null => Loc.Get("CustomArt_Pack"),
                null when role is DeviceResourceRole.PopupAnimationDark or DeviceResourceRole.DeviceAnimationDark => Loc.Get("CustomArt_FollowDefault"),
                _ => Loc.Get("CustomArt_Default"),
            };
        }
    }

    private static void Preview(ElementTheme theme)
    {
        App.Instance.Settings.FlushPendingSettings();
        App.Instance.Windows.ShowConnectionPopup(TimeSpan.FromSeconds(App.Instance.Host.Settings.Current.PopupDurationSeconds), previewTheme: theme);
    }

    private async void OnResetAll(object sender, RoutedEventArgs args) => await EditAsync(null, import: false, preview: null);

    private async Task EditAsync(DeviceResourceRole? role, bool import, ElementTheme? preview)
    {
        if (_operation is not null || Device.ResourceKey is not { } key) return;
        using var operation = _operation = new CancellationTokenSource();
        var ct = operation.Token;
        Editor.IsHitTestVisible = false;
        Feedback.IsOpen = false;
        try
        {
            if (import && role is { } selected)
            {
                var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
                foreach (string ext in CustomArtworkImport.Extensions(selected)) picker.FileTypeFilter.Add(ext);
                var file = await picker.PickSingleFileAsync();
                if (file is null || ct.IsCancellationRequested) return;
                Progress.Visibility = Visibility.Visible;
                await Provider.SetCustomAsync(key, selected, file.Path, ct);
            }
            else if (role is { } reset)
            {
                Provider.ClearCustom(key, reset);
            }
            else
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = Loc.Get("CustomArt_ResetTitle"),
                    Content = Loc.Format("CustomArt_ResetMessage", Device.DeviceName),
                    PrimaryButtonText = Loc.Get("CustomArt_ResetAll/Content"),
                    CloseButtonText = Loc.Get("Common_Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || ct.IsCancellationRequested) return;
                Provider.ClearCustom(key, _rows.Keys);
            }
            if (ct.IsCancellationRequested) return;
            Device.RefreshArtwork();
            if (preview is { } theme) Preview(theme);
            else if (role is null) Preview(ActualTheme);
            ShowFeedback(import ? "CustomArt_Imported" : "CustomArt_Restored", InfoBarSeverity.Success);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            App.Instance.Host.Loggers.CreateLogger<CustomArtworkEditor>()
                .LogWarning("Custom artwork operation failed for {Role} ({Reason})", role, ex.GetType().Name);
            if (!ct.IsCancellationRequested)
                ShowFeedback(ex is InvalidDataException or NotSupportedException ? "CustomArt_Invalid" : "CustomArt_Failed", InfoBarSeverity.Error);
        }
        finally
        {
            _operation = null;
            Editor.IsHitTestVisible = true;
            Progress.Visibility = Visibility.Collapsed;
            if (IsLoaded) Refresh();
        }
    }

    private void OnOpen(object sender, RoutedEventArgs args)
    {
        if (Device.ResourceKey is not { } key) return;
        try
        {
            string folder = Directory.CreateDirectory(Provider.CustomFolder(key)).FullName;
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            ShowFeedback("CustomArt_Failed", InfoBarSeverity.Error);
        }
    }

    private void ShowFeedback(string key, InfoBarSeverity severity)
    {
        Feedback.Severity = severity;
        Feedback.Message = Loc.Get(key);
        Feedback.IsOpen = true;
    }
}
