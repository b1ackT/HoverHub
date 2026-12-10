using System.Globalization;
using System.Windows;

namespace HoverHub.App;

public partial class MainWindow
{
    private void SaveRadarPosition()
    {
        if (radarWindow == null) return;
        preferences.RadarPositionCustom = true;
        preferences.RadarLeft = radarWindow.Left;
        preferences.RadarTop = radarWindow.Top;
        SaveOverlayPosition(radarWindow,"ghost");
        ApplyRadarVisuals();
        preferences.RadarLeft = radarWindow.Left;
        preferences.RadarTop = radarWindow.Top;
        preferences.Save(); UpdateRadarControls();
    }

    private void SetRadarPositionEditing(bool editing)
    {
        EnsureRadarWindow();
        radarPositionEditing = editing;
        if (editing)
        {
            ApplyRadarVisuals();
            radarWindow!.Show();
            radarWindow.SetPositionEditing(true);
        }
        else
        {
            SaveRadarPosition();
            radarWindow!.SetPositionEditing(false);
            if (warThunderEnabled) RenderWarThunder();
            else if (radarPlaying) TickRadar();
            else radarWindow.Hide();
        }
        UpdateRadarControls();
    }

    private void RadarPositionEditClick(object sender, RoutedEventArgs e) => SetRadarPositionEditing(!radarPositionEditing);

    private void RadarPositionApplyClick(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(RadarLeftInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double left)
            || !double.TryParse(RadarTopInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double top)
            || !double.IsFinite(left) || !double.IsFinite(top) || Math.Abs(left) > 20000 || Math.Abs(top) > 20000)
        { RadarPositionHint.Text = "请输入 -20000 到 20000 之间的有效 X / Y 坐标。"; return; }
        EnsureRadarWindow();
        preferences.RadarPositionCustom = true;
        preferences.RadarLeft = left; preferences.RadarTop = top;
        ApplyRadarVisuals(); SaveRadarPosition();
        RadarPositionHint.Text = "位置已保存；超出桌面的坐标会收回到桌面范围内。";
    }

    private void RadarPositionResetClick(object sender, RoutedEventArgs e)
    {
        preferences.RadarPositionCustom = false;
        preferences.RadarLeft = preferences.RadarTop = -1;
        ApplyRadarVisuals(); preferences.Save(); UpdateRadarControls();
        RadarPositionHint.Text = "已恢复主屏左下角；定位完成后恢复鼠标穿透。";
    }
}
