// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using EncoDeck.App.Services;
using EncoDeck.App.ViewModels;
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;
using EncoDeck.Platform.Health;
using EncoDeck.Protocol.Oppo;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace EncoDeck.App.Views;

public sealed partial class HealthPage : Page
{
    public DeviceViewModel Device => App.Instance.Device;
    private FeaturesViewModel Features => App.Instance.Features;
    private bool _syncing;
    private bool _writing;
    private CancellationTokenSource? _calibration;
    private string? _deviceId;
    private string? _feedback;
    private DateTime? _selected;
    private readonly List<(Button Button, TextBlock Date, Border Bar, TextBlock Ratio)> _days = [];
    private readonly DispatcherTimer _dayTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private DateTime _today;
    private DateTime _hourlyDate;
    private IReadOnlyDictionary<DateTimeOffset, SpineDuration>? _hourlyData;

    public HealthPage()
    {
        InitializeComponent();
        BuildWeek();
        _dayTimer.Tick += (_, _) => { if (_today != DateTime.Today) Sync(); };
        Loaded += (_, _) => { Features.Changed += Changed; _dayTimer.Start(); Sync(); };
        Unloaded += (_, _) =>
        {
            Features.Changed -= Changed;
            _dayTimer.Stop();
            _calibration?.Cancel();
        };
    }

    private void Changed(object? sender, EventArgs args) => Sync();

    private void Sync()
    {
        var f = Features;
        var state = f.State;
        bool ready = App.Instance.Settings.SpineHealthEnabled && f.IsReady && SpineHealthSync.Supported(state);
        if (_deviceId != state.Device?.DeviceId)
        {
            _selected = null;
            _hourlyData = null;
            HourlyRows.Children.Clear();
            Hourly.IsExpanded = false;
        }
        if (!ready || _deviceId != state.Device?.DeviceId)
        {
            _calibration?.Cancel();
            _deviceId = state.Device?.DeviceId;
            _feedback = null;
        }
        var health = state.SpineHealth;
        bool monitoring = f.Toggle(DeviceToggle.SpineMonitoring) == true;
        _today = DateTime.Today;
        bool history = health.Hours.Count != 0;
        History.Visibility = Ui.Visible(ready || history);
        StorageWarning.Visibility = Ui.Visible(health.StorageFailed);
        if (ready || history) ShowWeek(health, ready, monitoring);
        else DailyStats.Visibility = Visibility.Collapsed;
        Progress.Visibility = Ui.Visible(ready && (health.Reading || health.Calibrating));
        MonitorCard.Visibility = Ui.Visible(ready);
        ReminderCard.Visibility = Visibility.Collapsed;
        if (!ready)
        {
            Status.Text = history && health.LastRead is { } last
                ? Loc.Format("Health_Offline", Device.DeviceName, last.ToLocalTime().ToString("g"))
                : Loc.Get(f.IsReady ? "Health_Unsupported" : "Health_Connect");
            return;
        }

        Status.Text = health.SyncFailed ? Loc.Get("Health_SyncFailed")
            : health.Reading || health.LastRead is null ? Loc.Get("Health_Syncing")
            : Loc.Format("Health_Updated", Device.DeviceName, health.LastRead.Value.ToLocalTime().ToString("t"));

        bool calibrated = health.Calibrated == true;
        var caps = new OppoCapabilityBitmap(state.ControlCapabilities ?? []);
        bool canCalibrate = caps.Allows(OppoCommand.SetDetectionMode);
        bool worn = state.Wear?.Value is { LeftInEar: true, RightInEar: true };
        bool busy = _writing || health.Calibrating || health.Reading || state.IsFitTestRunning || state.IsPending(PendingKeys.AnyToggle);
        Calibration.Description = health.Calibrating ? Loc.Get("Health_HoldStill")
            : health.Calibrated is null ? Loc.Get(health.Reading || !health.Active ? "Health_Checking" : "Health_Unknown")
            : _feedback ?? Loc.Get(!canCalibrate && !calibrated ? "Health_PhoneCalibration"
                : calibrated ? "Health_Calibrated" : !worn ? "Health_WearBoth" : "Health_Prepare");
        Calibrate.Visibility = Ui.Visible(canCalibrate && health.Calibrated.HasValue);
        Calibrate.Content = Loc.Get(health.Calibrating ? "Common_Cancel" : calibrated ? "Health_Redo" : "Health_Start");
        Calibrate.IsEnabled = health.Calibrating ? _calibration is not null : !busy && worn && _calibration is null;
        _syncing = true;
        try
        {
            bool writable = caps.Allows(OppoCommand.SetFeature) && !busy;
            SetRow(MonitorRow, MonitorSwitch, DeviceToggle.SpineMonitoring, writable && (calibrated || monitoring));
            bool reminders = writable && calibrated && monitoring;
            bool any = SetRow(FatigueRow, FatigueSwitch, DeviceToggle.SpineFatigueReminder, reminders);
            any |= SetRow(ExerciseRow, ExerciseSwitch, DeviceToggle.SpineExerciseReminder, reminders);
            any |= SetRow(ToneRow, ToneSwitch, DeviceToggle.SpineReminderTone, reminders);
            ReminderCard.Visibility = Ui.Visible(any && monitoring);
        }
        finally { _syncing = false; }
    }

