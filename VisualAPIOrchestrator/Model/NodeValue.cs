using System.ComponentModel;
using VisualAPIOrchestrator.Classes.Intarface;

namespace VisualAPIOrchestrator.Model
{
    /// <summary>
    /// Хранит произвольное значение и передаёт его в выходной порт.
    /// </summary>
    public class NodeValue : Node
    {
        private object? _value;

        [Category("Значение")]
        [DisplayName("Значение")]
        [Description("Значение, которое выходной порт Value передаст при запуске.")]
        public object? Value
        {
            get => _value;
            set => SetProperty(ref _value, value);
        }

        [Browsable(false)]
        public OutputPort<object?> Result { get; init; }

        [Browsable(false)]
        public override string NameType { get => "Value"; }

        public NodeValue()
        {
            Name = "Value";
            Description = "Stored value";
            Result = new OutputPort<object?>("Value");
            Outputs = Result;
        }

        public NodeValue(object? value) : this()
        {
            Value = value;
        }

        public override void Run()
        {
            Result.Value = Value;
        }
    }
}
