using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

public partial class NodePropertiesView : UserControl
{
    public NodePropertiesView()
    {
        InitializeComponent();

        // Туннелирование выделяет строку даже при нажатии на её редактор.
        PropertyRows.AddHandler(
            PointerPressedEvent,
            PropertyRow_OnPointerPressed,
            RoutingStrategies.Tunnel);
    }

    private void DeleteTableRow_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodePropertyRowViewModel row })
        {
            row.Remove();
        }
    }

    private void PropertyRow_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not NodePropertiesViewModel viewModel
            || e.Source is not Visual visual)
        {
            return;
        }

        for (Visual? current = visual; current is not null; current = current.GetVisualParent())
        {
            if (current is Control { DataContext: NodePropertyItemViewModel item })
            {
                viewModel.SelectedProperty = item;
                return;
            }
        }
    }
}
