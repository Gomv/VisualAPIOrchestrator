using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Linq;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Model;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

public partial class NodeView : UserControl
{
    private bool _isMoving;
    private Point _pointerOrigin;
    private Point _nodeOrigin;

    public NodeView() : this(new NodeItemViewModel(new NodeValue()))
    {
    }

    public NodeView(NodeItemViewModel item)
    {
        Item = item;
        DataContext = item;
        InitializeComponent();

        ApplyTypeStyle();
        UpdateStartState();

        HeaderBorder.PointerPressed += HeaderBorder_OnPointerPressed;
        HeaderBorder.PointerMoved += HeaderBorder_OnPointerMoved;
        HeaderBorder.PointerReleased += HeaderBorder_OnPointerReleased;
        HeaderBorder.PointerCaptureLost += HeaderBorder_OnPointerCaptureLost;
        StartButton.Click += (_, _) => StartRequested?.Invoke(this, EventArgs.Empty);
        DeleteButton.Click += (_, _) => DeleteRequested?.Invoke(this, EventArgs.Empty);
        OutputPorts.AddHandler(PointerPressedEvent, OutputPort_OnPointerPressed);
    }

    public NodeItemViewModel Item { get; }

    public event EventHandler? LocationChanged;
    public event EventHandler? StartRequested;
    public event EventHandler? DeleteRequested;
    public event EventHandler<OutputPortPressedEventArgs>? OutputPortPressed;

    public void UpdateStartState()
    {
        StartButton.Content = Item.IsStartNode ? "★" : "☆";
        StartButton.Foreground = new SolidColorBrush(
            Color.Parse(Item.IsStartNode ? "#F59E0B" : "#64748B"));
        NodeBorder.BorderBrush = new SolidColorBrush(
            Color.Parse(Item.IsStartNode ? "#3B82F6" : "#CBD5E1"));
        NodeBorder.BorderThickness = new Thickness(Item.IsStartNode ? 2 : 1);
    }

    internal Button? FindOutputButton(IOutputPort port)
    {
        return this.GetVisualDescendants()
            .OfType<Button>()
            .FirstOrDefault(button => button.Classes.Contains("OutputPort")
                && ReferenceEquals(button.DataContext, port));
    }

    internal Button? FindInputButton(IInputPort port)
    {
        return this.GetVisualDescendants()
            .OfType<Button>()
            .FirstOrDefault(button => button.Classes.Contains("InputPort")
                && ReferenceEquals(button.DataContext, port));
    }

    internal bool TryHitTestInput(
        Point point,
        Canvas coordinateSpace,
        out IInputPort? port)
    {
        foreach (Button button in this.GetVisualDescendants().OfType<Button>())
        {
            if (!button.Classes.Contains("InputPort")
                || button.DataContext is not IInputPort inputPort)
            {
                continue;
            }

            Point? topLeft = button.TranslatePoint(new Point(0, 0), coordinateSpace);

            if (topLeft.HasValue
                && new Rect(topLeft.Value, button.Bounds.Size).Contains(point))
            {
                port = inputPort;
                return true;
            }
        }

        port = null;
        return false;
    }

    private void ApplyTypeStyle()
    {
        (string accent, string pale, string icon) = Item.Model.NameType switch
        {
            "Value" => ("#F59E0B", "#FEF3C7", "V"),
            "Rest" => ("#F43F5E", "#FFE4E6", "↗"),
            "If" => ("#10B981", "#D1FAE5", "?"),
            _ => ("#64748B", "#E2E8F0", "N")
        };

        AccentBorder.Background = new SolidColorBrush(Color.Parse(accent));
        TypeBadge.Background = new SolidColorBrush(Color.Parse(pale));
        TypeIcon.Text = icon;
        TypeIcon.Foreground = new SolidColorBrush(Color.Parse(accent));
    }

    private void HeaderBorder_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(HeaderBorder).Properties.IsLeftButtonPressed
            || Parent is not Canvas canvas
            || IsInteractiveHeaderSource(e.Source))
        {
            return;
        }

        _isMoving = true;
        _pointerOrigin = e.GetPosition(canvas);
        _nodeOrigin = new Point(Canvas.GetLeft(this), Canvas.GetTop(this));
        e.Pointer.Capture(HeaderBorder);
        e.Handled = true;
    }

    private void HeaderBorder_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isMoving || Parent is not Canvas canvas)
        {
            return;
        }

        Point position = e.GetPosition(canvas);
        double x = Math.Max(0, _nodeOrigin.X + position.X - _pointerOrigin.X);
        double y = Math.Max(0, _nodeOrigin.Y + position.Y - _pointerOrigin.Y);

        Item.X = x;
        Item.Y = y;
        Canvas.SetLeft(this, x);
        Canvas.SetTop(this, y);
        LocationChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void HeaderBorder_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isMoving)
        {
            return;
        }

        _isMoving = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void HeaderBorder_OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isMoving = false;
    }

    private void OutputPort_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Visual source)
        {
            return;
        }

        Button? button = source as Button ?? source.FindAncestorOfType<Button>();

        if (button is not { DataContext: IOutputPort port }
            || !button.Classes.Contains("OutputPort"))
        {
            return;
        }

        OutputPortPressed?.Invoke(this, new OutputPortPressedEventArgs(port, e));
        e.Handled = true;
    }

    private void UrlEditor_OnLostFocus(object? sender, RoutedEventArgs e)
    {
        RefreshInputPorts();
    }

    private void RefreshInputPorts()
    {
        IInputPort[] inputs = Item.Model.Inputs.ToArray();
        InputPorts.ItemsSource = null;
        InputPorts.ItemsSource = inputs;
    }

    private static bool IsInteractiveHeaderSource(object? source)
    {
        if (source is not Visual visual)
        {
            return false;
        }

        return visual is TextBox or Button
            || visual.FindAncestorOfType<TextBox>() is not null
            || visual.FindAncestorOfType<Button>() is not null;
    }
}

public sealed class OutputPortPressedEventArgs : EventArgs
{
    public OutputPortPressedEventArgs(IOutputPort port, PointerPressedEventArgs pointerEvent)
    {
        Port = port;
        PointerEvent = pointerEvent;
    }

    public IOutputPort Port { get; }
    public PointerPressedEventArgs PointerEvent { get; }
}
