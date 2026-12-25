namespace BlazorComponents;

using Microsoft.Extensions.Logging;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Tab listener failed. name=[{name}]")]
    public static partial void ErrorTabListenerFailed(this ILogger logger, Exception ex, string name);
}
