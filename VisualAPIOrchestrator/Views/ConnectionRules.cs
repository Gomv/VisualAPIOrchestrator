using Avalonia;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.Views;

/// <summary>Ограничения направления и допустимых типов блоков для связи.</summary>
internal static class ConnectionRules
{
    public static bool AreNodesAllowed(Node source, Node target, Rect sourceBounds, Rect targetBounds)
    {
        if (ReferenceEquals(source, target))
        {
            return false;
        }

        // Унаследованный блок без Inputs работает только как источник:
        // у него нет ни входных портов, ни допустимой цели для подключения.
        if (target.GetInputs() is null)
        {
            return false;
        }

        if (source is NodeValue && target is NodeValue)
        {
            return false;
        }

        // Выход находится справа у источника, вход — слева у цели.
        // Поэтому сам поток разрешён строго слева направо по холсту.
        return sourceBounds.Right < targetBounds.Left;
    }
}
