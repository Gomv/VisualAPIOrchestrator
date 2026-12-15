using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VisualAPIOrchestrator.Classes.Intarface
{
    public interface IPort
    {
        string Name { get; }
        Type ValueType { get; }
    }

    public interface IInputPort : IPort
    {
    }

    public interface IOutputPort : IPort
    {
    }

    public sealed class InputPort<T> : IInputPort
    {
        public InputPort(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public Type ValueType => typeof(T);

        //Кто подключился
        public List<OutputPort<T>> Sources { get; } =
            new List<OutputPort<T>>();

        public IEnumerable<T> Values =>
            Sources.Select(source => source.Value);
    }

    public sealed class OutputPort<T> : IOutputPort
    {
        public OutputPort(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public Type ValueType => typeof(T);

        //Куда подключили
        public List<InputPort<T>> Sources { get; } =
            new List<InputPort<T>>();

        public T Value { get; set; }
    }
}
