using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using System;
using System.Text;

namespace Bubbles
{
    public partial class LogManager : IDisposable
    {
        public LogManager()
        {
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .WriteTo.Console(theme: AnsiConsoleTheme.Code)
                .CreateLogger();
        }

        public void Dispose()
        {
            Log.CloseAndFlush();
        }
    }
}
