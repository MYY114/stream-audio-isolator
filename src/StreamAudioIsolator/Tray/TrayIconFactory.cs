using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace StreamAudioIsolator.Tray;

internal static class TrayIconFactory
{
    /// <summary>画一个蓝底 + 白色声波的托盘图标，免得多带一个资源文件。</summary>
    public static Icon Create()
    {
        using var bitmap = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var background = new SolidBrush(Color.FromArgb(47, 107, 255));
            g.FillEllipse(background, 0, 0, 63, 63);

            using var pen = new Pen(Color.White, 4.5f);
            g.DrawArc(pen, 15, 19, 38, 26, -45, 90);
            g.DrawArc(pen, 23, 24, 22, 16, -45, 90);

            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(dot, 9, 27, 7, 7);
        }

        return Icon.FromHandle(bitmap.GetHicon());
    }
}
