namespace LemkeLab.Dashboard;

public static class PortPolicy
{
    // Do not infer this from Host/X-Forwarded-Port: only the actual socket is trusted.
    public static bool Allows(int localPort, PathString path, string method, PortSettings ports)
    {
        var ingest = string.Equals(path.Value, "/internal/snapshot", StringComparison.Ordinal);
        if (localPort == ports.Ingest)
            return ingest && HttpMethods.IsPost(method);
        if (localPort == ports.Ui)
            return !path.StartsWithSegments("/internal", StringComparison.OrdinalIgnoreCase)
                && (HttpMethods.IsGet(method) || HttpMethods.IsHead(method));
        return false;
    }
}
