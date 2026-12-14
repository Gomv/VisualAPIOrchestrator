using System;
using System.Collections.Generic;
using System.Text;

namespace VisualAPIOrchestrator.Model
{
    public abstract class Node<T>
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public abstract Func<T> Body { get; set; }
        public abstract Dictionary<Node<T>, T> Input { get; set; }
        public abstract Dictionary<Node<T>, T> Output { get; set; }
        public abstract T Answer { get; set; }
    }
}
