using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using VisualAPIOrchestrator.Classes;
using VisualAPIOrchestrator.Enum;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.ViewModels;

/// <summary>
/// Модель панели свойств. Редакторы создаются по публичным свойствам Node,
/// а атрибуты Category/DisplayName/Description задают представление в сетке.
/// </summary>
public sealed class NodePropertiesViewModel : ObservableObject
{
    private static readonly string[] CategoryOrder =
    [
        "Общие",
        "Значение",
        "Логика",
        "HTTP-запрос",
        "Содержимое",
        "Авторизация",
        "Прочее"
    ];

    private static readonly string[] HttpRequestPropertyOrder =
    [
        nameof(NodeRest.Url),
        nameof(NodeRest.Type),
        nameof(NodeRest.Headers),
        nameof(NodeRest.Accept),
        nameof(NodeRest.Cookies),
        nameof(NodeRest.Timeout)
    ];

    private static readonly string[] AuthorizationPropertyOrder =
    [
        nameof(NodeRest.AuthorizationType),
        nameof(NodeRest.Token),
        nameof(NodeRest.UserName),
        nameof(NodeRest.Password)
    ];

    private NodeItemViewModel? _selectedNode;
    private NodePropertyItemViewModel? _selectedProperty;

    public ObservableCollection<NodePropertyGroupViewModel> Groups { get; } = [];

    public NodeItemViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value))
            {
                return;
            }

            if (_selectedNode?.Model is INotifyPropertyChanged oldModel)
            {
                oldModel.PropertyChanged -= Model_OnPropertyChanged;
            }

            _selectedNode = value;
            SelectedProperty = null;
            Groups.Clear();

            if (_selectedNode is not null)
            {
                BuildProperties(_selectedNode.Model);
                _selectedNode.Model.PropertyChanged += Model_OnPropertyChanged;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedNode));
            NotifyNodePresentationChanged();
        }
    }

    public NodePropertyItemViewModel? SelectedProperty
    {
        get => _selectedProperty;
        set
        {
            if (ReferenceEquals(_selectedProperty, value))
            {
                return;
            }

            if (_selectedProperty is not null)
            {
                _selectedProperty.IsSelected = false;
            }

            _selectedProperty = value;

            if (_selectedProperty is not null)
            {
                _selectedProperty.IsSelected = true;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedProperty));
        }
    }

    public bool HasSelectedNode => SelectedNode is not null;
    public bool HasSelectedProperty => SelectedProperty is not null;
    public string SelectedNodeName => SelectedNode?.Model.Name ?? string.Empty;
    public string SelectedNodeType => SelectedNode?.Model switch
    {
        NodeValue => "Переменная",
        NodeRest => "REST API",
        NodeIf => "Условие",
        _ => "Блок"
    };

    public string SelectedNodeBadgeText => SelectedNode?.Model switch
    {
        NodeRest rest => rest.Type.ToString().ToUpperInvariant(),
        NodeValue => "V",
        NodeIf => "?",
        _ => "N"
    };

    public string SelectedNodeAccent => SelectedNode?.Model switch
    {
        NodeRest rest => HttpMethodStyles.For(rest.Type).Foreground,
        NodeValue => "#F59E0B",
        NodeIf => "#10B981",
        _ => "#64748B"
    };

    public string SelectedNodeBadgeBackground => SelectedNode?.Model switch
    {
        NodeRest rest => HttpMethodStyles.For(rest.Type).Background,
        NodeValue => "#FEF3C7",
        NodeIf => "#D1FAE5",
        _ => "#E2E8F0"
    };

    public double SelectedNodeBadgeWidth => SelectedNode?.Model is NodeRest ? 50 : 34;
    public double SelectedNodeBadgeFontSize => SelectedNode?.Model is NodeRest ? 9 : 15;

    private void NotifyNodePresentationChanged()
    {
        OnPropertyChanged(nameof(SelectedNodeName));
        OnPropertyChanged(nameof(SelectedNodeType));
        OnPropertyChanged(nameof(SelectedNodeBadgeText));
        OnPropertyChanged(nameof(SelectedNodeAccent));
        OnPropertyChanged(nameof(SelectedNodeBadgeBackground));
        OnPropertyChanged(nameof(SelectedNodeBadgeWidth));
        OnPropertyChanged(nameof(SelectedNodeBadgeFontSize));
    }

    private void BuildProperties(Node model)
    {
        NodePropertyItemViewModel[] properties = model.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0
                && property.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false)
            .Select(property => new NodePropertyItemViewModel(model, property))
            .OrderBy(item => CategoryIndex(item.Category))
            .ThenBy(item => PropertyIndex(item.PropertyName))
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCulture)
            .ToArray();

        foreach (IGrouping<string, NodePropertyItemViewModel> group in properties
                     .GroupBy(item => item.Category))
        {
            Groups.Add(new NodePropertyGroupViewModel(group.Key, group));
        }
    }

    private void Model_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        NotifyNodePresentationChanged();

        if (string.IsNullOrEmpty(e.PropertyName))
        {
            foreach (NodePropertyItemViewModel item in Groups.SelectMany(group => group.Items))
            {
                item.RefreshFromModel();
            }

            return;
        }

        foreach (NodePropertyItemViewModel item in Groups.SelectMany(group => group.Items)
                     .Where(item => item.PropertyName == e.PropertyName
                         || (e.PropertyName == nameof(NodeRest.AuthorizationType)
                             && item.Category == "Авторизация")))
        {
            item.RefreshFromModel();
        }

        if (SelectedProperty?.IsVisible == false)
        {
            SelectedProperty = null;
        }
    }

    private static int CategoryIndex(string category)
    {
        int index = Array.IndexOf(CategoryOrder, category);
        return index >= 0 ? index : CategoryOrder.Length - 1;
    }

    private static int PropertyIndex(string propertyName)
    {
        int index = Array.IndexOf(HttpRequestPropertyOrder, propertyName);
        if (index >= 0)
        {
            return index;
        }

        index = Array.IndexOf(AuthorizationPropertyOrder, propertyName);
        return index >= 0 ? index : int.MaxValue;
    }
}

