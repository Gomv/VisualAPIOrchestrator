using System.Collections.Generic;
using VisualAPIOrchestrator.Classes.Intarface;

namespace VisualAPIOrchestrator.Model
{
    public abstract class Node
    {
        public string Name { get; set; }
        public string Description { get; set; }

        public abstract string NameType { get; }

        public List<IInputPort> Inputs { get; } =
            new List<IInputPort>();

        public List<IOutputPort> Outputs { get; } =
            new List<IOutputPort>();

        public abstract void Run();
    }
}
