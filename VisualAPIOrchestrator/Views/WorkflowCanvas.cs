using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Model;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

/// <summary>
/// Визуальный редактор цепочки. Здесь нет исполнения Node.Run():
/// только размещение, перемещение, выбор старта и соединительные линии.
/// </summary>
public sealed class WorkflowCanvas : Canvas
{
    private static readonly IBrush ConnectionBrush = new SolidColorBrush(Color.Parse("#7890AA"));
    private static readonly IBrush TemporaryConnectionBrush = new SolidColorBrush(Color.Parse("#3B82F6"));

    private readonly List<NodeView> _nodes = [];
    private readonly List<NodeConnection> _connections = [];
    private NodeView? _startNode;
    private NodeView? _pendingSource;
    private IOutputPort? _pendingOutput;
    private Path? _temporaryConnection;

    public WorkflowCanvas()
    {
        PointerMoved += WorkflowCanvas_OnPointerMoved;
        PointerReleased += WorkflowCanvas_OnPointerReleased;
        PointerCaptureLost += WorkflowCanvas_OnPointerCaptureLost;
    }

    public int NodeCount => _nodes.Count;

    public event Action<int>? NodeCountChanged;
    public event Action<string?>? StartNodeChanged;

    public NodeView AddNode(Node model, Point position)
    {
        model.Name = GetUniqueName(model.Name);

        var item = new NodeItemViewModel(model)
        {
            X = Math.Max(8, position.X),
            Y = Math.Max(8, position.Y)
        };
        var view = new NodeView(item);

        Canvas.SetLeft(view, item.X);
        Canvas.SetTop(view, item.Y);
        view.ZIndex = 1;

        view.LocationChanged += (_, _) => UpdateConnections(view);
        view.StartRequested += (_, _) => SetStartNode(view);
        view.DeleteRequested += (_, _) => RemoveNode(view);
        view.OutputPortPressed += (_, args) => BeginConnection(view, args);

        _nodes.Add(view);
        Children.Add(view);
        NodeCountChanged?.Invoke(NodeCount);
        return view;
    }

    private void SetStartNode(NodeView view)
    {
        if (_startNode == view)
        {
            var selctedNode = _nodes.First(s => s == _startNode);

            selctedNode.Item.IsStartNode = false;
            selctedNode.UpdateStartState();

            _startNode = null;
            StartNodeChanged?.Invoke(null);

            return;
        }

        _startNode = view;

        foreach (NodeView node in _nodes)
        {
            node.Item.IsStartNode = true;
            node.UpdateStartState();
        }

        StartNodeChanged?.Invoke(view.Item.Model.Name);
    }

    private void RemoveNode(NodeView view)
    {
        NodeConnection[] obsoleteConnections = _connections
            .Where(connection => connection.Source == view || connection.Target == view)
            .ToArray();

        foreach (NodeConnection connection in obsoleteConnections)
        {
            Children.Remove(connection.Path);
            _connections.Remove(connection);
        }

        _nodes.Remove(view);
        Children.Remove(view);

        if (_startNode == view)
        {
            _startNode = null;
            StartNodeChanged?.Invoke(null);
        }

        NodeCountChanged?.Invoke(NodeCount);
    }

    private void BeginConnection(NodeView source, OutputPortPressedEventArgs args)
    {
        CancelTemporaryConnection();

        _pendingSource = source;
        _pendingOutput = args.Port;
        _temporaryConnection = CreateConnectionPath(TemporaryConnectionBrush);
        _temporaryConnection.Opacity = 0.75;
        Children.Insert(0, _temporaryConnection);

        args.PointerEvent.Pointer.Capture(this);
        UpdateTemporaryConnection(args.PointerEvent.GetPosition(this));
        args.PointerEvent.Handled = true;
    }