public sealed class NodePropertyGroupViewModel
{
    public NodePropertyGroupViewModel(
        string name,
        IEnumerable<NodePropertyItemViewModel> items)
    {
        Name = name;
        Items = new ObservableCollection<NodePropertyItemViewModel>(items);
    }

    public string Name { get; }
    public ObservableCollection<NodePropertyItemViewModel> Items { get; }
}

public sealed partial class NodePropertyItemViewModel : ObservableObject
{
    private readonly object _target;
    private readonly PropertyInfo _property;

    public NodePropertyItemViewModel(object target, PropertyInfo property)
    {
        _target = target;
        _property = property;
        Category = property.GetCustomAttribute<CategoryAttribute>()?.Category ?? "Прочее";
        DisplayName = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name;
        Description = property.GetCustomAttribute<DescriptionAttribute>()?.Description
            ?? $"Свойство {DisplayName}.";
        Options = IsEnum
            ? System.Enum.GetValues(property.PropertyType)
                .Cast<object>()
                .Select(CreateEnumOption)
                .ToArray()
            : CreateChoiceOptions(property);

        if (IsDictionary
            && _property.GetValue(_target) is IDictionary<string, string> dictionary)
        {
            Table = new NodePropertyTableViewModel(
                dictionary,
                _property.Name == nameof(NodeRest.Cookies) ? "Имя" : "Ключ");
            Table.Refresh(dictionary, AreTableKeysLocked);
        }
    }

