using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Anvil.Controls;

/// <summary>Mouse cursors for paint mode, drawn here so they need no image files. The hotspot is the tip, lower left.</summary>
internal static class PaintCursors
{
    private static Cursor? _brush, _eraser;

    private static readonly Pen Outline = new(Brushes.Black, 1.5, lineJoin: PenLineJoin.Round);

    public static Cursor Brush => _brush ??= Make(new PixelPoint(3, 29), context =>
    {
        // Bristles, metal collar, handle.
        Shape(context, "#A32B22", "M 3,29 C 3,23 6,18 10,17 L 15,22 C 14,26 9,29 3,29 Z");
        Shape(context, "#C3C8CF", "M 10,17 L 13,14 L 18,19 L 15,22 Z");
        Shape(context, "#C08A52", "M 13,14 L 26,3 C 28,2 30,4 29,6 L 18,19 Z");
    });

    public static Cursor Eraser => _eraser ??= Make(new PixelPoint(5, 27), context =>
    {
        Shape(context, "#F08AA0", "M 5,19 L 19,5 L 28,14 L 14,28 L 5,27 Z");
        Shape(context, "#FFFFFF", "M 5,19 L 11,13 L 20,22 L 14,28 L 5,27 Z");
    });

    private static void Shape(DrawingContext context, string color, string path) =>
        context.DrawGeometry(new SolidColorBrush(Color.Parse(color)), Outline, Geometry.Parse(path));

    private static Cursor Make(PixelPoint hotSpot, System.Action<DrawingContext> draw)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(32, 32));
        using (DrawingContext context = bitmap.CreateDrawingContext())
            draw(context);
        return new Cursor(bitmap, hotSpot);
    }
}
