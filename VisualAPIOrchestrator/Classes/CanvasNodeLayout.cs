using Avalonia;
using System.Collections.Generic;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.Classes;

// ВРЕМЕННО: координаты хранятся отдельно от Node только до появления
// полноценной модели документа, сохранения проекта и масштабирования холста.
public sealed class CanvasNodeLayout
{
    private readonly Dictionary<Node, Point> _nodePositions = new();

    public IReadOnlyDictionary<Node, Point> NodePositions => _nodePositions;

    public void SetPosition(Node node, Point position)
    {
        _nodePositions[node] = position;
    }

    public Point GetPosition(Node node)
    {
        return _nodePositions.TryGetValue(node, out Point position)
            ? position
            : new Point(0, 0);
    }

    public bool Remove(Node node)
    {
        return _nodePositions.Remove(node);
    }
}
