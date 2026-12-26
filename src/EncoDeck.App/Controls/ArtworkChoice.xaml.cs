// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.App.Services;
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace EncoDeck.App.Controls;

public sealed partial class ArtworkChoice : UserControl
{
    private readonly DeviceResourceRole _role;
    private readonly bool _main;
    internal string Title => Heading.Text;

    internal ArtworkChoice(DeviceResourceRole role, string label, Action pick, Action adjust, Action restore, Action? preview)
    {
        InitializeComponent();
        _role = role;
        _main = role is DeviceResourceRole.PopupAnimation or DeviceResourceRole.DeviceAnimation;
        Heading.Text = Loc.Get(label);
        if (_main)
        {
            bool popup = role == DeviceResourceRole.PopupAnimation;
            Glyph.Symbol = popup ? "window_new" : "home";
            Description.Text = Loc.Get(popup ? "CustomArt_PopupHint" : "CustomArt_HomeHint");
            if (popup) Pick.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        }
        else
        {
            Tile.Visibility = Description.Visibility = Visibility.Collapsed;
        }
        Preview.Visibility = Ui.Visible(preview is not null);
        Preview.Content = Loc.Get("CustomArt_Preview");
        Preview.Click += (_, _) => preview?.Invoke();
        Pick.Content = Loc.Get(_main ? "CustomArt_PickMedia" : "CustomArt_Import");
        Pick.Click += (_, _) => pick();
        Adjust.Click += (_, _) => adjust();
        Restore.Click += (_, _) => restore();
        AdjustLabel.Text = Loc.Get("CustomArt_Adjust");
        RestoreLabel.Text = Loc.Get("CustomArt_Reset");
        AutomationProperties.SetName(Preview, $"{Title} · {Preview.Content}");
        AutomationProperties.SetName(Pick, $"{Title} · {Pick.Content}");
        Describe(Adjust, "CustomArt_Adjust");
        Describe(Restore, "CustomArt_Reset");
    }

    private void Describe(Button button, string key)
    {
        ToolTipService.SetToolTip(button, Loc.Get(key));
        AutomationProperties.SetName(button, $"{Title} · {Loc.Get(key)}");
    }

    internal bool Refresh(DeviceResourceFile? file, bool shared)
    {
        bool customized = file is { Origin: DeviceResourceOrigin.Custom, FromDefaultVariant: false, FromSharedPopup: false };
        if (_role == DeviceResourceRole.PopupAnimation) Preview.Visibility = Ui.Visible(!shared || file is not null);
        Restore.Visibility = Ui.Visible(customized);
        Adjust.Visibility = Ui.Visible(customized && ArtworkFrame.IsPopup(_role) && ArtworkFrame.Read(file!.Path) is not null);
        Status.Text = file switch
        {
            { FromSharedPopup: true } => Loc.Get("CustomArt_UsingShared"),
            null when shared => Loc.Get("CustomArt_SharedEmpty"),
            { FromDefaultVariant: true } => Loc.Get("CustomArt_Inherited"),
            { Origin: DeviceResourceOrigin.Custom } => Loc.Format("CustomArt_Local", file.PackName ?? Path.GetFileName(file.Path)),
            { Origin: DeviceResourceOrigin.Downloaded or DeviceResourceOrigin.Official } => Loc.Get("CustomArt_Online"),
            not null => Loc.Get("CustomArt_Pack"),
            null when _role is DeviceResourceRole.PopupAnimationDark or DeviceResourceRole.DeviceAnimationDark => Loc.Get("CustomArt_FollowDefault"),
            _ => Loc.Get("CustomArt_Default"),
        };
        if (_main)
        {
            // Don't keep a video decoder or animated image running in the Settings page.
            bool photo = customized && file!.Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            Picture.Source = photo ? new BitmapImage(new Uri(file!.Path)) { DecodePixelWidth = 144 } : null;
            Glyph.Visibility = Ui.Collapsed(photo);
        }
        return customized;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        bool narrow = args.NewSize.Width < 730;
        AdjustLabel.Visibility = RestoreLabel.Visibility = Ui.Visible(args.NewSize.Width >= 535);
        Grid.SetRow(Actions, narrow ? 1 : 0);
        Grid.SetColumn(Actions, narrow ? 0 : 2);
        Grid.SetColumnSpan(Actions, narrow ? 3 : 1);
    }
}
