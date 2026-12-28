using System;
using System.Text;

namespace TiaMcpServer
{
    /// <summary>
    /// Request body decoding. JSON-RPC / MCP specifies that the message body is UTF-8, but
    /// <see cref="System.Net.HttpListenerRequest.ContentEncoding"/> returns
    /// <see cref="Encoding.Default"/> (GBK/CP936 on Chinese Windows) instead of null when Content-Type
    /// omits charset, so a `req.ContentEncoding ?? Encoding.UTF8` fallback never triggers:
    /// UTF-8 bytes get decoded as GBK, turning U+00A0 into a garbled character and corrupting non-ASCII paths and comments.
    /// Default must be UTF-8; only honor another encoding when the client explicitly specifies charset.
    /// </summary>
    internal static class HttpBodyEncoding
    {
        internal static Encoding Resolve(string? contentType)
        {
            string? ct = contentType;
            if (ct != null && ct.Length > 0)
            {
                int at = ct.IndexOf("charset", StringComparison.OrdinalIgnoreCase);
                if (at >= 0)
                {
                    int eq = ct.IndexOf('=', at);
                    if (eq > 0)
                    {
                        string name = ct.Substring(eq + 1).Trim();
                        int semi = name.IndexOf(';');
                        if (semi >= 0) name = name.Substring(0, semi).Trim();
                        name = name.Trim('"', '\'');
                        if (name.Length > 0)
                        {
                            try { return Encoding.GetEncoding(name); }
                            catch (ArgumentException) { }
                            catch (NotSupportedException) { }
                        }
                    }
                }
            }
            return Encoding.UTF8;
        }
    }
}
