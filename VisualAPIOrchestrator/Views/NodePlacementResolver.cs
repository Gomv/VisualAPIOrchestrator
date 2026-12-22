using Avalonia;
using System;
using System.Collections.Generic;
using System.Linq;

namespace VisualAPIOrchestrator.Views;

internal sealed record NodePlacementResult(
    Point Position,
    double? VerticalGuide,
    double? HorizontalGuide);

/// <summary>Привязка к краям/центрам и поиск ближайшего свободного места.</summary>
internal static class NodePlacementResolver
{
    private const double CanvasMargin = 8;

    public static NodePlacementResult Resolve(
        Point requested,
        Point original,
        Size nodeSize,
        IReadOnlyList<Rect> otherNodes,
        Rect viewport,
        double minimumGap,
        double snapThreshold)
    {
        Point clamped = ClampToViewport(requested, nodeSize, viewport);
        (double x, double? verticalGuide) = SnapAxis(
            clamped.X,
            otherNodes.Select(rect => new[]
            {
                new SnapCandidate(rect.Left, rect.Left),
                new SnapCandidate(rect.Right - nodeSize.Width, rect.Right),
                new SnapCandidate(rect.Center.X - nodeSize.Width / 2, rect.Center.X)
            }),
            snapThreshold);
        (double y, double? horizontalGuide) = SnapAxis(
            clamped.Y,
            otherNodes.Select(rect => new[]
            {
                new SnapCandidate(rect.Top, rect.Top),
                new SnapCandidate(rect.Bottom - nodeSize.Height, rect.Bottom),
                new SnapCandidate(rect.Center.Y - nodeSize.Height / 2, rect.Center.Y)
            }),
            snapThreshold);

        Point snapped = ClampToViewport(new Point(x, y), nodeSize, viewport);

        if (IsFree(snapped, nodeSize, otherNodes, minimumGap))
        {
            return new NodePlacementResult(snapped, verticalGuide, horizontalGuide);
        }

        var xCandidates = new List<double> { clamped.X, snapped.X, original.X, CanvasMargin };
        var yCandidates = new List<double> { clamped.Y, snapped.Y, original.Y, CanvasMargin };

        foreach (Rect obstacle in otherNodes)
        {
            xCandidates.Add(obstacle.Left - minimumGap - nodeSize.Width);
            xCandidates.Add(obstacle.Right + minimumGap);
            yCandidates.Add(obstacle.Top - minimumGap - nodeSize.Height);
            yCandidates.Add(obstacle.Bottom + minimumGap);
        }

        Point best = original;
        double bestScore = double.PositiveInfinity;
        bool found = false;

        foreach (double candidateX in xCandidates.Distinct())
        {
            foreach (double candidateY in yCandidates.Distinct())
            {
                Point candidate = ClampToViewport(
                    new Point(candidateX, candidateY),
                    nodeSize,
                    viewport);

                if (!IsFree(candidate, nodeSize, otherNodes, minimumGap))
                {
                    continue;
                }

                double requestedDistance = DistanceSquared(candidate, requested);
                double originalDistance = DistanceSquared(candidate, original);
                double score = requestedDistance + originalDistance * 0.001;

                if (score < bestScore)
                {
                    best = candidate;
                    bestScore = score;
                    found = true;
                }
            }
        }

        // Если вся видимая область занята, оставляем прежнюю корректную позицию.
        return found
            ? new NodePlacementResult(best, null, null)
            : new NodePlacementResult(original, null, null);
    }

    private static (double Value, double? Guide) SnapAxis(
        double requested,
        IEnumerable<IEnumerable<SnapCandidate>> candidateGroups,
        double threshold)
    {
        double value = requested;
        double? guide = null;
        double distance = threshold + 0.001;

        foreach (SnapCandidate candidate in candidateGroups.SelectMany(group => group))
        {
            double candidateDistance = Math.Abs(candidate.Position - requested);

            if (candidateDistance <= threshold && candidateDistance < distance)
            {
                value = candidate.Position;
                guide = candidate.Guide;
                distance = candidateDistance;
            }
        }

        return (value, guide);
    }

    private static bool IsFree(
        Point position,
        Size nodeSize,
        IReadOnlyList<Rect> otherNodes,
        double minimumGap)
    {
        var candidate = new Rect(position, nodeSize);

        return otherNodes.All(other =>
            candidate.Right + minimumGap <= other.Left + 0.01
            || other.Right + minimumGap <= candidate.Left + 0.01
            || candidate.Bottom + minimumGap <= other.Top + 0.01
            || other.Bottom + minimumGap <= candidate.Top + 0.01);
    }

    private static Point ClampToViewport(Point point, Size nodeSize, Rect viewport)
    {
        double maxX = viewport.Width >= nodeSize.Width + CanvasMargin * 2
            ? viewport.Width - nodeSize.Width - CanvasMargin
            : CanvasMargin;
        double maxY = viewport.Height >= nodeSize.Height + CanvasMargin * 2
            ? viewport.Height - nodeSize.Height - CanvasMargin
            : CanvasMargin;

        return new Point(
            Math.Clamp(point.X, CanvasMargin, Math.Max(CanvasMargin, maxX)),
            Math.Clamp(point.Y, CanvasMargin, Math.Max(CanvasMargin, maxY)));
    }

    private static double DistanceSquared(Point first, Point second)
    {
        double x = first.X - second.X;
        double y = first.Y - second.Y;
        return x * x + y * y;
    }

    private sealed record SnapCandidate(double Position, double Guide);
}
