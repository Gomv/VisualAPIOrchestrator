using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System;

namespace VisualAPIOrchestrator.Views;

/// <summary>Лёгкая миллиметровка рабочей области.</summary>
public sealed class GridBackground : Control
{
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var minorPen = new Pen(new SolidColorBrush(Color.Parse("#E9EEF4")), 1);
        var majorPen = new Pen(new SolidColorBrush(Color.Parse("#DEE6EF")), 1);

        for (double x = 0; x <= Bounds.Width; x += 24)
        {
            bool isMajor = Math.Abs(x % 120) < 0.1;
            context.DrawLine(isMajor ? majorPen : minorPen,
                new Point(x, 0), new Point(x, Bounds.Height));
        }

        for (double y = 0; y <= Bounds.Height; y += 24)
        {
            bool isMajor = Math.Abs(y % 120) < 0.1;
            context.DrawLine(isMajor ? majorPen : minorPen,
                new Point(0, y), new Point(Bounds.Width, y));
        }
    }
}
