using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System;
using System.Linq;
using VisualAPIOrchestrator.Classes;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Model;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

public partial class NodeView : UserControl
{
    private const double ActiveWallOpacity = 0.65;

    // Аналог BlurRadius = 5. Полный альфа-канал и Spread = 2 делают
    // свечение заметным после применения ActiveWallOpacity.
    private static readonly BoxShadows OutputShadow = BoxShadows.Parse("0 0 5 2 #FF0000FF");
    private static readonly BoxShadows InputShadow = BoxShadows.Parse("0 0 5 2 #FFFF0000");
    private static readonly BoxShadows PropertiesSelectionShadow = BoxShadows.Parse("0 0 0 3 #337C3AED");

    private bool _isMoving;
    private Point _pointerOrigin;
    private Point _nodeOrigin;
    private ConnectionWall? _hoveredWall;
    private ConnectionWall? _previewWall;

    public NodeView() : this(new NodeItemViewModel(new NodeValue()))
    {
    }

    public NodeView(NodeItemViewModel item)
    {
        Item = item;
        DataContext = item;
        InitializeComponent();

        InputPorts.ItemsSource = Item.Model.GetInputs();
        OutputPorts.ItemsSource = Item.Model.GetOutputs();

        ApplyTypeStyle();
        UpdateStartState();
        UpdateWallHighlight();
        UpdateInputWallAvailability();

        HeaderBorder.PointerPressed += HeaderBorder_OnPointerPressed;
        HeaderBorder.PointerMoved += HeaderBorder_OnPointerMoved;
        HeaderBorder.PointerReleased += HeaderBorder_OnPointerReleased;
        HeaderBorder.PointerCaptureLost += HeaderBorder_OnPointerCaptureLost;
        StartButton.Click += (_, _) => StartRequested?.Invoke(this, EventArgs.Empty);
        DeleteButton.Click += (_, _) => DeleteRequested?.Invoke(this, EventArgs.Empty);
        OutputPorts.AddHandler(PointerPressedEvent, OutputPort_OnPointerPressed);
        Item.Model.PropertyChanged += Model_OnPropertyChanged;

        // Стенки находятся под NodeBorder, поэтому наведение и захват границы
        // обрабатывает сам узел независимо от визуального z-порядка.
        AddHandler(PointerPressedEvent, NodeView_OnPointerPressed, RoutingStrategies.Tunnel);
        PointerMoved += NodeView_OnPointerMoved;
        PointerExited += NodeView_OnPointerExited;
    }

    public NodeItemViewModel Item { get; }

    public event EventHandler? LocationChanged;
    public event EventHandler? MoveStarted;
    public event EventHandler? MoveCompleted;
    public event EventHandler<NodeMoveRequestedEventArgs>? MoveRequested;
    public event EventHandler? StartRequested;
    public event EventHandler? DeleteRequested;
    public event EventHandler? SelectionRequested;
    public event EventHandler? PortsChanged;
    public event EventHandler<OutputPortPressedEventArgs>? OutputPortPressed;

    public void UpdateStartState()
    {
        StartButton.Content = Item.IsStartNode ? "★" : "☆";
        StartButton.Foreground = new SolidColorBrush(
            Color.Parse(Item.IsStartNode ? "#F59E0B" : "#64748B"));

        // Выбор для панели свойств визуально отделён от назначения стартового узла.
        NodeBorder.BorderBrush = new SolidColorBrush(Color.Parse(
            Item.IsPropertiesSelected ? "#7C3AED"
                : Item.IsStartNode ? "#3B82F6" : "#CBD5E1"));
        NodeBorder.BorderThickness = new Thickness(
            Item.IsPropertiesSelected || Item.IsStartNode ? 2 : 1);
        NodeBorder.BoxShadow = Item.IsPropertiesSelected
            ? PropertiesSelectionShadow
            : default;
    }

    internal void SetPosition(Point position)
    {
        Item.X = position.X;
        Item.Y = position.Y;
        Canvas.SetLeft(this, position.X);
        Canvas.SetTop(this, position.Y);
        LocationChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void SetConnectionPreview(bool input, bool active)
    {
        _previewWall = active
            ? input ? ConnectionWall.Input : ConnectionWall.Output
            : null;
        UpdateWallHighlight();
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
                && Inflate(new Rect(topLeft.Value, button.Bounds.Size), 6).Contains(point))
            {
                port = inputPort;
                return true;
            }
        }

        Rect nodeRect = GetNodeRect(coordinateSpace);
        var leftWall = new Rect(nodeRect.Left - 8, nodeRect.Top, 22, nodeRect.Height);

