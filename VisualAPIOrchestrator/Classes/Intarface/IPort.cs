using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VisualAPIOrchestrator.Classes.Intarface
{
    public interface IPort
    {
        string Name { get; }
        Type ValueType { get; }
    }

    public interface IInputPort : IPort
    {
        IReadOnlyList<IOutputPort> Sources { get; }

        bool CanConnect(IOutputPort output);
        void AddSource(IOutputPort output);

        // Индексное удаление сохраняет порядок остальных входных связей.
        void RemoveSourceAt(int index);
    }

    public interface IOutputPort : IPort
    {
        IReadOnlyList<IInputPort> Sources { get; }
        object? UntypedValue { get; }

        void AddTarget(IInputPort input);
        void RemoveTarget(IInputPort input);
        void MoveTarget(int oldIndex, int newIndex);
    }

    public sealed class InputPort<T> : IInputPort
    {
        public InputPort(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public Type ValueType => typeof(T);

        // Хранение через интерфейс позволяет, например, подключить
        // OutputPort<HttpWebResponse> к InputPort<object?> без хардкода Node.
        public List<IOutputPort> Sources { get; } =
            new List<IOutputPort>();

        IReadOnlyList<IOutputPort> IInputPort.Sources => Sources;

        public IEnumerable<T> Values => Sources.Select(ConvertValue);

        public bool CanConnect(IOutputPort output)
        {
            if (output is null)
            {
                return false;
            }

            // object принимает любой выход. Выход object также допускается:
            // фактическое значение проверяется и преобразуется при чтении Values.
            return ValueType == typeof(object)
                || output.ValueType == typeof(object)
                || ValueType.IsAssignableFrom(output.ValueType);
        }

        public void AddSource(IOutputPort output)
        {
            if (!CanConnect(output))
            {
                throw new InvalidOperationException(
                    $"Выход типа '{output.ValueType}' несовместим со входом '{Name}' ({ValueType}).");
            }

            if (!Sources.Contains(output))
            {
                Sources.Add(output);
            }
        }

        public void RemoveSourceAt(int index)
        {
            Sources.RemoveAt(index);
        }

        private T ConvertValue(IOutputPort source)
        {
            object? value = source.UntypedValue;

            if (value is T typedValue)
            {
                return typedValue;
            }

            if (value is null)
            {
                if (default(T) is null)
                {
                    return default!;
                }

                throw new InvalidOperationException(
                    $"Вход '{Name}' ({ValueType}) получил null, который нельзя преобразовать.");
            }

            Type targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

            try
            {
                object converted = targetType.IsEnum
                    ? System.Enum.Parse(targetType, value.ToString() ?? string.Empty, ignoreCase: true)
                    : Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
                return (T)converted;
            }
            catch (Exception exception) when (exception is InvalidCastException
                or FormatException or OverflowException or ArgumentException)
            {
                throw new InvalidOperationException(
                    $"Значение типа '{value.GetType()}' нельзя преобразовать для входа '{Name}' ({ValueType}).",
                    exception);
            }
        }
    }

    public sealed class OutputPort<T> : IOutputPort
    {
        public OutputPort(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public Type ValueType => typeof(T);

        // Порядок списка задаёт порядок выдачи подключённым блокам.
        public List<IInputPort> Sources { get; } =
            new List<IInputPort>();

        IReadOnlyList<IInputPort> IOutputPort.Sources => Sources;

        public T Value { get; set; } = default!;

        public object? UntypedValue => Value;

        public void AddTarget(IInputPort input)
        {
            if (!input.CanConnect(this))
            {
                throw new InvalidOperationException(
                    $"Вход '{input.Name}' типа '{input.ValueType}' несовместим с выходом '{Name}' ({ValueType}).");
            }

            if (!Sources.Contains(input))
            {
                Sources.Add(input);
            }
        }

        public void RemoveTarget(IInputPort input)
        {
            Sources.Remove(input);
        }

        public void MoveTarget(int oldIndex, int newIndex)
        {
            if (oldIndex < 0 || oldIndex >= Sources.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(oldIndex));
            }

            if (newIndex < 0 || newIndex >= Sources.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(newIndex));
            }

            if (oldIndex == newIndex)
            {
                return;
            }

            IInputPort input = Sources[oldIndex];
            Sources.RemoveAt(oldIndex);
            Sources.Insert(newIndex, input);
        }
    }
}
