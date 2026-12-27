using System;
using System.Collections.Generic;

namespace CodexModelManager
{
    internal sealed class AppOptions
    {
        public string CodexHome { get; set; }
        public string DevUrl { get; set; }
        public string DebugPort { get; set; }
        public string CapturePath { get; set; }
        public bool OpenSettings { get; set; }
        public bool GatewayOnly { get; set; }

        public static AppOptions Parse(string[] args)
        {
            var options = new AppOptions();
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < args.Length; i++)
            {
                var argument = args[i];
                if (!argument.StartsWith("--")) continue;
                if (argument == "--open-settings")
                {
                    options.OpenSettings = true;
                    continue;
                }
                if (argument == "--gateway-only")
                {
                    options.GatewayOnly = true;
                    continue;
                }
                var equals = argument.IndexOf('=');
                if (equals >= 0)
                {
                    values[argument.Substring(2, equals - 2)] = argument.Substring(equals + 1);
                }
                else if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                {
                    values[argument.Substring(2)] = args[++i];
                }
            }
            string value;
            if (values.TryGetValue("codex-home", out value)) options.CodexHome = value;
            if (values.TryGetValue("dev-url", out value)) options.DevUrl = value;
            if (values.TryGetValue("debug-port", out value)) options.DebugPort = value;
            if (values.TryGetValue("capture", out value)) options.CapturePath = value;
            return options;
        }
    }
}