        if (Item.Model.GetInputs() is { Count: > 0 } && leftWall.Contains(point))
        {
            port = FindClosestInput(point, coordinateSpace);
            return port is not null;
        }

        port = null;
        return false;
    }

    internal bool TryHitTestOutput(
        Point point,
        Canvas coordinateSpace,
        out IOutputPort? port)
    {
        foreach (Button button in this.GetVisualDescendants().OfType<Button>())
        {
            if (!button.Classes.Contains("OutputPort")
                || button.DataContext is not IOutputPort outputPort)
            {
                continue;
            }

            Point? topLeft = button.TranslatePoint(new Point(0, 0), coordinateSpace);

            if (topLeft.HasValue
                && Inflate(new Rect(topLeft.Value, button.Bounds.Size), 6).Contains(point))
            {
                port = outputPort;
                return true;
            }
        }

        Rect nodeRect = GetNodeRect(coordinateSpace);
        var rightWall = new Rect(nodeRect.Right - 14, nodeRect.Top, 22, nodeRect.Height);

        if (Item.Model.GetOutputs().Count > 0 && rightWall.Contains(point))
        {
            port = FindClosestOutput(point, coordinateSpace);
            return port is not null;
        }

        port = null;
        return false;
    }

    private void ApplyTypeStyle()
    {
        string accent;
        string pale;
        string icon;

        if (Item.Model is NodeRest rest)
        {
            HttpMethodStyle methodStyle = HttpMethodStyles.For(rest.Type);
            accent = methodStyle.Foreground;
            pale = methodStyle.Background;
            icon = rest.Type.ToString().ToUpperInvariant();
        }
        else
        {
            (accent, pale, icon) = Item.Model.NameType switch
            {
                "Value" => ("#F59E0B", "#FEF3C7", "V"),
                "If" => ("#10B981", "#D1FAE5", "?"),
                _ => ("#64748B", "#E2E8F0", "N")
            };
        }

        AccentBorder.Background = new SolidColorBrush(Color.Parse(accent));
        TypeBadge.Background = new SolidColorBrush(Color.Parse(pale));
        TypeBadge.Width = Item.Model is NodeRest ? 50 : 28;
        TypeIcon.Text = icon;
        TypeIcon.FontSize = Item.Model is NodeRest ? 9 : 12;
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
        MoveStarted?.Invoke(this, EventArgs.Empty);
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
        Point requested = new(
            Math.Max(0, _nodeOrigin.X + position.X - _pointerOrigin.X),
            Math.Max(0, _nodeOrigin.Y + position.Y - _pointerOrigin.Y));
        var args = new NodeMoveRequestedEventArgs(requested);
        MoveRequested?.Invoke(this, args);
        SetPosition(args.Position);
        e.Handled = true;
    }

    private void HeaderBorder_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isMoving)
        {
            return;
        }

        FinishMoving();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void HeaderBorder_OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        FinishMoving();
    }

    private void FinishMoving()
    {
        if (!_isMoving)
        {
            return;
        }

        _isMoving = false;
        MoveCompleted?.Invoke(this, EventArgs.Empty);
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

    private void NodeView_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isMoving)
        {
            return;
        }

        ConnectionWall? wall = GetWallAt(e.GetPosition(this));
        if (_hoveredWall != wall)
        {
            SetHoveredWall(wall);
        }
    }

    private void NodeView_OnPointerExited(object? sender, PointerEventArgs e)
    {
        SetHoveredWall(null);
    }

    private void NodeView_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        SelectionRequested?.Invoke(this, EventArgs.Empty);

        if (Parent is not Canvas canvas
            || GetWallAt(e.GetPosition(this)) != ConnectionWall.Output
            || IsInteractiveHeaderSource(e.Source))
        {
            return;
        }

        IOutputPort? port = FindClosestOutput(e.GetPosition(canvas), canvas);

        if (port is not null)
        {
            OutputPortPressed?.Invoke(this, new OutputPortPressedEventArgs(port, e));
        }

        e.Handled = true;
    }

    private ConnectionWall? GetWallAt(Point point)
    {
        const double hitWidth = 14;

        if (point.Y < 0 || point.Y > Bounds.Height)
        {
            return null;
        }

        if (point.X >= Bounds.Width - hitWidth && point.X <= Bounds.Width
            && Item.Model.GetOutputs().Count > 0)
        {
            return ConnectionWall.Output;
        }

        if (point.X >= 0 && point.X <= hitWidth
            && Item.Model.GetInputs() is { Count: > 0 })
        {
            return ConnectionWall.Input;
        }

        return null;
    }

    private IInputPort? FindClosestInput(Point point, Canvas coordinateSpace)
    {
        return this.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Classes.Contains("InputPort")
                && button.DataContext is IInputPort)
            .OrderBy(button => DistanceToPort(button, point, coordinateSpace))
            .Select(button => button.DataContext as IInputPort)
            .FirstOrDefault()
            ?? Item.Model.GetInputs()?.FirstOrDefault();
    }

    private IOutputPort? FindClosestOutput(Point point, Canvas coordinateSpace)
    {
        return this.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Classes.Contains("OutputPort")
                && button.DataContext is IOutputPort)
            .OrderBy(button => DistanceToPort(button, point, coordinateSpace))
            .Select(button => button.DataContext as IOutputPort)
            .FirstOrDefault()
            ?? Item.Model.GetOutputs().FirstOrDefault();
    }

    private static double DistanceToPort(Button button, Point point, Canvas coordinateSpace)
    {
        Point? center = button.TranslatePoint(
            new Point(button.Bounds.Width / 2, button.Bounds.Height / 2),
            coordinateSpace);

        if (!center.HasValue)
        {
            return double.MaxValue;
        }

        double x = center.Value.X - point.X;
        double y = center.Value.Y - point.Y;
        return x * x + y * y;
    }

    private Rect GetNodeRect(Canvas coordinateSpace)
    {
        Point? topLeft = this.TranslatePoint(new Point(0, 0), coordinateSpace);
        Point position = topLeft ?? new Point(Canvas.GetLeft(this), Canvas.GetTop(this));
        Size size = Bounds.Width > 0 && Bounds.Height > 0
            ? Bounds.Size
            : DesiredSize;
        return new Rect(position, size);
    }

    private void SetHoveredWall(ConnectionWall? wall)
    {
        _hoveredWall = wall;
        Cursor = wall.HasValue ? new Cursor(StandardCursorType.Hand) : null;
        UpdateWallHighlight();
    }

    private void UpdateWallHighlight()
    {
        ConnectionWall? wall = _previewWall ?? _hoveredWall;
        ConnectionShadow.BoxShadow = wall switch
        {
            ConnectionWall.Output => OutputShadow,
            ConnectionWall.Input => InputShadow,
            _ => OutputShadow
        };
        bool isInput = wall == ConnectionWall.Input;
        ConnectionShadow.HorizontalAlignment = isInput
            ? HorizontalAlignment.Left
            : HorizontalAlignment.Right;
        ConnectionShadow.CornerRadius = isInput
            ? new CornerRadius(8, 0, 0, 8)
            : new CornerRadius(0, 8, 8, 0);
        ConnectionShadow.Margin = isInput
            ? new Thickness(-8, -4, 0, -4)
            : new Thickness(0, -4, -8, -4);

        // Активная подсветка должна явно обозначать допустимый сектор подключения.
        ConnectionShadow.Opacity = wall.HasValue ? ActiveWallOpacity : 0;
        OutputWall.Opacity = wall == ConnectionWall.Output ? ActiveWallOpacity : 0;
        InputWall.Opacity = wall == ConnectionWall.Input ? ActiveWallOpacity : 0;
    }

    private void Model_OnPropertyChanged(
        object? sender,
        System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NodeRest.Url))
        {
            RefreshInputPorts();
        }

        if (e.PropertyName == nameof(NodeRest.Type))
        {
            ApplyTypeStyle();
        }
    }

    private void RefreshInputPorts()
    {
        IInputPort[] inputs = Item.Model.GetInputs()?.ToArray() ?? Array.Empty<IInputPort>();
        InputPorts.ItemsSource = null;
        InputPorts.ItemsSource = inputs;
        UpdateInputWallAvailability();
        PortsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateInputWallAvailability()
    {
        bool hasInputs = Item.Model.GetInputs() is { Count: > 0 };
        InputWall.IsHitTestVisible = hasInputs;
        InputWall.Cursor = new Cursor(hasInputs ? StandardCursorType.Hand : StandardCursorType.Arrow);
        ToolTip.SetTip(InputWall, hasInputs
            ? "Левая стенка: присоединить входящую связь"
            : "У этого блока нет входных портов");
    }

    private static Rect Inflate(Rect rect, double value)
    {
        return new Rect(
            rect.X - value,
            rect.Y - value,
            rect.Width + value * 2,
            rect.Height + value * 2);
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

    private enum ConnectionWall
    {
        Input,
        Output
    }
}

public sealed class NodeMoveRequestedEventArgs : EventArgs
{
    public NodeMoveRequestedEventArgs(Point requestedPosition)
    {
        Position = requestedPosition;
    }

    public Point Position { get; set; }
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
