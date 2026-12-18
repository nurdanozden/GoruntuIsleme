namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    private static (int Thickness, int TextScale) MarkerSize(int w, int h) =>
    (
        Math.Clamp((int)Math.Round(Math.Min(w, h) / 500.0), 1, 6),
        Math.Clamp((int)Math.Round(Math.Min(w, h) / 200.0), 1, 12)
    );

    private static void FillRect(uint[] dst, int w, int h, int x0, int y0, int x1, int y1, uint color)
    {
        x0 = Math.Max(0, x0);
        x1 = Math.Min(w, x1);
        for (int y = Math.Max(0, y0); y < Math.Min(h, y1) && x0 < x1; y++)
        {
            dst.AsSpan(y * w + x0, x1 - x0).Fill(color);
        }
    }

    private static void DrawFrame(uint[] dst, int w, int h, int x1, int y1, int x2, int y2, int thickness, uint color)
    {
        int left = x1 - thickness, top = y1 - thickness, right = x2 + 1 + thickness, bottom = y2 + 1 + thickness;
        FillRect(dst, w, h, left, top, right, y1, color);
        FillRect(dst, w, h, left, y2 + 1, right, bottom, color);
        FillRect(dst, w, h, left, top, x1, bottom, color);
        FillRect(dst, w, h, x2 + 1, top, right, bottom, color);
    }

    private static void DrawLabel(
        uint[] dst, int w, int h, string text, int left, int bottom, int fallbackTop, int scale, uint background, uint color)
    {
        int width = (text.Length * 4 + 1) * scale, height = 7 * scale;
        int x = Math.Clamp(left, 0, Math.Max(0, w - width));
        int y = bottom - height >= 0 ? bottom - height : fallbackTop;
        FillRect(dst, w, h, x, y, x + width, y + height, background);
        for (int c = 0; c < text.Length; c++)
        {
            DrawGlyph(dst, w, h, LabelGlyph(text[c]), x + (1 + c * 4) * scale, y + scale, scale, color);
        }
    }

    private static string LabelGlyph(char c) => c switch
    {
        >= '0' and <= '9' => DigitGlyphs[c - '0'],
        '+' => "...|.#.|###|.#.|...",
        '-' => "...|...|###|...|...",
        'd' => "..#|..#|###|#.#|###",
        'x' => "...|#.#|.#.|#.#|...",
        'y' => "#.#|#.#|###|..#|##.",
        'T' => "###|.#.|.#.|.#.|.#.",
        'Y' => "#.#|#.#|.#.|.#.|.#.",
        ' ' => "",
        _ => throw new ArgumentOutOfRangeException(nameof(c), c, "Etiket yazı tipinde bu karakter yok."),
    };
}