    public string PropertyName => _property.Name;
    public string Category { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public IReadOnlyList<EnumOption> Options { get; }
    public NodePropertyTableViewModel? Table { get; }

    public bool IsEnum => _property.PropertyType.IsEnum;
    public bool IsBoolean => _property.PropertyType == typeof(bool);
    public bool IsDictionary =>
        typeof(IDictionary<string, string>).IsAssignableFrom(_property.PropertyType);
    public bool IsReadOnly => !_property.CanWrite && !IsDictionary;
    public bool IsTextEditor => !IsReadOnly && !IsDictionary && Options.Count == 0 && !IsBoolean;
    public bool IsEnumEditor => !IsReadOnly && IsEnum;
    public bool IsChoiceEditor => !IsReadOnly && !IsEnum && Options.Count > 0;
    public bool IsComboBoxEditor => IsEnumEditor || IsChoiceEditor;
    public bool IsBooleanEditor => !IsReadOnly && IsBoolean;
    public bool IsMultiline =>
        _property.Name is nameof(Node.Description) or nameof(NodeRest.Body);
    public double EditorHeight => IsMultiline ? 68 : 32;
    public string Placeholder => string.Empty;

    public bool IsVisible => _target is not NodeRest rest || _property.Name switch
    {
        nameof(NodeRest.Token) => rest.AuthorizationType == EAuthorization.Bearer,
        nameof(NodeRest.UserName) or nameof(NodeRest.Password) =>
            rest.AuthorizationType == EAuthorization.Basic,
        _ => true
    };

    private bool AreTableKeysLocked => _property.Name == nameof(NodeRest.Headers)
        && _target is NodeRest { AreHeadersFromUrl: true };

    [ObservableProperty]
    public partial string Error { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public bool HasError => !string.IsNullOrEmpty(Error);

    public string TextValue
    {
        get => FormatEditableValue(_property.GetValue(_target));
        set
        {
            if (IsReadOnly || IsDictionary)
            {
                return;
            }

            try
            {
                object? converted = ConvertText(value, _property.PropertyType);
                _property.SetValue(_target, converted);
                Error = string.Empty;
                RefreshFromModel();
            }
            catch (Exception exception) when (exception is FormatException
                or InvalidCastException or OverflowException or ArgumentException
                or TargetInvocationException)
            {
                Error = exception.InnerException?.Message ?? exception.Message;
            }
        }
    }

    public bool BooleanValue
    {
        get => _property.GetValue(_target) is true;
        set
        {
            if (!IsReadOnly && BooleanValue != value)
            {
                _property.SetValue(_target, value);
                RefreshFromModel();
            }
        }
    }

    public EnumOption? SelectedOption
    {
        get
        {
            object? value = _property.GetValue(_target);
            return Options.FirstOrDefault(option => Equals(option.Value, value));
        }
        set
        {
            if (!IsReadOnly && value is not null && !Equals(value.Value, _property.GetValue(_target)))
            {
                _property.SetValue(_target, value.Value);
                RefreshFromModel();
            }
        }
    }

    public string DisplayValue
    {
        get
        {
            object? value = _property.GetValue(_target);
            return IsEnum
                ? Options.FirstOrDefault(option => Equals(option.Value, value))?.Name ?? "—"
                : FormatEditableValue(value) is { Length: > 0 } text ? text : "—";
        }
    }

    public void RefreshFromModel()
    {
        if (Table is not null
            && _property.GetValue(_target) is IDictionary<string, string> dictionary)
        {
            Table.Refresh(dictionary, AreTableKeysLocked);
        }

        OnPropertyChanged(nameof(TextValue));
        OnPropertyChanged(nameof(BooleanValue));
        OnPropertyChanged(nameof(SelectedOption));
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(IsVisible));
    }

    partial void OnErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    private static object? ConvertText(string? text, Type destinationType)
    {
        if (destinationType == typeof(string) || destinationType == typeof(object))
        {
            return text ?? string.Empty;
        }

        Type underlyingType = Nullable.GetUnderlyingType(destinationType) ?? destinationType;
        if (string.IsNullOrWhiteSpace(text) && underlyingType != destinationType)
        {
            return null;
        }

        return Convert.ChangeType(text, underlyingType, CultureInfo.CurrentCulture);
    }

    private static string FormatEditableValue(object? value)
    {
        return value switch
        {
            null => string.Empty,
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    private static IReadOnlyList<EnumOption> CreateChoiceOptions(PropertyInfo property)
    {
        string[] values = property.Name switch
        {
            nameof(NodeRest.Accept) =>
            [
                "application/json",
                "application/xml",
                "text/plain",
                "text/html",
                "application/octet-stream",
                "*/*"
            ],
            nameof(NodeRest.ContentType) =>
            [
                "application/json; charset=utf-8",
                "application/json",
                "application/xml; charset=utf-8",
                "text/xml; charset=utf-8",
                "text/plain; charset=utf-8",
                "application/x-www-form-urlencoded",
                "application/octet-stream"
            ],
            _ => []
        };

        return values.Select(value => new EnumOption(value, value)).ToArray();
    }

    private static EnumOption CreateEnumOption(object value)
    {
        string name = value switch
        {
            EAuthorization.None => "Нет",
            EAuthorization.Bearer => "Bearer",
            EAuthorization.Basic => "Basic",
            ERest.Post => "POST",
            ERest.Get => "GET",
            ERest.Patch => "PATCH",
            ERest.Put => "PUT",
            ERest.Delete => "DELETE",
            ELogic.And => "AND — все истинны",
            ELogic.Or => "OR — хотя бы одно",
            ELogic.Xor => "XOR — исключающее или",
            ELogic.Not => "NOT — отрицание",
            ELogic.Equal => "Equal — равно",
            ELogic.NotEqual => "NotEqual — не равно",
            ELogic.Greater => "Greater — больше",
            ELogic.GreaterOrEqual => "GreaterOrEqual — больше или равно",
            ELogic.Less => "Less — меньше",
            ELogic.LessOrEqual => "LessOrEqual — меньше или равно",
            _ => value.ToString() ?? string.Empty
        };

        if (value is ERest method)
        {
            HttpMethodStyle style = HttpMethodStyles.For(method);
            return new EnumOption(value, name, style.Foreground, style.Background);
        }

        return new EnumOption(value, name);
    }
}

public sealed record EnumOption(
    object Value,
    string Name,
    string Foreground = "#1E293B",
    string Background = "Transparent")
{
    public override string ToString() => Name;
}
