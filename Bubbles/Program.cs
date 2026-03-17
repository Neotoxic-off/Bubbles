using Bubbles.Models;
using Bubbles.Services;
using CommandLine;
using Serilog;

namespace Bubbles
{
    public static class Program
    {
        public static async Task Main(string[] args)
        {
            Arguments? arguments = ParseArguments(args);
            LogManager logManager = new LogManager();
            Downloader service = new Downloader();

            if (arguments is not null)
            {
                await service.DownloadAsync(arguments.Input, arguments.Output);
            }

            logManager.Dispose();
        }

        private static Arguments? ParseArguments(string[]? args)
        {
            Arguments? arguments = null;

            if (args is not null)
                Parser.Default
                    .ParseArguments<Arguments>(args)
                    .WithParsed(options => arguments = options);

            return arguments;
        }
    }
}