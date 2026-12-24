using VisualAPIOrchestrator.Enum;

namespace VisualAPIOrchestrator.Classes;

public sealed record HttpMethodStyle(string Foreground, string Background);

public static class HttpMethodStyles
{
    public static HttpMethodStyle For(ERest method)
    {
        return method switch
        {
            ERest.Get => new HttpMethodStyle("#2563EB", "#EFF6FF"),
            ERest.Post => new HttpMethodStyle("#16A34A", "#F0FDF4"),
            ERest.Put => new HttpMethodStyle("#D97706", "#FFFBEB"),
            ERest.Patch => new HttpMethodStyle("#7C3AED", "#F5F3FF"),
            ERest.Delete => new HttpMethodStyle("#DC2626", "#FEF2F2"),
            _ => new HttpMethodStyle("#475569", "#F1F5F9")
        };
    }
}
