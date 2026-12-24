using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System;
using VisualAPIOrchestrator.Model;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

public partial class MainView : UserControl
{
    private bool _isBlockPanelVisible = true;
    private bool _isPropertiesPanelVisible;
    private bool _isPaletteDragging;
    private Node? _pressedNode;
    private Point _dragStart;

    public MainView()
    {
        InitializeComponent();

        // ListBoxItem помечает PointerPressed обработанным при выборе.
        // Туннелирование позволяет начать перенос до внутренней обработки списка.
        PaletteList.AddHandler(
            PointerPressedEvent,
            Palette_OnPointerPressed,
            RoutingStrategies.Tunnel);

        WorkflowCanvas.NodeCountChanged += count =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.NodeCount = count;
            }
        };
        WorkflowCanvas.StartNodeChanged += name =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.StartNodeName = name ?? "Не выбран";
            }
        };
        WorkflowCanvas.NodeSelectionChanged += item =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Properties.SelectedNode = item;
            }

            if (item is not null)
            {
                SetPropertiesPanelVisibility(true);
            }
        };

        ApplyBlockPanelVisibility();
        ApplyPropertiesPanelVisibility();
    }

    private void BlockPanelMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        SetBlockPanelVisibility(!_isBlockPanelVisible);
    }

    private void CloseBlockPanel_OnClick(object? sender, RoutedEventArgs e)
    {
        SetBlockPanelVisibility(false);
    }

    private void PropertiesPanelMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        SetPropertiesPanelVisibility(!_isPropertiesPanelVisible);
    }

    private void ClosePropertiesPanel_OnClick(object? sender, RoutedEventArgs e)
    {
        SetPropertiesPanelVisibility(false);
    }

    private void SetPropertiesPanelVisibility(bool isVisible)
    {
        _isPropertiesPanelVisible = isVisible;

        if (!isVisible)
        {
            // Скрытая панель не должна оставлять на сетке активный объект.
            WorkflowCanvas.ClearNodeSelection();
        }

        ApplyPropertiesPanelVisibility();
    }

    private void ApplyPropertiesPanelVisibility()
    {
        PropertiesPanel.IsVisible = _isPropertiesPanelVisible;
        PropertiesSplitter.IsVisible = _isPropertiesPanelVisible;
        PropertiesPanelCheck.IsVisible = _isPropertiesPanelVisible;
        RootGrid.ColumnDefinitions[3].Width = new GridLength(_isPropertiesPanelVisible ? 5 : 0);
        RootGrid.ColumnDefinitions[4].Width = new GridLength(_isPropertiesPanelVisible ? 340 : 0);
    }

    private void SetBlockPanelVisibility(bool isVisible)
    {
        _isBlockPanelVisible = isVisible;
        ApplyBlockPanelVisibility();
    }

    private void ApplyBlockPanelVisibility()
    {
        BlockPanel.IsVisible = _isBlockPanelVisible;
        PaletteSplitter.IsVisible = _isBlockPanelVisible;
        BlockPanelCheck.IsVisible = _isBlockPanelVisible;

        // Скрытия Border недостаточно: нулевые колонки освобождают место,
        // а скрытый GridSplitter не оставляет визуального «шва».
        RootGrid.ColumnDefinitions[0].Width = new GridLength(_isBlockPanelVisible ? 280 : 0);
        RootGrid.ColumnDefinitions[1].Width = new GridLength(_isBlockPanelVisible ? 5 : 0);
    }

    private void Palette_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ResetPaletteDrag();

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressedNode = FindPaletteNode(e.Source);

        if (_pressedNode is null)
        {
            return;
        }

        _dragStart = e.GetPosition(RootGrid);

        // Указатель остаётся в MainView даже после выхода за пределы ListBox.
        // Поэтому PointerMoved и PointerReleased гарантированно доходят до нас.
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_pressedNode is null)
        {
            return;
        }

        Point currentPosition = e.GetPosition(RootGrid);

        if (!_isPaletteDragging)
        {
            if (Math.Abs(currentPosition.X - _dragStart.X) < 5
                && Math.Abs(currentPosition.Y - _dragStart.Y) < 5)
            {
                return;
            }

            _isPaletteDragging = true;
            DragPreviewText.Text = _pressedNode.Name;
            DragPreview.IsVisible = true;
        }

        Canvas.SetLeft(DragPreview, currentPosition.X + 14);
        Canvas.SetTop(DragPreview, currentPosition.Y + 14);
        CanvasDropHighlight.IsVisible = IsPointerOverCanvas(e);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_pressedNode is not null)
        {
            if (_isPaletteDragging && IsPointerOverCanvas(e))
            {
                AddNodeAt(e.GetPosition(WorkflowCanvas));
            }

            ResetPaletteDrag();
            e.Pointer.Capture(null);
            e.Handled = true;
        }

        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        // При старте ListBox теряет захват в пользу MainView — это не отмена переноса.
        // Сбрасываем состояние только при потере захвата самим MainView.
        if (ReferenceEquals(e.Source, this))
        {
            ResetPaletteDrag();
        }

        base.OnPointerCaptureLost(e);
    }

    private bool IsPointerOverCanvas(PointerEventArgs e)
    {
        Point point = e.GetPosition(WorkflowCanvas);
        return point.X >= 0
            && point.Y >= 0
            && point.X <= WorkflowCanvas.Bounds.Width
            && point.Y <= WorkflowCanvas.Bounds.Height;
    }

    private void AddNodeAt(Point pointerPosition)
    {
        if (DataContext is not MainViewModel viewModel || _pressedNode is null)
        {
            return;
        }

        double maxX = Math.Max(8, WorkflowCanvas.Bounds.Width - 190);
        double maxY = Math.Max(8, WorkflowCanvas.Bounds.Height - 80);
        double x = Math.Clamp(pointerPosition.X - 120, 8, maxX);
        double y = Math.Clamp(pointerPosition.Y - 30, 8, maxY);

        Node node = viewModel.CreateNode(_pressedNode);
        WorkflowCanvas.AddNode(node, new Point(x, y));
    }

    private void ResetPaletteDrag()
    {
        _pressedNode = null;
        _isPaletteDragging = false;

        if (DragPreview is not null)
        {
            DragPreview.IsVisible = false;
        }

        if (CanvasDropHighlight is not null)
        {
            CanvasDropHighlight.IsVisible = false;
        }
    }

    private static Node? FindPaletteNode(object? source)
    {
        if (source is not Visual visual)
        {
            return null;
        }

        ListBoxItem? item = visual as ListBoxItem ?? visual.FindAncestorOfType<ListBoxItem>();
        return item?.DataContext as Node;
    }
}
