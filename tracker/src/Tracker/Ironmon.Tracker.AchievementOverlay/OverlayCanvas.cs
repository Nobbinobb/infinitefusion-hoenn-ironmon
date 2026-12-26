using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Ironmon.Tracker.AchievementOverlay;

/// <summary>
/// Draws the notification at physical resolution using Windows GDI+, without a desktop UI framework.
/// </summary>
internal static class OverlayCanvas
{
    private const string _fontFamily = "Segoe UI Variable Display";
    private const string _fallbackFontFamily = "Segoe UI";
    private const string _ellipsis = "\u2026";
    // GDI+ has no letter-spacing setting. Condense the display face to the width of the tracked heading.
    private const float _titleScale = .973f;
    private const float _titleWidth = 249 / _titleScale;
    private const float _lineHeight = 22;
    private static readonly Color _panelLeft = Color.FromArgb(240, 29, 40, 77);
    private static readonly Color _panelRight = Color.FromArgb(240, 15, 20, 47);
    private static readonly Color _border = Color.FromArgb(119, 153, 182, 245);
    private static readonly Color _divider = Color.FromArgb(102, 182, 202, 255);
    private static readonly Color _text = Color.FromArgb(255, 247, 249, 255);

    /// <summary>
    /// Draws one slide phase into the native window's premultiplied-alpha surface.
    /// </summary>
    /// <param name="target">The physical pixel buffer.</param>
    /// <param name="artwork">The approved title and images.</param>
    /// <param name="placement">The physical bounds and viewport scale.</param>
    /// <param name="original">Whether to compare the small source at larger sizes.</param>
    /// <param name="offset">The slide offset in physical pixels.</param>
    internal static void Draw(Bitmap target, OverlayArtwork artwork, OverlayPlacement placement, bool original, int offset)
    {
        using Graphics graphics = Graphics.FromImage(target);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TranslateTransform(offset, 0);
        graphics.ScaleTransform((float)placement.Scale, (float)placement.Scale);
        DrawPanel(graphics);
        using GraphicsPath shadow = new();
        shadow.AddEllipse(5, 6, 54, 56);
        using PathGradientBrush shade = new(shadow)
        {
            CenterColor = Color.FromArgb(130, 3, 6, 30),
            SurroundColors = [Color.FromArgb(0, 3, 6, 30)]
        };
        shade.SetSigmaBellShape(1, 1);
        graphics.FillPath(shade, shadow);
        graphics.InterpolationMode = original ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
        using ImageAttributes sampling = new();
        sampling.SetWrapMode(WrapMode.TileFlipXY);
        Bitmap source = artwork.Select(placement.IconPixels, original);
        graphics.DrawImage(source, new Rectangle(7, 7, 50, 50), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, sampling);
        DrawTitle(graphics, artwork.Title);
    }

    /// <summary>
    /// Paints the rounded panel, glow behind the badge, inset rim and fading divider.
    /// </summary>
    /// <param name="graphics">The canvas in game viewport units.</param>
    private static void DrawPanel(Graphics graphics)
    {
        using GraphicsPath outline = RoundedRectangle(new(0, 0, 340, 64), 11);
        using LinearGradientBrush background = new(new RectangleF(0, 0, 340, 64), _panelLeft, _panelRight, 20f);
        graphics.FillPath(background, outline);
        using GraphicsPath ellipse = new();
        ellipse.AddEllipse(-60, -85, 181, 181);
        using PathGradientBrush glow = new(ellipse)
        {
            CenterColor = Color.FromArgb(158, 71, 86, 136),
            SurroundColors = [Color.FromArgb(0, 71, 86, 136)]
        };
        graphics.FillPath(glow, outline);
        using LinearGradientBrush shine = new(new RectangleF(0, 0, 340, 64), Color.FromArgb(18, 198, 214, 255), Color.Transparent, 90f);
        shine.Blend = new Blend { Factors = [0, 1, 1], Positions = [0, .1f, 1] };
        graphics.FillPath(shine, outline);
        using Pen border = new(_border, 1);
        using GraphicsPath edge = RoundedRectangle(new(.5f, .5f, 339, 63), 10.5f);
        graphics.DrawPath(border, edge);
        using LinearGradientBrush divider = new(new RectangleF(63, 13, 1, 38), Color.FromArgb(0, _divider), _divider, 90f);
        divider.InterpolationColors = new ColorBlend
        {
            Colors = [Color.FromArgb(0, _divider), _divider, _divider, Color.FromArgb(0, _divider)],
            Positions = [0, .18f, .82f, 1]
        };
        graphics.FillRectangle(divider, 63, 13, 1, 38);
    }

