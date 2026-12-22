using Avalonia;
using System;
using System.Collections.Generic;
using System.Linq;

namespace VisualAPIOrchestrator.Views;

/// <summary>
/// Строит кратчайший ортогональный маршрут по координатной сетке видимости.
/// Препятствия передаются уже расширенными на требуемый клиренс линии.
/// </summary>
internal static class OrthogonalConnectionRouter
{
    // При зазоре 15 два выходных сегмента по 6 px оставляют прямой канал.
    private const double LeadLength = 6;
    private const double BendPenalty = 0.5;
    private const double SearchMargin = 96;
    private const double Epsilon = 0.001;

    public static IReadOnlyList<Point> Route(
        Point start,
        Point end,
        IReadOnlyList<Rect> obstacles)
    {
        Point startLead = new(start.X + LeadLength, start.Y);
        Point endLead = new(end.X - LeadLength, end.Y);

        var xs = new List<double> { startLead.X, endLead.X };
        var ys = new List<double> { startLead.Y, endLead.Y };

        foreach (Rect obstacle in obstacles)
        {
            xs.Add(obstacle.Left);
            xs.Add(obstacle.Right);
            ys.Add(obstacle.Top);
            ys.Add(obstacle.Bottom);
        }

        // Дополнительные внешние координаты гарантируют обход крайнего блока.
        xs.Add(Math.Min(startLead.X, endLead.X) - SearchMargin);
        xs.Add(Math.Max(startLead.X, endLead.X) + SearchMargin);
        ys.Add(Math.Min(startLead.Y, endLead.Y) - SearchMargin);
        ys.Add(Math.Max(startLead.Y, endLead.Y) + SearchMargin);

        if (obstacles.Count > 0)
        {
            xs.Add(obstacles.Min(rect => rect.Left) - SearchMargin);
            xs.Add(obstacles.Max(rect => rect.Right) + SearchMargin);
            ys.Add(obstacles.Min(rect => rect.Top) - SearchMargin);
            ys.Add(obstacles.Max(rect => rect.Bottom) + SearchMargin);
        }

        double[] xCoordinates = xs.Distinct().OrderBy(value => value).ToArray();
        double[] yCoordinates = ys.Distinct().OrderBy(value => value).ToArray();
        var startCell = new GridCell(
            Array.IndexOf(xCoordinates, startLead.X),
            Array.IndexOf(yCoordinates, startLead.Y));
        var endCell = new GridCell(
            Array.IndexOf(xCoordinates, endLead.X),
            Array.IndexOf(yCoordinates, endLead.Y));

        List<Point> middle = FindShortestPath(
            startCell,
            endCell,
            xCoordinates,
            yCoordinates,
            obstacles);

        var route = new List<Point> { start, startLead };
        route.AddRange(middle.Skip(1).Take(Math.Max(0, middle.Count - 2)));
        route.Add(endLead);
        route.Add(end);

        return Simplify(route);
    }

    private static List<Point> FindShortestPath(
        GridCell start,
        GridCell end,
        IReadOnlyList<double> xs,
        IReadOnlyList<double> ys,
        IReadOnlyList<Rect> obstacles)
    {
        var open = new PriorityQueue<SearchState, double>();
        var costs = new Dictionary<SearchState, double>();
        var parents = new Dictionary<SearchState, SearchState>();
        var startState = new SearchState(start, 0);

        costs[startState] = 0;
        open.Enqueue(startState, Heuristic(start, end, xs, ys));
        SearchState? reached = null;

        while (open.Count > 0)
        {
            SearchState current = open.Dequeue();

            if (current.Cell == end)
            {
                reached = current;
                break;
            }

            double currentCost = costs[current];

            foreach ((GridCell nextCell, int direction) in GetNeighbors(current.Cell, xs.Count, ys.Count))
            {
                Point currentPoint = ToPoint(current.Cell, xs, ys);
                Point nextPoint = ToPoint(nextCell, xs, ys);

                if (SegmentIsBlocked(currentPoint, nextPoint, obstacles))
                {
                    continue;
                }

                double step = Math.Abs(nextPoint.X - currentPoint.X)
                    + Math.Abs(nextPoint.Y - currentPoint.Y);
                double bend = current.Direction != 0 && current.Direction != direction
                    ? BendPenalty
                    : 0;
                double nextCost = currentCost + step + bend;
                var nextState = new SearchState(nextCell, direction);

                if (costs.TryGetValue(nextState, out double knownCost) && knownCost <= nextCost)
                {
                    continue;
                }

                costs[nextState] = nextCost;
                parents[nextState] = current;
                open.Enqueue(
                    nextState,
                    nextCost + Heuristic(nextCell, end, xs, ys));
            }
        }

        if (reached is null)
        {
            // Для прямоугольных препятствий сетка видимости обычно всегда содержит путь.
            // Этот резерв нужен только для вырожденных перекрывающихся препятствий.
            return new List<Point>
            {
                ToPoint(start, xs, ys),
                ToPoint(end, xs, ys)
            };
        }

        var cells = new List<GridCell>();
        SearchState cursor = reached.Value;
        cells.Add(cursor.Cell);

        while (parents.TryGetValue(cursor, out SearchState parent))
        {
            cells.Add(parent.Cell);
            cursor = parent;
        }

        cells.Reverse();
        return cells.Select(cell => ToPoint(cell, xs, ys)).ToList();
    }

