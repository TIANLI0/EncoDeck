// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.App.Services;
using EncoDeck.App.ViewModels;
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace EncoDeck.App.Controls;

public sealed partial class ArtworkStage : UserControl
{
    private DeviceViewModel Device => App.Instance.Device;
    private bool _popup;

    public ArtworkStage()
    {
        InitializeComponent();
        Picture.AnimateStill = false;
    }

    internal void LoadMedia(string path, DeviceResourceRole role, ArtworkFrame frame, bool preview)
    {
        _popup = ArtworkFrame.IsPopup(role);
        (Width, Height) = ArtworkFrame.Viewport(role);
        Surface.Clip = new RectangleGeometry { Rect = new Rect(0, 0, Width, Height) };
        Picture.LoopVideo = preview;
        Picture.IsVideo = IDeviceResourceProvider.KindOf(path) == DeviceResourceKind.Video;
        Picture.SourcePath = path;
        NameLine.Text = Loc.Format("Popup_ConnectedTitle", Device.ResourceKey is null ? Loc.Get("CustomArt_Example") : Device.DeviceName);
        ApplyFrame(frame);
    }

    internal void ApplyFrame(ArtworkFrame frame)
    {
        var (scale, dx, dy) = frame.Place(Width, Height);
        Picture.Width = frame.Width * scale;
        Picture.Height = frame.Height * scale;
        PictureRotation.Angle = frame.Turns * 90;
        Canvas.SetLeft(Picture, (Width - Picture.Width) / 2 + dx * frame.X);
        Canvas.SetTop(Picture, (Height - Picture.Height) / 2 + dy * frame.Y);
        Details.Visibility = Ui.Visible(_popup && (frame.ShowTitle || frame.ShowBattery));
        Emblem.Visibility = Ui.Visible(_popup && frame.ShowIcon);
        NameLine.Visibility = Ui.Visible(frame.ShowTitle);
        Levels.Visibility = Ui.Visible(frame.ShowBattery);
    }

    internal void Pause() => Picture.Pause();
    internal void Resume() => Picture.Resume();
    internal void Stop() => Picture.Stop();
}
