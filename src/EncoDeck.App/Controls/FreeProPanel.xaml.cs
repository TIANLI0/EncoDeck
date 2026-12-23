// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.App.Services;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Resources;
using EncoDeck.Core.State;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Imaging;

namespace EncoDeck.App.Controls;

/// <summary>Free Pro's three device pages. Control graphics are optional local user resources.</summary>
public sealed partial class FreeProPanel : UserControl
{
    private readonly List<(ToggleButton Button, Image Icon, string File)> _choices = [];
    private readonly Dictionary<string, BitmapImage> _images = [];
    private string? _deviceImagePath;
    private bool _writing;

    public FreeProPanel() => InitializeComponent();

    // Only replace the normal home controls when this model has reported all three settings.
    internal bool TryShow()
    {
        var state = App.Instance.Features.State;
        if (state.Profile is not { ModelId: "edifier-182", EqualizerPresets.Count: 4, NoiseControlOptions.Count: 2 }
            || state.NoiseControl is null || state.Equalizer?.Value.ActivePresetId is null
            || !state.Toggles.ContainsKey(DeviceToggle.GamingMode)) return false;

        // Keep the regular Home stage when the user has selected custom artwork for it.
        var device = App.Instance.Device;
        if (device.HasComponentArtwork || device.Artwork(DeviceResourceRole.Device)?.Origin == DeviceResourceOrigin.Custom
            || device.Artwork(DeviceResourceRole.DeviceAnimation)?.Origin == DeviceResourceOrigin.Custom
            || (ActualTheme == ElementTheme.Dark && device.Artwork(DeviceResourceRole.DeviceAnimationDark)?.Origin == DeviceResourceOrigin.Custom))
            return false;
        string? devicePath = device.DeviceImagePath;
        if (devicePath is not { Length: > 0 } || !File.Exists(devicePath)) return false;
        if (_images.Count == 0)
        {
            string folder = Path.Combine(App.Instance.Host.Resources.CustomRoot, "edifier-182");
            string[] files = ["anc", "anc-selected", "ambient", "ambient-selected", "off", "off-selected", "on", "on-selected",
                "eq0", "eq1", "eq2", "eq3", "disc0", "disc1", "disc2", "disc3", "game-off", "game-on"];
            if (files.Any(file => !File.Exists(Path.Combine(folder, "controls", file + ".png")))) return false;
            foreach (string file in files) _images[file] = new BitmapImage(new Uri(Path.Combine(folder, "controls", file + ".png")));
        }
        if (!string.Equals(_deviceImagePath, devicePath, StringComparison.OrdinalIgnoreCase))
        {
            _images["device"] = new BitmapImage(new Uri(devicePath));
            _deviceImagePath = devicePath;
        }
        // TryShow is called on every state update, including write confirmation and polling.
        Pages.SelectedItem ??= Noise;
        if (_choices.Count == 0) BuildChoices();
        Sync();
        return true;
    }

    private void OnPageChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_images.Count == 0 || sender.SelectedItem is null || App.Instance.Features.State.Profile?.ModelId != "edifier-182") return;
        BuildChoices();
        Sync();
    }

    private void BuildChoices()
    {
        Choices.Children.Clear();
        Choices.ColumnDefinitions.Clear();
        _choices.Clear();
        bool presets = Pages.SelectedItem == Sound;
        Choices.MaxWidth = presets ? 500 : 332;
        if (presets)
        {
            foreach (var preset in App.Instance.Features.State.Profile!.EqualizerPresets)
                Add(preset.Id, "eq" + _choices.Count, preset.ResourceKey);
        }
        else if (Pages.SelectedItem == Game)
        {
            Add(false, "off", "Edifier_GameOff");
            Add(true, "on", "Edifier_GameOn");
        }
        else
        {
            Add(NoiseControlMode.NoiseCancellation, "anc", "NoiseMode_NoiseCancellation");
            Add(NoiseControlMode.Transparency, "ambient", "Edifier_Ambient");
        }

        void Add(object value, string file, string labelKey)
        {
            string label = Loc.Get(labelKey);
            var image = new Image { Width = presets ? 42 : 60, Height = presets ? 42 : 60 };
            var content = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(image);
            content.Children.Add(FitLabel.Create(label));
            var button = new ToggleButton { Style = (Style)Resources["ModeButton"], Tag = value, Content = content };
            AutomationProperties.SetName(button, label);
            button.Click += OnChoice;
            Choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(button, _choices.Count);
            Choices.Children.Add(button);
            _choices.Add((button, image, file));
        }
    }

    private void Sync()
    {
        var f = App.Instance.Features;
        if (f.State.Profile?.ModelId != "edifier-182") return;
        bool presets = Pages.SelectedItem == Sound;
        bool game = Pages.SelectedItem == Game;
        object? value = presets ? f.State.Equalizer?.Value.ActivePresetId : game ? f.Toggle(DeviceToggle.GamingMode) : f.State.NoiseControl?.Value.Mode;
        bool pending = _writing || f.State.PendingCommands.Count != 0;
        Busy.IsActive = pending;
        bool enabled = f.IsReady && !pending && value is not null && (presets || game || App.Instance.Device.IsNoiseAvailable);
        foreach (var (button, icon, file) in _choices)
        {
            button.IsEnabled = enabled;
            bool selected = Equals(button.Tag, value);
            button.IsChecked = selected;
            icon.Source = _images[!presets && selected ? file + "-selected" : file];
            if (selected) Artwork.Source = _images[presets ? "disc" + Grid.GetColumn(button) : game ? "game-" + file : "device"];
        }
        Artwork.Width = presets ? 218 : 254;
    }

    private async void OnChoice(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { IsEnabled: true } button || _writing || App.Instance.Features.State.Profile?.ModelId != "edifier-182") return;
        Sync(); // ToggleButton changes before Click. Do not claim a new state merely because it was clicked.
        if (!button.IsEnabled || button.IsChecked == true) return;
        _writing = true;
        Sync();
        try
        {
            switch (button.Tag)
            {
                case NoiseControlMode mode: await App.Instance.Device.SetNoiseModeCommand.ExecuteAsync(mode.ToString()); break;
                case string id: await App.Instance.Device.SetEqualizerCommand.ExecuteAsync(id); break;
                case bool enabled: await App.Instance.Features.SetGameModeAsync(enabled); break;
            }
        }
        finally
        {
            _writing = false;
            Sync();
        }
    }
}