    private static IEnumerable<(GridCell Cell, int Direction)> GetNeighbors(
        GridCell cell,
        int width,
        int height)
    {
        if (cell.X + 1 < width)
        {
            yield return (new GridCell(cell.X + 1, cell.Y), 1);
        }

        if (cell.X > 0)
        {
            yield return (new GridCell(cell.X - 1, cell.Y), 2);
        }

        if (cell.Y + 1 < height)
        {
            yield return (new GridCell(cell.X, cell.Y + 1), 3);
        }

        if (cell.Y > 0)
        {
            yield return (new GridCell(cell.X, cell.Y - 1), 4);
        }
    }

    private static bool SegmentIsBlocked(
        Point start,
        Point end,
        IReadOnlyList<Rect> obstacles)
    {
        bool horizontal = Math.Abs(start.Y - end.Y) < Epsilon;

        foreach (Rect rect in obstacles)
        {
            if (horizontal)
            {
                double y = start.Y;
                double minX = Math.Min(start.X, end.X);
                double maxX = Math.Max(start.X, end.X);
                bool crossesY = y > rect.Top + Epsilon && y < rect.Bottom - Epsilon;
                bool crossesX = maxX > rect.Left + Epsilon && minX < rect.Right - Epsilon;

                if (crossesY && crossesX)
                {
                    return true;
                }
            }
            else
            {
                double x = start.X;
                double minY = Math.Min(start.Y, end.Y);
                double maxY = Math.Max(start.Y, end.Y);
                bool crossesX = x > rect.Left + Epsilon && x < rect.Right - Epsilon;
                bool crossesY = maxY > rect.Top + Epsilon && minY < rect.Bottom - Epsilon;

                if (crossesX && crossesY)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static double Heuristic(
        GridCell current,
        GridCell end,
        IReadOnlyList<double> xs,
        IReadOnlyList<double> ys)
    {
        return Math.Abs(xs[current.X] - xs[end.X])
            + Math.Abs(ys[current.Y] - ys[end.Y]);
    }

    private static Point ToPoint(
        GridCell cell,
        IReadOnlyList<double> xs,
        IReadOnlyList<double> ys)
    {
        return new Point(xs[cell.X], ys[cell.Y]);
    }

    private static IReadOnlyList<Point> Simplify(IReadOnlyList<Point> points)
    {
        var result = new List<Point>();

        foreach (Point point in points)
        {
            if (result.Count > 0 && Distance(result[^1], point) < Epsilon)
            {
                continue;
            }

            result.Add(point);

            if (result.Count < 3)
            {
                continue;
            }

            Point a = result[^3];
            Point b = result[^2];
            Point c = result[^1];
            bool sameHorizontal = Math.Abs(a.Y - b.Y) < Epsilon
                && Math.Abs(b.Y - c.Y) < Epsilon;
            bool sameVertical = Math.Abs(a.X - b.X) < Epsilon
                && Math.Abs(b.X - c.X) < Epsilon;

            if (sameHorizontal || sameVertical)
            {
                result.RemoveAt(result.Count - 2);
            }
        }

        return result;
    }

    private static double Distance(Point first, Point second)
    {
        return Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);
    }

    private readonly record struct GridCell(int X, int Y);
    private readonly record struct SearchState(GridCell Cell, int Direction);
}