    private void WorkflowCanvas_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingSource is not null)
        {
            UpdateTemporaryConnection(e.GetPosition(this));
            e.Handled = true;
        }
    }

    private void WorkflowCanvas_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pendingSource is null || _pendingOutput is null)
        {
            return;
        }

        Point pointerPosition = e.GetPosition(this);
        NodeView? target = _nodes.FirstOrDefault(node =>
            !ReferenceEquals(node, _pendingSource)
            && node.TryHitTestInput(pointerPosition, this, out _));

        if (target is not null
            && target.TryHitTestInput(pointerPosition, this, out IInputPort? input)
            && input is not null)
        {
            AddConnection(_pendingSource, _pendingOutput, target, input);
        }

        CancelTemporaryConnection();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void WorkflowCanvas_OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        CancelTemporaryConnection();
    }

    private void AddConnection(
        NodeView source,
        IOutputPort output,
        NodeView target,
        IInputPort input)
    {
        if (_connections.Any(connection => connection.Source == source
            && connection.Output == output
            && connection.Target == target
            && connection.Input == input))
        {
            return;
        }

        var connection = new NodeConnection(source, output, target, input, CreateConnectionPath(ConnectionBrush));
        _connections.Add(connection);
        Children.Insert(0, connection.Path);
        UpdateConnection(connection);
    }

    private void UpdateConnections(NodeView movedNode)
    {
        foreach (NodeConnection connection in _connections.Where(connection =>
                     connection.Source == movedNode || connection.Target == movedNode))
        {
            UpdateConnection(connection);
        }
    }

    private void UpdateConnection(NodeConnection connection)
    {
        Button? outputButton = connection.Source.FindOutputButton(connection.Output);
        Button? inputButton = connection.Target.FindInputButton(connection.Input);

        if (outputButton is null || inputButton is null)
        {
            return;
        }

        Point start = GetPortCenter(outputButton);
        Point end = GetPortCenter(inputButton);
        connection.Path.Data = CreateBezier(start, end);
    }

    private void UpdateTemporaryConnection(Point end)
    {
        if (_temporaryConnection is null || _pendingSource is null || _pendingOutput is null)
        {
            return;
        }

        Button? outputButton = _pendingSource.FindOutputButton(_pendingOutput);

        if (outputButton is not null)
        {
            _temporaryConnection.Data = CreateBezier(GetPortCenter(outputButton), end);
        }
    }

    private Point GetPortCenter(Button port)
    {
        return port.TranslatePoint(
            new Point(port.Bounds.Width / 2, port.Bounds.Height / 2),
            this) ?? new Point(0, 0);
    }

    private static Path CreateConnectionPath(IBrush brush)
    {
        return new Path
        {
            Stroke = brush,
            StrokeThickness = 2,
            IsHitTestVisible = false
        };
    }

    private static PathGeometry CreateBezier(Point start, Point end)
    {
        double offset = Math.Max(48, Math.Abs(end.X - start.X) * 0.45);
        var figure = new PathFigure
        {
            StartPoint = start,
            IsClosed = false
        };
        figure.Segments!.Add(new BezierSegment
        {
            Point1 = new Point(start.X + offset, start.Y),
            Point2 = new Point(end.X - offset, end.Y),
            Point3 = end
        });

        var geometry = new PathGeometry();
        geometry.Figures!.Add(figure);
        return geometry;
    }

    private void CancelTemporaryConnection()
    {
        if (_temporaryConnection is not null)
        {
            Children.Remove(_temporaryConnection);
        }

        _temporaryConnection = null;
        _pendingSource = null;
        _pendingOutput = null;
    }

    private string GetUniqueName(string baseName)
    {
        if (_nodes.All(node => node.Item.Model.Name != baseName))
        {
            return baseName;
        }

        int suffix = 2;
        while (_nodes.Any(node => node.Item.Model.Name == $"{baseName} {suffix}"))
        {
            suffix++;
        }

        return $"{baseName} {suffix}";
    }

    private sealed class NodeConnection
    {
        public NodeConnection(
            NodeView source,
            IOutputPort output,
            NodeView target,
            IInputPort input,
            Path path)
        {
            Source = source;
            Output = output;
            Target = target;
            Input = input;
            Path = path;
        }

        public NodeView Source { get; }
        public IOutputPort Output { get; }
        public NodeView Target { get; }
        public IInputPort Input { get; }
        public Path Path { get; }
    }
}