    private void BuildWeek()
    {
        for (int i = 0; i < SpineHealthState.Days; i++)
        {
            var date = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            var ratio = new TextBlock { FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center };
            var bar = new Border { Width = 14, CornerRadius = new(3), VerticalAlignment = VerticalAlignment.Bottom };
            var track = new Grid { Height = 44, Children = { bar } };
            var contents = new StackPanel { Spacing = 5, Children = { ratio, track, date } };
            var button = new Button
            {
                Name = $"Day{i}", Content = contents, Padding = new(0, 7, 0, 7), MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            int offset = i + 1 - SpineHealthState.Days;
            button.Click += (_, _) =>
            {
                _selected = offset == 0 ? null : _today.AddDays(offset);
                Sync();
            };
            DaysGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(button, i);
            DaysGrid.Children.Add(button);
            _days.Add((button, date, bar, ratio));
        }
    }

    private void ShowWeek(SpineHealthState health, bool ready, bool monitoring)
    {
        DateTime first = _today.AddDays(1 - SpineHealthState.Days);
        if (_selected < first || _selected > _today) _selected = null;
        var selected = _selected ?? _today;
        int total = 0, down = 0;
        SpineDuration chosen = default;
        for (int i = 0; i < _days.Count; i++)
        {
            var date = first.AddDays(i);
            var stats = health.ForDay(date, TimeZoneInfo.Local);
            total += stats.WearSeconds;
            down += stats.HeadDownSeconds;
            bool active = date == selected;
            if (active) chosen = stats;
            var (button, label, bar, percent) = _days[i];
            label.Text = date == _today ? Loc.Get("Health_Today") : date.ToString("M/d");
            percent.Text = stats.HeadDownPercent is int ratio ? $"{ratio}%" : "—";
            bar.Height = stats.HeadDownSeconds == 0 ? 0 : Math.Max(2, 44d * stats.HeadDownSeconds / stats.WearSeconds);
            bar.Background = (Brush)Application.Current.Resources[active ? "TextOnAccentFillColorPrimaryBrush" : "AccentFillColorDefaultBrush"];
            button.Style = (Style)Application.Current.Resources[active ? "AccentButtonStyle" : "DefaultButtonStyle"];
            var description = $"{date:d} · {percent.Text}";
            AutomationProperties.SetName(button, description);
            ToolTipService.SetToolTip(button, description);
        }
        WeekSummary.Text = total > 0 ? Loc.Format("Health_Week", down * 100 / total, Duration(total))
            : Loc.Get("Health_WeekEmpty");
        DayTitle.Text = selected.ToString("D", CultureInfo.GetCultureInfo(Language));
        EmptyDay.Visibility = Ui.Visible(chosen.WearSeconds == 0);
        DailyStats.Visibility = Ui.Visible(chosen.WearSeconds > 0);
        if (chosen.WearSeconds == 0)
        {
            EmptyDay.Text = Loc.Get(!ready || selected != _today ? "Health_Missing"
                : health.Reading || !health.Active ? "Health_Syncing"
                : monitoring ? "Health_NoData" : Features.Toggle(DeviceToggle.SpineMonitoring) == false ? "Health_TurnOn" : "Health_Missing");
            return;
        }
        WearTime.Text = Duration(chosen.WearSeconds);
        DownTime.Text = Duration(chosen.HeadDownSeconds);
        DownBar.Value = chosen.HeadDownPercent!.Value;
        Ratio.Text = $"{chosen.HeadDownPercent}%";
        Breakdown.Text = Loc.Format("Health_Breakdown", Duration(chosen.Good), Duration(chosen.Mild), Duration(chosen.Heavy));
        if (Hourly.IsExpanded) ShowHours(selected, health);
    }

    private void OnExpanding(Expander sender, ExpanderExpandingEventArgs args) =>
        ShowHours(_selected ?? _today, Features.State.SpineHealth);

    private void ShowHours(DateTime selected, SpineHealthState health)
    {
        if (_hourlyDate == selected && ReferenceEquals(_hourlyData, health.Hours)) return;
        _hourlyDate = selected;
        _hourlyData = health.Hours;
        HourlyRows.Children.Clear();
        foreach (var (time, stats) in health.Hours.OrderBy(pair => pair.Key))
        {
            if (time.LocalDateTime.Date != selected || stats.HeadDownPercent is not int ratio) continue;
            string hour = time.ToLocalTime().ToString("HH:mm");
            string details = Loc.Format("Health_HourDetail", Duration(stats.HeadDownSeconds), Duration(stats.WearSeconds));
            var row = new Grid { ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center };
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new() { Width = new(46) });
            row.ColumnDefinitions.Add(new() { Width = new(2, GridUnitType.Star) });
            var label = new TextBlock { Text = hour, VerticalAlignment = VerticalAlignment.Center };
            var portion = new ProgressBar { Value = ratio, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(portion, $"{hour} · {details}");
            var percent = new TextBlock { Text = $"{ratio}%", TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var text = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(portion, 1);
            Grid.SetColumn(percent, 2);
            Grid.SetColumn(text, 3);
            row.Children.Add(label);
            row.Children.Add(portion);
            row.Children.Add(percent);
            row.Children.Add(text);
            HourlyRows.Children.Add(row);
        }
    }

    private static string Duration(int seconds) => seconds switch
    {
        >= 3600 when seconds / 60 % 60 == 0 => Loc.Format("Health_WholeHours", seconds / 3600),
        >= 3600 => Loc.Format("Health_Hours", seconds / 3600, seconds / 60 % 60),
        >= 60 => Loc.Format("Health_Minutes", seconds / 60),
        _ => Loc.Format("Health_Seconds", seconds),
    };

    private bool SetRow(Controls.SettingRow row, ToggleSwitch sw, DeviceToggle toggle, bool enabled)
    {
        bool? current = Features.Toggle(toggle);
        bool shown = current.HasValue && Features.HasSwitch(toggle);
        row.Visibility = Ui.Visible(shown);
        sw.Tag = (int)toggle;
        sw.IsOn = current == true;
        sw.IsEnabled = shown && enabled;
        return shown;
    }

    private async void OnToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing || _writing || !IsLoaded || sender is not ToggleSwitch { IsEnabled: true, Tag: int id } sw) return;
        var toggle = (DeviceToggle)id;
        bool value = sw.IsOn;
        if (Features.Toggle(toggle) == value) return;
        _writing = true;
        Sync();
        try { await Features.SetToggleAsync(toggle, value); }
        finally { _writing = false; if (IsLoaded) Sync(); }
    }

    private async void OnCalibrate(object sender, RoutedEventArgs e)
    {
        if (_calibration is not null) { _calibration.Cancel(); return; }
        var id = _deviceId;
        using var operation = _calibration = new CancellationTokenSource();
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Loc.Get("Health_Calibration/Header"),
                Content = Loc.Get("Health_Prepare"),
                PrimaryButtonText = Loc.Get("Health_Start"),
                CloseButtonText = Loc.Get("Common_Cancel"),
            };
            using var close = operation.Token.Register(() => DispatcherQueue.TryEnqueue(dialog.Hide));
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || operation.IsCancellationRequested || id != _deviceId) return;
            _feedback = null;
            var result = await Features.CalibrateSpineAsync(operation.Token);
            if (id == _deviceId && result.Status != CommandStatus.Cancelled)
                _feedback = Loc.Get(result.IsSuccess ? "Health_Success" : "Health_Failed");
        }
        finally
        {
            _calibration = null;
            if (IsLoaded) Sync();
        }
    }
}
