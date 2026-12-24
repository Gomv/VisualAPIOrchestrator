using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VisualAPIOrchestrator.Classes;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Model;
using VisualAPIOrchestrator.ViewModels;

namespace VisualAPIOrchestrator.Views;

/// <summary>
/// Визуальный редактор цепочки. Здесь нет исполнения Node.Run():
/// только размещение, перемещение, выбор старта и редактирование связей.
/// </summary>
public sealed class WorkflowCanvas : Canvas
{
    private const double MinimumNodeGap = 15;
    private const double SnapThreshold = 8;
    private const double PortSpacing = 14;
    private const double RouteClearance = 4;
    private const double ProcessPointSpeed = 240;

    private static readonly IBrush ConnectionBrush = new SolidColorBrush(Color.Parse("#7890AA"));
    private static readonly IBrush HoverConnectionBrush = new SolidColorBrush(Color.Parse("#3B82F6"));
    private static readonly IBrush SelectedConnectionBrush = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush TemporaryConnectionBrush = new SolidColorBrush(Color.Parse("#3B82F6"));

    // ВРЕМЕННО: единственный холст и координаты его Node хранятся в памяти.
    // При появлении нескольких документов этот объект должен войти в модель документа.
    private readonly CanvasNodeLayout _canvasLayout = new();
    private readonly List<NodeView> _nodes = [];
    private readonly List<NodeConnection> _connections = [];