    /// <summary>
    /// Uses the tracker display face when installed and the Windows UI face on older systems.
    /// </summary>
    /// <returns>A title font owned by the caller.</returns>
    private static Font CreateTitleFont()
    {
        Font display = new(_fontFamily, 20, FontStyle.Bold, GraphicsUnit.Pixel);
        if (display.Name == _fontFamily)
            return display;

        display.Dispose();
        return new Font(_fallbackFontFamily, 20, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    /// <summary>
    /// Measures all title lines using the production font before applying the two-line limit.
    /// </summary>
    /// <param name="title">The complete achievement title.</param>
    /// <returns>The required untruncated lines.</returns>
    internal static string[] MeasureTitle(string title)
    {
        using Bitmap bitmap = new(1, 1);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using Font font = CreateTitleFont();
        using StringFormat format = TitleFormat();
        return WrapTitle(graphics, font, format, title);
    }

    /// <summary>
    /// Draws two vertically centered lines and ellipsizes future oversized titles.
    /// </summary>
    /// <param name="graphics">The scaled canvas.</param>
    /// <param name="title">The approved title.</param>
    private static void DrawTitle(Graphics graphics, string title)
    {
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        using Font font = CreateTitleFont();
        using StringFormat format = TitleFormat();
        using SolidBrush brush = new(_text);
        string[] lines = WrapTitle(graphics, font, format, title);
        int count = Math.Min(2, lines.Length);
        float top = (64 - count * _lineHeight) / 2 - (font.GetHeight(graphics) - _lineHeight) / 2;
        graphics.TranslateTransform(77, .3f);
        graphics.ScaleTransform(_titleScale, 1);
        for (int index = 0; index < count; index++)
        {
            string line = lines[index];
            if (index == 1 && lines.Length > 2)
            {
                while (line.Length > 0 && graphics.MeasureString(line + _ellipsis, font, int.MaxValue, format).Width > _titleWidth)
                    line = line[..^1];

                line = line.TrimEnd() + _ellipsis;
            }

            graphics.DrawString(line, font, brush, new PointF(0, top + index * _lineHeight), format);
        }
    }

    /// <summary>
    /// Wraps words and oversized text elements without discarding title characters.
    /// </summary>
    /// <param name="graphics">The measurement canvas.</param>
    /// <param name="font">The approved font.</param>
    /// <param name="format">The shared measurement options.</param>
    /// <param name="title">The complete title.</param>
    /// <returns>The untruncated lines.</returns>
    private static string[] WrapTitle(Graphics graphics, Font font, StringFormat format, string title)
    {
        List<string> lines = [];
        string line = string.Empty;
        foreach (string word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && graphics.MeasureString(line + word, font, int.MaxValue, format).Width > _titleWidth)
            {
                lines.Add(line.TrimEnd());
                line = string.Empty;
            }

            var characters = System.Globalization.StringInfo.GetTextElementEnumerator(word);
            while (characters.MoveNext())
            {
                string character = characters.GetTextElement();
                if (line.Length > 0 && graphics.MeasureString(line + character, font, int.MaxValue, format).Width > _titleWidth)
                {
                    lines.Add(line.TrimEnd());
                    line = string.Empty;
                }

                line += character;
            }

            line += ' ';
        }

        if (line.Length > 0)
            lines.Add(line.TrimEnd());

        if (lines.Count == 2)
            BalanceTitle(graphics, font, format, title, lines);

        return [.. lines];
    }

    /// <summary>
    /// Chooses the most even two-line word break without widening the title block.
    /// </summary>
    /// <param name="graphics">The measurement canvas.</param>
    /// <param name="font">The title font.</param>
    /// <param name="format">The drawing and measurement format.</param>
    /// <param name="title">The complete title.</param>
    /// <param name="lines">The two wrapped lines, retained if no word break fits.</param>
    private static void BalanceTitle(Graphics graphics, Font font, StringFormat format, string title, List<string> lines)
    {
        float difference = float.MaxValue;
        for (int i = 1; i < title.Length - 1; i++)
        {
            if (title[i] != ' ')
                continue;

            string first = title[..i].Trim();
            string second = title[(i + 1)..].Trim();
            float left = graphics.MeasureString(first, font, int.MaxValue, format).Width;
            float right = graphics.MeasureString(second, font, int.MaxValue, format).Width;
            if (left > _titleWidth || right > _titleWidth || Math.Abs(left - right) >= difference)
                continue;

            difference = Math.Abs(left - right);
            lines[0] = first;
            lines[1] = second;
        }
    }

    /// <summary>
    /// Creates matching rendering and measurement options without hidden layout padding.
    /// </summary>
    /// <returns>The owned typographic format.</returns>
    private static StringFormat TitleFormat() => new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };

    /// <summary>
    /// Creates the notification's rounded panel path.
    /// </summary>
    /// <param name="bounds">The unscaled panel rectangle.</param>
    /// <param name="radius">The corner radius in game pixels.</param>
    /// <returns>The caller-owned closed path.</returns>
    private static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
    {
        GraphicsPath path = new();
        float diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
