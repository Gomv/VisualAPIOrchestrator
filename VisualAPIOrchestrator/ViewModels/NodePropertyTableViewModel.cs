using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace VisualAPIOrchestrator.ViewModels;

/// <summary>
/// Таблица пар «ключ — значение» с одной черновой строкой для добавления.
/// </summary>
public sealed class NodePropertyTableViewModel : ObservableObject
{
    private IDictionary<string, string> _dictionary;
    private bool _canAddRows = true;

    public NodePropertyTableViewModel(
        IDictionary<string, string> dictionary,
        string keyColumnName)
    {
        _dictionary = dictionary;
        KeyColumnName = keyColumnName;
        NewKeyPlaceholder = keyColumnName == "Имя" ? "Новое имя" : "Новый ключ";
    }

    public ObservableCollection<NodePropertyRowViewModel> Rows { get; } = [];
    public string KeyColumnName { get; }
    public string NewKeyPlaceholder { get; }

    public bool CanAddRows
    {
        get => _canAddRows;
        private set => SetProperty(ref _canAddRows, value);
    }

    public void Refresh(IDictionary<string, string> dictionary, bool keysLocked)
    {
        _dictionary = dictionary;
        CanAddRows = !keysLocked;
        Rows.Clear();

        foreach (KeyValuePair<string, string> pair in dictionary)
        {
            Rows.Add(new NodePropertyRowViewModel(
                this,
                pair.Key,
                pair.Value,
                isNewRow: false,
                keysLocked));
        }

        EnsureEmptyRow();
    }

    public void RemoveRow(NodePropertyRowViewModel row)
    {
        if (row.IsNewRow || row.IsKeyReadOnly || !Rows.Contains(row))
        {
            return;
        }

        if (row.CommittedKey is not null)
        {
            _dictionary.Remove(row.CommittedKey);
        }

        Rows.Remove(row);
        EnsureEmptyRow();
    }

    internal void ChangeKey(
        NodePropertyRowViewModel row,
        string newKey)
    {
        string normalizedKey = newKey.Trim();

        if (row.IsKeyReadOnly)
        {
            return;
        }

        if (normalizedKey.Length == 0)
        {
            if (!row.IsNewRow && string.IsNullOrEmpty(row.Value))
            {
                RemoveRow(row);
                return;
            }

            row.Error = row.Value.Length > 0
                ? "Укажите ключ или очистите значение."
                : string.Empty;
            return;
        }

        bool isDuplicate = Rows.Any(other => !ReferenceEquals(other, row)
            && !other.IsNewRow
            && string.Equals(other.CommittedKey, normalizedKey, StringComparison.OrdinalIgnoreCase));

        if (isDuplicate)
        {
            row.Error = $"Ключ «{normalizedKey}» уже существует.";
            return;
        }

        if (row.IsNewRow)
        {
            _dictionary.Add(normalizedKey, row.Value);
            row.MarkCommitted(normalizedKey);
            EnsureEmptyRow();
        }
        else if (!string.Equals(row.CommittedKey, normalizedKey, StringComparison.Ordinal))
        {
            string value = row.Value;
            if (row.CommittedKey is not null)
            {
                _dictionary.Remove(row.CommittedKey);
            }

            _dictionary[normalizedKey] = value;
            row.MarkCommitted(normalizedKey);
        }
        else if (row.CommittedKey is not null)
        {
            // Ключ мог быть возвращён к исходному после ошибочного редактирования.
            _dictionary[row.CommittedKey] = row.Value;
        }

        row.Error = string.Empty;
    }

    internal void ChangeValue(NodePropertyRowViewModel row)
    {
        if (row.IsNewRow)
        {
            if (row.Key.Trim().Length == 0)
            {
                row.Error = row.Value.Length > 0 ? "Сначала укажите ключ." : string.Empty;
            }

            return;
        }

        if (row.HasError || row.CommittedKey is null)
        {
            return;
        }

        _dictionary[row.CommittedKey] = row.Value;
        row.Error = string.Empty;
    }

    private void EnsureEmptyRow()
    {
        if (!CanAddRows || Rows.Any(row => row.IsNewRow))
        {
            return;
        }

        Rows.Add(new NodePropertyRowViewModel(
            this,
            string.Empty,
            string.Empty,
            isNewRow: true,
            isKeyReadOnly: false));
    }
}

public sealed partial class NodePropertyRowViewModel : ObservableObject
{
    private readonly NodePropertyTableViewModel _table;
    private string _key;
    private string _value;
    private bool _isNewRow;
    private bool _isKeyReadOnly;

    public NodePropertyRowViewModel(
        NodePropertyTableViewModel table,
        string key,
        string value,
        bool isNewRow,
        bool isKeyReadOnly)
    {
        _table = table;
        _key = key;
        _value = value;
        _isNewRow = isNewRow;
        _isKeyReadOnly = isKeyReadOnly;
        CommittedKey = isNewRow ? null : key;
    }

    public string Key
    {
        get => _key;
        set
        {
            value ??= string.Empty;
            if (!SetProperty(ref _key, value))
            {
                return;
            }

            _table.ChangeKey(this, value);
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            value ??= string.Empty;
            if (!SetProperty(ref _value, value))
            {
                return;
            }

            _table.ChangeValue(this);
        }
    }

    public string? CommittedKey { get; private set; }
    public string KeyPlaceholder => IsNewRow ? _table.NewKeyPlaceholder : string.Empty;
    public string ValuePlaceholder => IsNewRow ? "Значение" : string.Empty;
    public bool CanDeleteRow => !IsNewRow && !IsKeyReadOnly;
    public bool HasError => !string.IsNullOrEmpty(Error);

    public bool IsNewRow
    {
        get => _isNewRow;
        private set
        {
            if (SetProperty(ref _isNewRow, value))
            {
                OnPropertyChanged(nameof(KeyPlaceholder));
                OnPropertyChanged(nameof(ValuePlaceholder));
                OnPropertyChanged(nameof(CanDeleteRow));
            }
        }
    }

    public bool IsKeyReadOnly
    {
        get => _isKeyReadOnly;
        private set
        {
            if (SetProperty(ref _isKeyReadOnly, value))
            {
                OnPropertyChanged(nameof(CanDeleteRow));
            }
        }
    }

    [ObservableProperty]
    public partial string Error { get; set; } = string.Empty;

    public void Remove()
    {
        _table.RemoveRow(this);
    }

    internal void MarkCommitted(string key)
    {
        CommittedKey = key;
        IsNewRow = false;
        IsKeyReadOnly = false;
        OnPropertyChanged(nameof(CommittedKey));
    }

    partial void OnErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
    }
}
