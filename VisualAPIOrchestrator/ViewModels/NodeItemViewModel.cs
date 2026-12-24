using CommunityToolkit.Mvvm.ComponentModel;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.ViewModels;

/// <summary>
/// Визуальное состояние узла. Оно отделено от доменной модели Node.
/// </summary>
public partial class NodeItemViewModel : ObservableObject
{
    public NodeItemViewModel(Node model)
    {
        Model = model;
    }

    public Node Model { get; }

    [ObservableProperty]
    public partial double X { get; set; }

    [ObservableProperty]
    public partial double Y { get; set; }

    [ObservableProperty]
    public partial bool IsStartNode { get; set; }

    [ObservableProperty]
    public partial bool IsPropertiesSelected { get; set; }
}
