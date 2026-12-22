using System.Collections.Generic;
using System.Linq;
using VisualAPIOrchestrator.Classes.Intarface;

namespace VisualAPIOrchestrator.Model
{
    public abstract class Node
    {
        public string Name { get; set; }
        public string Description { get; set; }

        public abstract string NameType { get; }

        // Наследник сам создаёт порты и один раз связывает их с базовым узлом.
        // null у Inputs означает, что блок только отправляет значения.
        protected IInputPort? Inputs { get; init; }

        protected IOutputPort? Outputs { get; init; }

        // Наружу доступны только перечисления для чтения, а не ссылки Node.
        public IReadOnlyList<IInputPort>? GetInputs()
        {
            IInputPort[] inputs = EnumerateInputs().ToArray();
            return Inputs is null && inputs.Length == 0 ? null : inputs;
        }

        public IReadOnlyList<IOutputPort> GetOutputs() => EnumerateOutputs().ToArray();

        // NodeRest дополняет постоянный вход динамическими параметрами URL.
        protected virtual IEnumerable<IInputPort> EnumerateInputs()
        {
            if (Inputs is not null)
            {
                yield return Inputs;
            }
        }

        protected virtual IEnumerable<IOutputPort> EnumerateOutputs()
        {
            if (Outputs is not null)
            {
                yield return Outputs;
            }
        }

        public abstract void Run();
    }
}
