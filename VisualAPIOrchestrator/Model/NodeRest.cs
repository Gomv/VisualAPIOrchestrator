using System;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace VisualAPIOrchestrator.Model
{
    public class NodeRest : Node<HttpWebResponse>
    {
        public override Func<HttpWebResponse> Body { get; set; } => 
        public override Dictionary<string> Input { get; set; }
        public override Dictionary<string> Output { get; set; }
        public override string Answer { get; set; }
    }
}
