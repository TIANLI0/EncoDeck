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
    private readonly Dictionary<DeviceResourceRole, ArtworkChoice> _rows = [];
    private enum Change { Pick, Adjust, Reset }
    private CancellationTokenSource? _operation;
    private bool Shared => Device.ResourceKey is null || Scope.SelectedIndex == 1;

    private DeviceResourceFile? SelectedFile(DeviceResourceRole role) =>
        Shared ? Provider.Resolve(DeviceResourceKey.SharedPopup, role) : Device.Artwork(role);

    public CustomArtworkEditor()
    {
        InitializeComponent();
        AutomationProperties.SetName(Scope, Loc.Get("CustomArt_Scope"));
        AddRow(DeviceResourceRole.PopupAnimation, "CustomArt_Popup", ElementTheme.Light);
        AddRow(DeviceResourceRole.DeviceAnimation, "CustomArt_Motion");
        AddRow(DeviceResourceRole.PopupAnimationDark, "CustomArt_PopupDark", ElementTheme.Dark);
        AddRow(DeviceResourceRole.DeviceAnimationDark, "CustomArt_MotionDark");
        AddRow(DeviceResourceRole.Device, "CustomArt_Device");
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

    private void OnScopeChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!IsLoaded) return;
        _operation?.Cancel();
        Feedback.IsOpen = false;
        Refresh();
    }

    private void AddRow(DeviceResourceRole role, string label, ElementTheme? preview = null)
    {
        var row = new ArtworkChoice(role, label,
            () => _ = EditAsync(role, Change.Pick, preview),
            () => _ = EditAsync(role, Change.Adjust, preview),
            () => _ = EditAsync(role, Change.Reset, preview),
            preview is { } theme ? () => Preview(theme) : null);
        _rows.Add(role, row);
        (role is DeviceResourceRole.PopupAnimation or DeviceResourceRole.DeviceAnimation ? MainRows : ExtraRows).Children.Add(row);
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
        Scope.Visibility = Ui.Visible(Device.ResourceKey is not null);
        DeviceHint.Text = Device.ResourceKey is null ? Loc.Get("CustomArt_ChooseDevice")
            : Shared ? Loc.Get("CustomArt_SharedHint") : Loc.Format("CustomArt_Hint", Device.DeviceName);
        Editor.Visibility = Visibility.Visible;
        Options.Visibility = Ui.Collapsed(Shared);
        ResetAll.Visibility = Visibility.Collapsed;
        foreach (var (role, row) in _rows)
        {
            row.Visibility = Ui.Visible(!Shared || role == DeviceResourceRole.PopupAnimation);
            if (row.Visibility == Visibility.Visible && row.Refresh(SelectedFile(role), Shared) && !Shared)
                ResetAll.Visibility = Visibility.Visible;
        }
    }

    private void Preview(ElementTheme theme)
    {
        var file = Shared ? SelectedFile(DeviceResourceRole.PopupAnimation) : null;
        if (Shared && file is null) return;
        App.Instance.Settings.FlushPendingSettings();
        App.Instance.Windows.ShowConnectionPopup(TimeSpan.FromSeconds(App.Instance.Host.Settings.Current.PopupDurationSeconds),
            previewTheme: theme, previewArtwork: file?.Path);
    }

    private async void OnResetAll(object sender, RoutedEventArgs args) => await EditAsync(null, Change.Reset, preview: null);

    private async Task EditAsync(DeviceResourceRole? role, Change change, ElementTheme? preview)
    {
        if (_operation is not null || (Shared && role != DeviceResourceRole.PopupAnimation)) return;
        var key = Shared ? DeviceResourceKey.SharedPopup : Device.ResourceKey!;
        using var operation = _operation = new CancellationTokenSource();
        var ct = operation.Token;
        Editor.IsHitTestVisible = Scope.IsEnabled = false;
        Feedback.IsOpen = false;
        try
        {
            if (change != Change.Reset && role is { } selected)
            {
                if (!await PickAsync(key, selected, change, ct)) return;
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
                if (await ShowAsync(dialog, ct) != ContentDialogResult.Primary) return;
                Provider.ClearCustom(key, _rows.Keys);
            }
            if (ct.IsCancellationRequested) return;
            Device.RefreshArtwork();
            if (preview is { } theme) Preview(theme);
            else if (role is null) Preview(ActualTheme);
            ShowFeedback(change == Change.Reset ? "CustomArt_Restored" : Shared ? "CustomArt_SharedSaved" : "CustomArt_Imported", InfoBarSeverity.Success);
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
            Editor.IsHitTestVisible = Scope.IsEnabled = true;
            Progress.Visibility = Visibility.Collapsed;
            if (IsLoaded) Refresh();
        }
    }

    private async Task<bool> PickAsync(DeviceResourceKey key, DeviceResourceRole role, Change change, CancellationToken ct)
    {
        string? current = change == Change.Adjust ? SelectedFile(role)?.Path : null;
        while (!ct.IsCancellationRequested)
        {
            string? path = current;
            if (path is null)
            {
                var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
                foreach (string ext in CustomArtworkImport.PickerExtensions(role))
                    picker.FileTypeFilter.Add(ext);
                var file = await picker.PickSingleFileAsync();
                if (file is null || ct.IsCancellationRequested) return false;
                path = file.Path;
            }
            if (new FileInfo(path).Length > CustomArtworkImport.MaxBytes)
            {
                ShowFeedback("CustomArt_TooLarge", InfoBarSeverity.Error);
                return false;
            }
            Progress.Visibility = Visibility.Visible;
            if (Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".json")
            {
                // An authored animation already carries its own framing and timing.
                await Provider.SetCustomAsync(key, role, path, ct);
                return true;
            }
            bool chooseAgain = false;
            bool applied = await Provider.EditCustomAsync(key, role, path, async (media, initial) =>
            {
                Progress.Visibility = Visibility.Collapsed;
                if (current is not null && ArtworkFrame.Read(current) is { } saved
                    && saved.Width == initial.Width && saved.Height == initial.Height) initial = saved;
                var dialog = CreateComposer(media, role, initial);
                var result = await ShowAsync(dialog, ct);
                chooseAgain = result == ContentDialogResult.Secondary;
                if (result != ContentDialogResult.Primary) return null;
                Progress.Visibility = Visibility.Visible;
                return ((ArtworkComposer)dialog.Content).Frame;
            }, ct);
            if (!chooseAgain) return applied;
            current = null;
        }
        return false;
    }

    internal ContentDialog CreateComposer(string media, DeviceResourceRole role, ArtworkFrame initial)
    {
        var composer = new ArtworkComposer(media, role, initial, XamlRoot.Size.Width < 560);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = _rows[role].Title,
            Content = composer,
            PrimaryButtonText = Loc.Get("CustomArt_Apply"),
            SecondaryButtonText = Loc.Get("CustomArt_Reselect"),
            CloseButtonText = Loc.Get("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = role is DeviceResourceRole.PopupAnimationDark or DeviceResourceRole.DeviceAnimationDark
                ? ElementTheme.Dark : ActualTheme,
        };
        // WinUI can detach content while moving it to the dialog's popup root.
        dialog.Opened += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (composer.IsLoaded) composer.StartPreview(media, role);
        });
        dialog.Closed += (_, _) => composer.StopPreview();
        return dialog;
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var registration = ct.Register(() => DispatcherQueue.TryEnqueue(dialog.Hide));
        var result = await dialog.ShowAsync();
        ct.ThrowIfCancellationRequested();
        return result;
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
