using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace XMatrix.Desktop.Views;

/// <summary>
/// Paints a QR module matrix as black squares on white. A plain <see cref="Control"/>
/// is enough — no WriteableBitmap, no unsafe code, no image library. The 4-module
/// quiet zone required by the spec lives here (the encoder returns the bare symbol
/// matrix without it), so every caller gets a scannable code for free.
/// </summary>
public sealed class QrMatrixView : Control
{
    private bool[,]? _modules;

    /// <summary>Number of modules per side (the symbol size, quiet zone excluded).</summary>
    private int _symbolSize;

    /// <summary>Replaces the matrix to draw and repaints.</summary>
    public void SetMatrix(bool[,] modules, int symbolSize)
    {
        _modules = modules;
        _symbolSize = symbolSize;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0 || _modules is null || _symbolSize <= 0)
        {
            return;
        }

        // The quiet zone is four light modules on each side (ISO/IEC 18004).
        const int quiet = 4;
        var total = _symbolSize + (quiet * 2);
        var cell = Math.Min(width, height) / total;
        if (cell <= 0)
        {
            return;
        }

        context.FillRectangle(Brushes.White, new Rect(0, 0, width, height));

        // Centre the symbol inside the control's box.
        var originX = (width - (cell * total)) / 2;
        var originY = (height - (cell * total)) / 2;

        // A hair of overlap hides seams that would otherwise appear between
        // adjacent modules when cell is fractional, which can upset scanners.
        var draw = cell + 0.5;

        for (var row = 0; row < _symbolSize; row++)
        {
            for (var col = 0; col < _symbolSize; col++)
            {
                if (!_modules[row, col])
                {
                    continue;
                }

                var x = originX + ((col + quiet) * cell);
                var y = originY + ((row + quiet) * cell);
                context.FillRectangle(Brushes.Black, new Rect(x, y, draw, draw));
            }
        }
    }
}