    private readonly Canvas _placementOverlay = new()
    {
        IsHitTestVisible = false,
        IsVisible = false,
        ZIndex = 1000
    };
    private readonly Rectangle _minimumGapRectangle = new()
    {
        Fill = new SolidColorBrush(Color.Parse("#0C3B82F6")),
        Stroke = new SolidColorBrush(Color.Parse("#883B82F6")),
        StrokeThickness = 1,
        StrokeDashArray = new AvaloniaList<double> { 5, 4 },
        RadiusX = 0,
        RadiusY = 0
    };
    private readonly Line _verticalSnapGuide = CreateSnapGuide();
    private readonly Line _horizontalSnapGuide = CreateSnapGuide();
    private readonly Border _minimumGapLabel = new()
    {
        Background = new SolidColorBrush(Color.Parse("#EAF2FF")),
        BorderBrush = new SolidColorBrush(Color.Parse("#663B82F6")),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(0),
        Padding = new Thickness(6, 2),
        Child = new TextBlock
        {
            Text = $"Минимальный зазор: {MinimumNodeGap} px",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.Parse("#1D4ED8"))
        }
    };

    private NodeView? _startNode;
    private NodeView? _selectedNode;
    private NodeView? _pendingSource;
    private IOutputPort? _pendingOutput;
    private NodeView? _pendingTarget;
    private IInputPort? _pendingInput;
    private NodeConnection? _editedConnection;
    private bool _editingSourceEndpoint;
    private Path? _temporaryConnection;
    private NodeConnection? _selectedConnection;
    private NodeConnection? _hoveredConnection;
    private NodeView? _highlightedNode;
    private bool _highlightedInput;
    private bool _isResolvingLayout;

    public WorkflowCanvas()
    {
        _placementOverlay.Children.Add(_minimumGapRectangle);
        _placementOverlay.Children.Add(_verticalSnapGuide);
        _placementOverlay.Children.Add(_horizontalSnapGuide);
        _placementOverlay.Children.Add(_minimumGapLabel);
        Children.Add(_placementOverlay);

        PointerPressed += WorkflowCanvas_OnPointerPressed;
        PointerMoved += WorkflowCanvas_OnPointerMoved;
        PointerReleased += WorkflowCanvas_OnPointerReleased;
        PointerCaptureLost += WorkflowCanvas_OnPointerCaptureLost;
    }

    public int NodeCount => _nodes.Count;

    public event Action<int>? NodeCountChanged;
    public event Action<string?>? StartNodeChanged;
    public event Action<NodeItemViewModel?>? NodeSelectionChanged;

    public NodeView AddNode(Node model, Point position)
    {
        model.Name = GetUniqueName(model.Name);

        var item = new NodeItemViewModel(model)
        {
            X = Math.Max(8, position.X),
            Y = Math.Max(8, position.Y)
        };
        var view = new NodeView(item);
        view.Measure(new Size(255, double.PositiveInfinity));

        Point resolvedPosition = NodePlacementResolver.Resolve(
            position,
            position,
            GetNodeSize(view),
            GetOtherNodeRects(null),
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            MinimumNodeGap,
            SnapThreshold).Position;
        view.SetPosition(resolvedPosition);
        view.ZIndex = 1;

        view.MoveStarted += (_, _) => BeginPlacement(view);
        view.MoveRequested += (_, args) => ResolveMove(view, args);
        view.MoveCompleted += (_, _) => _placementOverlay.IsVisible = false;
        view.LocationChanged += (_, _) =>
        {
            _canvasLayout.SetPosition(model, new Point(view.Item.X, view.Item.Y));
            UpdateConnections(view);
        };
        view.SizeChanged += (_, _) =>
        {
            // Нельзя перемещать узлы из LayoutUpdated: добавление Path запускает
            // новую компоновку и приводит к Infinite layout loop.
            EnsureNodePlacement(view);
            UpdateConnections(view);
        };
        view.StartRequested += (_, _) => SetStartNode(view);
        view.DeleteRequested += (_, _) => RemoveNode(view);
        view.SelectionRequested += (_, _) => SelectNode(view);
        view.OutputPortPressed += (_, args) => BeginConnection(view, args);
        view.PortsChanged += (_, _) => RemoveMissingPortConnections(view);
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Node.Name) && _startNode == view)
            {
                StartNodeChanged?.Invoke(model.Name);
            }
        };

        _nodes.Add(view);
        Children.Add(view);
        _canvasLayout.SetPosition(model, resolvedPosition);
        NodeCountChanged?.Invoke(NodeCount);
        return view;
    }

    public void ClearNodeSelection()
    {
        SelectNode(null);
    }

    private void SelectNode(NodeView? view)
    {
        if (ReferenceEquals(_selectedNode, view))
        {
            return;
        }

        if (_selectedNode is not null)
        {
            _selectedNode.Item.IsPropertiesSelected = false;
            _selectedNode.UpdateStartState();
        }

        _selectedNode = view;

        if (_selectedNode is not null)
        {
            _selectedNode.Item.IsPropertiesSelected = true;
            _selectedNode.UpdateStartState();
        }

        NodeSelectionChanged?.Invoke(_selectedNode?.Item);
    }

    private void SetStartNode(NodeView view)
    {
        bool selectView = _startNode != view;
        _startNode = selectView ? view : null;

        foreach (NodeView node in _nodes)
        {
            node.Item.IsStartNode = selectView && node == view;
            node.UpdateStartState();
        }

        StartNodeChanged?.Invoke(selectView ? view.Item.Model.Name : null);
    }

    private void RemoveNode(NodeView view)
    {
        if (_selectedNode == view)
        {
            SelectNode(null);
        }

        if (_pendingSource == view || _pendingTarget == view
            || _editedConnection?.Source == view || _editedConnection?.Target == view)
        {
            CancelTemporaryConnection();
        }

        NodeConnection[] obsoleteConnections = _connections
            .Where(connection => connection.Source == view || connection.Target == view)
            .ToArray();

        foreach (NodeConnection connection in obsoleteConnections)
        {
            RemoveConnection(connection);
        }

        _nodes.Remove(view);
        Children.Remove(view);
        _canvasLayout.Remove(view.Item.Model);

        if (_startNode == view)
        {
            _startNode = null;
            StartNodeChanged?.Invoke(null);
        }

        NodeCountChanged?.Invoke(NodeCount);
    }

    private void EnsureNodePlacement(NodeView view)
    {
        if (_isResolvingLayout || !_nodes.Contains(view))
        {
            return;
        }

        Point current = new(view.Item.X, view.Item.Y);
        Point resolved = NodePlacementResolver.Resolve(
            current,
            current,
            GetNodeSize(view),
            GetOtherNodeRects(view),
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            MinimumNodeGap,
            0).Position;

        if ((Math.Abs(resolved.X - current.X) < 0.01
            && Math.Abs(resolved.Y - current.Y) < 0.01)
            || !KeepsConnectionDirections(view, resolved))
        {
            return;
        }

        _isResolvingLayout = true;
        view.SetPosition(resolved);
        _isResolvingLayout = false;
    }

    private bool CanConnectNodes(NodeView source, NodeView target)
    {
        return ConnectionRules.AreNodesAllowed(
            source.Item.Model,
            target.Item.Model,
            GetNodeRect(source),
            GetNodeRect(target));
    }

    private bool KeepsConnectionDirections(NodeView movingNode, Point newPosition)
    {
        Size size = GetNodeSize(movingNode);
        var movedBounds = new Rect(newPosition, size);

        foreach (NodeConnection connection in _connections.Where(connection =>
            connection.Source == movingNode || connection.Target == movingNode))
        {
            Rect sourceBounds = connection.Source == movingNode
                ? movedBounds
                : GetNodeRect(connection.Source);
            Rect targetBounds = connection.Target == movingNode
                ? movedBounds
                : GetNodeRect(connection.Target);

            if (!ConnectionRules.AreNodesAllowed(
                connection.Source.Item.Model,
                connection.Target.Item.Model,
                sourceBounds,
                targetBounds))
            {
                return false;
            }
        }

        return true;
    }

    private void BeginPlacement(NodeView view)
    {
        Point current = new(view.Item.X, view.Item.Y);
        ShowPlacement(
            view,
            new NodePlacementResult(current, null, null));
    }

    private void ResolveMove(NodeView view, NodeMoveRequestedEventArgs args)
    {
        NodePlacementResult result = NodePlacementResolver.Resolve(
            args.Position,
            new Point(view.Item.X, view.Item.Y),
            GetNodeSize(view),
            GetOtherNodeRects(view),
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            MinimumNodeGap,
            SnapThreshold);
        if (!KeepsConnectionDirections(view, result.Position))
        {
            result = new NodePlacementResult(
                new Point(view.Item.X, view.Item.Y),
                null,
                null);
        }

        args.Position = result.Position;
        ShowPlacement(view, result);
    }

    private void ShowPlacement(NodeView view, NodePlacementResult result)
    {
        Size size = GetNodeSize(view);
        Rect safeArea = new(
            result.Position.X - MinimumNodeGap,
            result.Position.Y - MinimumNodeGap,
            size.Width + MinimumNodeGap * 2,
            size.Height + MinimumNodeGap * 2);

        Canvas.SetLeft(_minimumGapRectangle, safeArea.Left);
        Canvas.SetTop(_minimumGapRectangle, safeArea.Top);
        _minimumGapRectangle.Width = safeArea.Width;
        _minimumGapRectangle.Height = safeArea.Height;
        Canvas.SetLeft(_minimumGapLabel, safeArea.Left);
        Canvas.SetTop(_minimumGapLabel, Math.Max(0, safeArea.Top - 25));

        IReadOnlyList<Rect> others = GetOtherNodeRects(view);
        double minX = Math.Min(result.Position.X, others.Count > 0 ? others.Min(rect => rect.Left) : result.Position.X);
        double maxX = Math.Max(result.Position.X + size.Width, others.Count > 0 ? others.Max(rect => rect.Right) : result.Position.X + size.Width);
        double minY = Math.Min(result.Position.Y, others.Count > 0 ? others.Min(rect => rect.Top) : result.Position.Y);
        double maxY = Math.Max(result.Position.Y + size.Height, others.Count > 0 ? others.Max(rect => rect.Bottom) : result.Position.Y + size.Height);

        _verticalSnapGuide.IsVisible = result.VerticalGuide.HasValue;
        if (result.VerticalGuide.HasValue)
        {
            _verticalSnapGuide.StartPoint = new Point(result.VerticalGuide.Value, minY - MinimumNodeGap);
            _verticalSnapGuide.EndPoint = new Point(result.VerticalGuide.Value, maxY + MinimumNodeGap);
        }

        _horizontalSnapGuide.IsVisible = result.HorizontalGuide.HasValue;
        if (result.HorizontalGuide.HasValue)
        {
            _horizontalSnapGuide.StartPoint = new Point(minX - MinimumNodeGap, result.HorizontalGuide.Value);
            _horizontalSnapGuide.EndPoint = new Point(maxX + MinimumNodeGap, result.HorizontalGuide.Value);
        }

        _placementOverlay.IsVisible = true;
    }

    private static Line CreateSnapGuide()
    {
        return new Line
        {
            Stroke = new SolidColorBrush(Color.Parse("#E11D48")),
            StrokeThickness = 1,
            StrokeDashArray = new AvaloniaList<double> { 4, 3 },
            IsVisible = false
        };
    }

    private void BeginConnection(NodeView source, OutputPortPressedEventArgs args)
    {
        CancelTemporaryConnection();
        SelectConnection(null);

        _pendingSource = source;
        _pendingOutput = args.Port;
        _temporaryConnection = CreateVisiblePath(TemporaryConnectionBrush);
        _temporaryConnection.Opacity = 0.8;
        Children.Insert(0, _temporaryConnection);

        args.PointerEvent.Pointer.Capture(this);
        UpdateTemporaryConnection(args.PointerEvent.GetPosition(this));
        args.PointerEvent.Handled = true;
    }

    private void BeginEndpointDrag(
        NodeConnection connection,
        bool sourceEndpoint,
        PointerPressedEventArgs args)
    {
        CancelTemporaryConnection();
        SelectConnection(connection);

        _editedConnection = connection;
        _editingSourceEndpoint = sourceEndpoint;
        connection.VisiblePath.Opacity = 0.2;
        connection.HitPath.IsHitTestVisible = false;

        if (sourceEndpoint)
        {
            _pendingTarget = connection.Target;
            _pendingInput = connection.Input;
        }
        else
        {
            _pendingSource = connection.Source;
            _pendingOutput = connection.Output;
        }

        _temporaryConnection = CreateVisiblePath(TemporaryConnectionBrush);
        Children.Insert(0, _temporaryConnection);
        args.Pointer.Capture(this);
        UpdateTemporaryConnection(args.GetPosition(this));
        args.Handled = true;
    }

    private void WorkflowCanvas_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, this))
        {
            SelectConnection(null);
            SelectNode(null);
        }
    }

    private void WorkflowCanvas_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_temporaryConnection is not null)
        {
            UpdateTemporaryConnection(e.GetPosition(this));
            e.Handled = true;
        }
    }

    private void WorkflowCanvas_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_temporaryConnection is null)
        {
            return;
        }

        Point pointerPosition = e.GetPosition(this);

        if (_editedConnection is not null && _editingSourceEndpoint)
        {
            if (TryGetCompatibleOutput(pointerPosition, out NodeView? source, out IOutputPort? output)
                && source is not null && output is not null)
            {
                if (_editedConnection.Source == source && _editedConnection.Output == output)
                {
                    ReorderOutputConnection(_editedConnection, pointerPosition);
                }
                else
                {
                    RetargetSource(_editedConnection, source, output);
                }
            }
        }
        else if (TryGetCompatibleInput(pointerPosition, out NodeView? target, out IInputPort? input)
            && target is not null && input is not null)
        {
            if (_editedConnection is not null)
            {
                RetargetTarget(_editedConnection, target, input);
            }
            else if (_pendingSource is not null && _pendingOutput is not null)
            {
                AddConnection(_pendingSource, _pendingOutput, target, input);
            }
        }

        CancelTemporaryConnection();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void WorkflowCanvas_OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        CancelTemporaryConnection();
    }

    private bool TryGetCompatibleInput(
        Point point,
        out NodeView? target,
        out IInputPort? input)
    {
        foreach (NodeView node in _nodes)
        {
            if (_pendingSource is null || _pendingOutput is null
                || !CanConnectNodes(_pendingSource, node)
                || !node.TryHitTestInput(point, this, out IInputPort? candidate)
                || candidate is null
                || !candidate.CanConnect(_pendingOutput)
                || WouldCreateCycle(_pendingSource, node, _editedConnection))
            {
                continue;
            }

            target = node;
            input = candidate;
            return true;
        }

        target = null;
        input = null;
        return false;
    }

    private bool TryGetCompatibleOutput(
        Point point,
        out NodeView? source,
        out IOutputPort? output)
    {
        foreach (NodeView node in _nodes)
        {
            if (_pendingTarget is null || _pendingInput is null
                || !CanConnectNodes(node, _pendingTarget)
                || !node.TryHitTestOutput(point, this, out IOutputPort? candidate)
                || candidate is null
                || !_pendingInput.CanConnect(candidate)
                || WouldCreateCycle(node, _pendingTarget, _editedConnection))
            {
                continue;
            }

            source = node;
            output = candidate;
            return true;
        }

        source = null;
        output = null;
        return false;
    }

    private void AddConnection(
        NodeView source,
        IOutputPort output,
        NodeView target,
        IInputPort input)
    {
        if (!CanConnectNodes(source, target) || !input.CanConnect(output)
            || WouldCreateCycle(source, target, null)
            || _connections.Any(connection => connection.Source == source
                && connection.Output == output
                && connection.Target == target
                && connection.Input == input))
        {
            return;
        }

        var connection = new NodeConnection(source, output, target, input);
        CreateConnectionVisuals(connection);
        AttachToModel(connection);
        _connections.Add(connection);
        Children.Insert(0, connection.VisiblePath);
        Children.Insert(1, connection.HitPath);
        Children.Add(connection.SourceEndpoint);
        Children.Add(connection.TargetEndpoint);
        Children.Add(connection.ProcessPoint);
        UpdateConnections(source);
        UpdateConnections(target);
        connection.StartProcessAnimation();
    }

    private void RetargetTarget(
        NodeConnection connection,
        NodeView newTarget,
        IInputPort newInput)
    {
        if (!CanConnectNodes(connection.Source, newTarget)
            || !newInput.CanConnect(connection.Output)
            || WouldCreateCycle(connection.Source, newTarget, connection)
            || _connections.Any(other => other != connection
                && other.Source == connection.Source && other.Output == connection.Output
                && other.Target == newTarget && other.Input == newInput))
        {
            return;
        }

        NodeView oldTarget = connection.Target;

        // ВАЖНО: старое входное значение удаляется через RemoveAt(), а новое
        // добавляется в конец Sources — этот порядок использует NodeIf.Params.Values.
        DetachFromModel(connection);
        connection.Target = newTarget;
        connection.Input = newInput;
        AttachToModel(connection);

        UpdateConnections(connection.Source);
        UpdateConnections(oldTarget);
        UpdateConnections(newTarget);
    }

    private void RetargetSource(
        NodeConnection connection,
        NodeView newSource,
        IOutputPort newOutput)
    {
        if (!CanConnectNodes(newSource, connection.Target)
            || !connection.Input.CanConnect(newOutput)
            || WouldCreateCycle(newSource, connection.Target, connection)
            || _connections.Any(other => other != connection
                && other.Source == newSource && other.Output == newOutput
                && other.Target == connection.Target && other.Input == connection.Input))
        {
            return;
        }

        NodeView oldSource = connection.Source;
        DetachFromModel(connection);
        connection.Source = newSource;
        connection.Output = newOutput;
        AttachToModel(connection);

        UpdateConnections(oldSource);
        UpdateConnections(newSource);
        UpdateConnections(connection.Target);
    }

    private void ReorderOutputConnection(NodeConnection connection, Point pointer)
    {
        List<NodeConnection> ordered = GetOutputConnections(connection.Source, connection.Output);
        int oldIndex = ordered.IndexOf(connection);

        if (oldIndex < 0)
        {
            return;
        }

        int newIndex = oldIndex;
        double bestDistance = double.MaxValue;

        for (int index = 0; index < ordered.Count; index++)
        {
            Point anchor = GetPortAnchor(
                connection.Source,
                connection.Output,
                true,
                index,
                ordered.Count);
            double distance = Math.Abs(anchor.Y - pointer.Y);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                newIndex = index;
            }
        }

        connection.Output.MoveTarget(oldIndex, newIndex);
        UpdateConnections(connection.Source);
    }

    private void RemoveConnection(NodeConnection connection)
    {
        connection.StopProcessAnimation();
        DetachFromModel(connection);
        _connections.Remove(connection);
        Children.Remove(connection.VisiblePath);
        Children.Remove(connection.HitPath);
        Children.Remove(connection.SourceEndpoint);
        Children.Remove(connection.TargetEndpoint);
        Children.Remove(connection.ProcessPoint);

        if (_selectedConnection == connection)
        {
            _selectedConnection = null;
        }

        if (_hoveredConnection == connection)
        {
            _hoveredConnection = null;
        }

        UpdateConnections(connection.Source);
        UpdateConnections(connection.Target);
    }

    private void RemoveMissingPortConnections(NodeView view)
    {
        NodeConnection[] missing = _connections.Where(connection =>
            (connection.Source == view && !view.Item.Model.GetOutputs().Contains(connection.Output))
            || (connection.Target == view && view.Item.Model.GetInputs()?.Contains(connection.Input) != true))
            .ToArray();

        foreach (NodeConnection connection in missing)
        {
            RemoveConnection(connection);
        }
    }

    private static void AttachToModel(NodeConnection connection)
    {
        connection.Input.AddSource(connection.Output);
        connection.Output.AddTarget(connection.Input);
    }

    private static void DetachFromModel(NodeConnection connection)
    {
        int inputIndex = IndexOfOutput(connection.Input, connection.Output);

        if (inputIndex >= 0)
        {
            connection.Input.RemoveSourceAt(inputIndex);
        }

        connection.Output.RemoveTarget(connection.Input);
    }

    private bool WouldCreateCycle(
        NodeView source,
        NodeView target,
        NodeConnection? ignoredConnection)
    {
        if (source == target)
        {
            return true;
        }

        var pending = new Stack<NodeView>();
        var visited = new HashSet<NodeView>();
        pending.Push(target);

        while (pending.Count > 0)
        {
            NodeView current = pending.Pop();

            if (!visited.Add(current))
            {
                continue;
            }

            foreach (NodeConnection connection in _connections.Where(connection =>
                connection != ignoredConnection && connection.Source == current))
            {
                if (connection.Target == source)
                {
                    return true;
                }

                pending.Push(connection.Target);
            }
        }

        return false;
    }

    private void UpdateConnections(NodeView movedNode)
    {
        foreach (NodeConnection connection in _connections.Where(connection =>
                     connection.Source == movedNode || connection.Target == movedNode).ToArray())
        {
            UpdateConnection(connection);
        }
    }

    private void UpdateConnection(NodeConnection connection)
    {
        Point start = GetConnectionAnchor(connection, true);
        Point end = GetConnectionAnchor(connection, false);
        IReadOnlyList<Point> route = OrthogonalConnectionRouter.Route(
            start,
            end,
            GetRoutingObstacles());
        PathGeometry geometry = CreateOrthogonalPath(route);
        connection.VisiblePath.Data = geometry;
        connection.HitPath.Data = geometry;
        connection.RoutePoints = route;
        connection.RouteLength = GetRouteLength(route);

        Canvas.SetLeft(connection.SourceEndpoint, start.X - 6);
        Canvas.SetTop(connection.SourceEndpoint, start.Y - 6);
        Canvas.SetLeft(connection.TargetEndpoint, end.X - 6);
        Canvas.SetTop(connection.TargetEndpoint, end.Y - 6);
    }

    private static void SetProcessPointPosition(NodeConnection connection, double progress)
    {
        Point point = GetPointAlongRoute(
            connection.RoutePoints,
            connection.RouteLength * progress);
        Canvas.SetLeft(connection.ProcessPoint, point.X - 6);
        Canvas.SetTop(connection.ProcessPoint, point.Y - 6);
    }

    private static Point GetPointAlongRoute(IReadOnlyList<Point> points, double distance)
    {
        double remainingDistance = distance;

        for (int index = 1; index < points.Count; index++)
        {
            Point start = points[index - 1];
            Point end = points[index];
            double segmentLength = GetDistance(start, end);

            if (segmentLength <= 0)
            {
                continue;
            }

            if (remainingDistance <= segmentLength)
            {
                double progress = remainingDistance / segmentLength;
                return new Point(
                    start.X + (end.X - start.X) * progress,
                    start.Y + (end.Y - start.Y) * progress);
            }

            remainingDistance -= segmentLength;
        }

        return points[^1];
    }

    private static double GetRouteLength(IReadOnlyList<Point> points)
    {
        double length = 0;

        for (int index = 1; index < points.Count; index++)
        {
            length += GetDistance(points[index - 1], points[index]);
        }

        return length;
    }

    private static double GetDistance(Point start, Point end)
    {
        double x = end.X - start.X;
        double y = end.Y - start.Y;
        return Math.Sqrt(x * x + y * y);
    }

    private void UpdateTemporaryConnection(Point pointer)
    {
        if (_temporaryConnection is null)
        {
            return;
        }

        UpdateConnectionPreview(pointer);
        Point start;
        Point end;

        if (_editedConnection is not null && _editingSourceEndpoint)
        {
            start = pointer;
            end = GetConnectionAnchor(_editedConnection, false);
        }
        else
        {
            start = _editedConnection is not null
                ? GetConnectionAnchor(_editedConnection, true)
                : _pendingSource is not null && _pendingOutput is not null
                    ? GetPortAnchor(_pendingSource, _pendingOutput, true, 0, 1)
                    : pointer;
            end = pointer;
        }

        _temporaryConnection.Data = CreateOrthogonalPath(start, end);
    }

    private void UpdateConnectionPreview(Point point)
    {
        NodeView? newNode = null;
        bool newInput = false;

        if (_editedConnection is not null && _editingSourceEndpoint)
        {
            if (TryGetCompatibleOutput(point, out NodeView? source, out _)
                && source is not null)
            {
                newNode = source;
            }
        }
        else if (TryGetCompatibleInput(point, out NodeView? target, out _)
            && target is not null)
        {
            newNode = target;
            newInput = true;
        }

        if (_highlightedNode == newNode && _highlightedInput == newInput)
        {
            return;
        }

        _highlightedNode?.SetConnectionPreview(_highlightedInput, false);
        _highlightedNode = newNode;
        _highlightedInput = newInput;
        _highlightedNode?.SetConnectionPreview(_highlightedInput, true);
    }

    private PathGeometry CreateOrthogonalPath(Point start, Point end)
    {
        return CreateOrthogonalPath(OrthogonalConnectionRouter.Route(
            start,
            end,
            GetRoutingObstacles()));
    }

    private static PathGeometry CreateOrthogonalPath(IReadOnlyList<Point> points)
    {
        var figure = new PathFigure
        {
            StartPoint = points[0],
            IsClosed = false
        };

        foreach (Point point in points.Skip(1))
        {
            figure.Segments!.Add(new LineSegment { Point = point });
        }

        var geometry = new PathGeometry();
        geometry.Figures!.Add(figure);
        return geometry;
    }

    private IReadOnlyList<Rect> GetRoutingObstacles()
    {
        return _nodes.Select(node => Inflate(GetNodeRect(node), RouteClearance)).ToArray();
    }

    private Point GetConnectionAnchor(NodeConnection connection, bool source)
    {
        if (source)
        {
            List<NodeConnection> group = GetOutputConnections(connection.Source, connection.Output);
            int index = Math.Max(0, group.IndexOf(connection));
            return GetPortAnchor(connection.Source, connection.Output, true, index, Math.Max(1, group.Count));
        }

        List<NodeConnection> inputs = GetInputConnections(connection.Target, connection.Input);
        int inputIndex = Math.Max(0, inputs.IndexOf(connection));
        return GetPortAnchor(connection.Target, connection.Input, false, inputIndex, Math.Max(1, inputs.Count));
    }

    private List<NodeConnection> GetOutputConnections(NodeView source, IOutputPort output)
    {
        return _connections
            .Where(connection => connection.Source == source && connection.Output == output)
            .OrderBy(connection => IndexOfInput(output, connection.Input))
            .ToList();
    }

    private List<NodeConnection> GetInputConnections(NodeView target, IInputPort input)
    {
        return _connections
            .Where(connection => connection.Target == target && connection.Input == input)
            .OrderBy(connection => IndexOfOutput(input, connection.Output))
            .ToList();
    }

    private Point GetPortAnchor(
        NodeView node,
        IPort port,
        bool source,
        int index,
        int count)
    {
        Rect nodeRect = GetNodeRect(node);
        Button? button = port switch
        {
            IOutputPort output => node.FindOutputButton(output),
            IInputPort input => node.FindInputButton(input),
            _ => null
        };
        Point? buttonCenter = button?.TranslatePoint(
            new Point(button.Bounds.Width / 2, button.Bounds.Height / 2),
            this);
        double baseY = buttonCenter?.Y ?? nodeRect.Center.Y;
        double availableHeight = Math.Max(0, nodeRect.Height - 24);
        double spacing = count > 1
            ? Math.Min(PortSpacing, availableHeight / (count - 1))
            : 0;
        double offset = (index - (count - 1) / 2.0) * spacing;
        double y = Math.Clamp(
            baseY + offset,
            nodeRect.Top + Math.Min(12, nodeRect.Height / 2),
            nodeRect.Bottom - Math.Min(12, nodeRect.Height / 2));

        return new Point(source ? nodeRect.Right : nodeRect.Left, y);
    }

    private void CreateConnectionVisuals(NodeConnection connection)
    {
        connection.VisiblePath = CreateVisiblePath(ConnectionBrush);
        connection.HitPath = new Path
        {
            Stroke = Brushes.Transparent,
            StrokeThickness = 16,
            IsHitTestVisible = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            ZIndex = 0
        };
        connection.SourceEndpoint = CreateEndpoint();
        connection.TargetEndpoint = CreateEndpoint();
        connection.ProcessPoint = CreateProcessPoint();

        connection.HitPath.PointerEntered += (_, _) =>
        {
            _hoveredConnection = connection;
            UpdateConnectionVisual(connection);
        };
        connection.HitPath.PointerExited += (_, _) =>
        {
            if (_hoveredConnection == connection)
            {
                _hoveredConnection = null;
            }
            UpdateConnectionVisual(connection);
        };
        connection.HitPath.PointerPressed += (_, args) =>
        {
            SelectNode(null);
            SelectConnection(connection);
            args.Handled = true;
        };
        connection.SourceEndpoint.PointerPressed += (_, args) =>
            BeginEndpointDrag(connection, true, args);
        connection.TargetEndpoint.PointerPressed += (_, args) =>
            BeginEndpointDrag(connection, false, args);
    }

    private void SelectConnection(NodeConnection? connection)
    {
        NodeConnection? previous = _selectedConnection;
        _selectedConnection = connection;

        if (previous is not null)
        {
            previous.SourceEndpoint.IsVisible = false;
            previous.TargetEndpoint.IsVisible = false;
            UpdateConnectionVisual(previous);
        }

        if (connection is not null)
        {
            connection.SourceEndpoint.IsVisible = true;
            connection.TargetEndpoint.IsVisible = true;
            UpdateConnection(connection);
            UpdateConnectionVisual(connection);
        }
    }

    private void UpdateConnectionVisual(NodeConnection connection)
    {
        bool selected = _selectedConnection == connection;
        bool hovered = _hoveredConnection == connection;
        connection.VisiblePath.Stroke = selected
            ? SelectedConnectionBrush
            : hovered ? HoverConnectionBrush : ConnectionBrush;
        connection.VisiblePath.StrokeThickness = selected || hovered ? 3 : 2;
    }

    private static Ellipse CreateEndpoint()
    {
        return new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = Brushes.White,
            Stroke = Brushes.Black,
            StrokeThickness = 2,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsVisible = false,
            ZIndex = 10
        };
    }

    private static Ellipse CreateProcessPoint()
    {
        return new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = Brushes.White,
            Stroke = Brushes.Black,
            StrokeThickness = 2,
            IsHitTestVisible = false,
            IsVisible = false,
            ZIndex = 20
        };
    }

    private static Path CreateVisiblePath(IBrush brush)
    {
        return new Path
        {
            Stroke = brush,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            IsHitTestVisible = false,
            ZIndex = 0
        };
    }

    private void CancelTemporaryConnection()
    {
        if (_temporaryConnection is not null)
        {
            Children.Remove(_temporaryConnection);
        }

        if (_editedConnection is not null)
        {
            _editedConnection.VisiblePath.Opacity = 1;
            _editedConnection.HitPath.IsHitTestVisible = true;
        }

        _highlightedNode?.SetConnectionPreview(_highlightedInput, false);
        _highlightedNode = null;
        _temporaryConnection = null;
        _pendingSource = null;
        _pendingOutput = null;
        _pendingTarget = null;
        _pendingInput = null;
        _editedConnection = null;
        _editingSourceEndpoint = false;
    }

    private IReadOnlyList<Rect> GetOtherNodeRects(NodeView? excluded)
    {
        return _nodes.Where(node => node != excluded).Select(GetNodeRect).ToArray();
    }

    private Rect GetNodeRect(NodeView node)
    {
        Size size = GetNodeSize(node);
        return new Rect(
            double.IsNaN(Canvas.GetLeft(node)) ? node.Item.X : Canvas.GetLeft(node),
            double.IsNaN(Canvas.GetTop(node)) ? node.Item.Y : Canvas.GetTop(node),
            size.Width,
            size.Height);
    }

    private static Size GetNodeSize(NodeView node)
    {
        if (node.Bounds.Width > 0 && node.Bounds.Height > 0)
        {
            return node.Bounds.Size;
        }

        if (node.DesiredSize.Width > 0 && node.DesiredSize.Height > 0)
        {
            return node.DesiredSize;
        }

        return new Size(255, 180);
    }

    private static int IndexOfOutput(IInputPort input, IOutputPort output)
    {
        for (int index = 0; index < input.Sources.Count; index++)
        {
            if (ReferenceEquals(input.Sources[index], output))
            {
                return index;
            }
        }

        return -1;
    }

    private static int IndexOfInput(IOutputPort output, IInputPort input)
    {
        for (int index = 0; index < output.Sources.Count; index++)
        {
            if (ReferenceEquals(output.Sources[index], input))
            {
                return index;
            }
        }

        return -1;
    }

    private static Rect Inflate(Rect rect, double value)
    {
        return new Rect(
            rect.X - value,
            rect.Y - value,
            rect.Width + value * 2,
            rect.Height + value * 2);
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
        private readonly DispatcherTimer _processTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        private readonly Stopwatch _processStopwatch = new();

        // ВРЕМЕННО для теста: каждая связь постоянно находится в процессе.
        private bool _isProcess = true;

        public NodeConnection(
            NodeView source,
            IOutputPort output,
            NodeView target,
            IInputPort input)
        {
            Source = source;
            Output = output;
            Target = target;
            Input = input;
            VisiblePath = null!;
            HitPath = null!;
            SourceEndpoint = null!;
            TargetEndpoint = null!;
            ProcessPoint = null!;
            _processTimer.Tick += ProcessTimer_OnTick;
        }

        public bool IsProcess
        {
            get => _isProcess;
            set
            {
                if (_isProcess == value)
                {
                    return;
                }

                _isProcess = value;

                if (value)
                {
                    StartProcessAnimation();
                }
                else
                {
                    StopProcessAnimation();
                }
            }
        }

        public void StartProcessAnimation()
        {
            _processTimer.Stop();
            _processStopwatch.Reset();

            if (!IsProcess || RouteLength <= 0 || RoutePoints.Count < 2)
            {
                ProcessPoint.IsVisible = false;
                return;
            }

            ProcessPoint.IsVisible = true;
            SetProcessPointPosition(this, 0);
            _processStopwatch.Start();
            _processTimer.Start();
        }

        public void StopProcessAnimation()
        {
            _processTimer.Stop();
            _processStopwatch.Reset();
            ProcessPoint.IsVisible = false;
        }

        private void ProcessTimer_OnTick(object? sender, EventArgs e)
        {
            if (!IsProcess || RouteLength <= 0 || RoutePoints.Count < 2)
            {
                return;
            }

            // Для теста анимация повторяется, а IsProcess остаётся true.
            double distance = _processStopwatch.Elapsed.TotalSeconds
                * ProcessPointSpeed % RouteLength;
            SetProcessPointPosition(this, distance / RouteLength);
        }

        public NodeView Source { get; set; }
        public IOutputPort Output { get; set; }
        public NodeView Target { get; set; }
        public IInputPort Input { get; set; }
        public Path VisiblePath { get; set; }
        public Path HitPath { get; set; }
        public Ellipse SourceEndpoint { get; set; }
        public Ellipse TargetEndpoint { get; set; }
        public Ellipse ProcessPoint { get; set; }
        public IReadOnlyList<Point> RoutePoints { get; set; } = [];
        public double RouteLength { get; set; }
    }
}
