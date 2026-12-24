using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public ObservableCollection<Node> LstNode { get; } =
    [
        new NodeValue
        {
            Name = "Переменная",
            Description = "Хранит значение и передаёт его следующим блокам"
        },
        new NodeRest
        {
            Name = "API",
            Description = "Выполняет HTTP-запрос и возвращает ответ"
        },
        new NodeIf
        {
            Name = "Условие",
            Description = "Сравнивает значения или выполняет логическую операцию"
        }
    ];

    public ObservableCollection<Node> FilteredNodes { get; } = [];

    public NodePropertiesViewModel Properties { get; } = new();

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int NodeCount { get; set; }

    [ObservableProperty]
    public partial int ErrorCount { get; set; }

    [ObservableProperty]
    public partial string StartNodeName { get; set; } = "Не выбран";

    public bool HasNodes => NodeCount > 0;

    public MainViewModel()
    {
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnNodeCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasNodes));
    }

    public Node CreateNode(Node template)
    {
        Node node = template switch
        {
            NodeValue => new NodeValue(),
            NodeRest => new NodeRest(),
            NodeIf => new NodeIf(),
            _ => throw new NotSupportedException($"Тип блока {template.GetType().Name} не поддерживается.")
        };

        node.Name = template.Name;
        node.Description = template.Description;
        return node;
    }

    private void ApplyFilter()
    {
        Node[] visibleNodes = LstNode
            .Where(node => string.IsNullOrWhiteSpace(SearchText)
                || node.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
                || node.NameType.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
                || (node.Description?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToArray();

        FilteredNodes.Clear();

        foreach (Node node in visibleNodes)
        {
            FilteredNodes.Add(node);
        }
    }
}
