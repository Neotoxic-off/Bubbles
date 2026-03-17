using CommandLine;

namespace Bubbles.Models
{
    public class Arguments
    {
        [Option('i', "input", Required = true, HelpText = "url to index.m3u8")]
        public string Input { get; set; } = string.Empty;

        [Option('o', "output", Required = false, Default = "output.ts", HelpText = "output file (.ts)")]
        public string Output { get; set; } = "output.ts";
    }
}
