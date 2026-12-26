// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.App.Services;
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace EncoDeck.App.Controls;

public sealed partial class ArtworkComposer : UserControl
{
    private readonly ArtworkFrame _default;
    private readonly bool _canCrop;
    private bool _updating;
    private uint? _drag;
    private Point _last;
    internal ArtworkFrame Frame { get; private set; }

    internal ArtworkComposer(string path, DeviceResourceRole role, ArtworkFrame initial, bool narrow)
    {
        InitializeComponent();
        bool popup = ArtworkFrame.IsPopup(role);
        _canCrop = popup || path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        _default = new(initial.Width, initial.Height, Fill: popup);
        Frame = initial;
        if (narrow || !_canCrop)
        {
            ToolsColumn.Width = new GridLength(0);
            Layout.ColumnSpacing = 0;
            Grid.SetColumn(Tools, 0);
            Grid.SetRow(Tools, 1);
            MaxWidth = 320;
        }
        ToolTipService.SetToolTip(Stage, Loc.Get("CustomArt_Drag"));
        PopupTools.Visibility = Ui.Visible(popup);
        CropTools.Visibility = Ui.Visible(_canCrop);
        Stage.IsTabStop = _canCrop;
        (Stage.Width, Stage.Height) = ArtworkFrame.Viewport(role);
        Refresh();
    }

    internal void StartPreview(string path, DeviceResourceRole role) => Stage.LoadMedia(path, role, Frame, preview: true);
    internal void StopPreview() => Stage.Stop();

    private void Refresh()
    {
        _updating = true;
        Fill.IsChecked = Frame.Fill;
        Fit.IsChecked = !Frame.Fill;
        Zoom.Value = Frame.Zoom;
        ZoomValue.Text = $"{Math.Round(Frame.Zoom * 100)}%";
        ShowTitle.IsChecked = Frame.ShowTitle;
        ShowBattery.IsChecked = Frame.ShowBattery;
        ShowIcon.IsChecked = Frame.ShowIcon;
        Hint.Text = Loc.Get(!_canCrop ? "CustomArt_KeepMotion" : Frame.Fill ? "CustomArt_Drag" : "CustomArt_Whole");
        AutomationProperties.SetName(Stage, Hint.Text);
        Stage.ApplyFrame(Frame);
        _updating = false;
    }

    private void OnFit(object sender, RoutedEventArgs e)
    {
        Frame = Frame with { Fill = ReferenceEquals(sender, Fill), X = 0, Y = 0, Zoom = 1 };
        Refresh();
    }

    private void OnDetails(object sender, RoutedEventArgs e)
    {
        Frame = Frame with { ShowTitle = ShowTitle.IsChecked == true, ShowBattery = ShowBattery.IsChecked == true, ShowIcon = ShowIcon.IsChecked == true };
        Stage.ApplyFrame(Frame);
    }

    private void OnRotate(object sender, RoutedEventArgs e)
    {
        Frame = Frame.Rotate();
        Refresh();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        Frame = _default with { ShowTitle = Frame.ShowTitle, ShowBattery = Frame.ShowBattery, ShowIcon = Frame.ShowIcon };
        Refresh();
    }

    private void OnZoom(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_updating || !_canCrop) return;
        Frame = Frame with { Fill = true, Zoom = e.NewValue };
        Refresh();
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if (!_canCrop) return;
        int delta = e.GetCurrentPoint(Stage).Properties.MouseWheelDelta;
        Zoom.Value = Math.Clamp(Zoom.Value + Math.Sign(delta) * .1, Zoom.Minimum, Zoom.Maximum);
        e.Handled = true;
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Stage);
        if (!_canCrop || _drag is not null || !point.Properties.IsLeftButtonPressed) return;
        Stage.Focus(FocusState.Pointer);
        if (!Stage.CapturePointer(e.Pointer)) return;
        _drag = e.Pointer.PointerId;
        _last = point.Position;
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag != e.Pointer.PointerId) return;
        var next = e.GetCurrentPoint(Stage).Position;
        Move(next.X - _last.X, next.Y - _last.Y);
        _last = next;
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_drag != e.Pointer.PointerId) return;
        _drag = null;
        Stage.ReleasePointerCapture(e.Pointer);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Left: Move(-4, 0); break;
            case VirtualKey.Right: Move(4, 0); break;
            case VirtualKey.Up: Move(0, -4); break;
            case VirtualKey.Down: Move(0, 4); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Move(double dx, double dy)
    {
        Frame = Frame.Move(dx, dy, Stage.Width, Stage.Height);
        Stage.ApplyFrame(Frame);
    }
}
