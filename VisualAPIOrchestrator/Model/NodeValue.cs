using VisualAPIOrchestrator.Classes.Intarface;

namespace VisualAPIOrchestrator.Model
{
    /// <summary>
    /// Хранит произвольное значение и передаёт его в выходной порт.
    /// </summary>
    public class NodeValue : Node
    {
        public object? Value { get; set; }

        public OutputPort<object?> Result { get; init; }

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
