using System;

namespace RAV.Scripts.Networking.Authentication
{
    internal static class DedicatedServerIdentity
    {
        private static string GetEnvironmentValue(string primaryName, string legacyName)
        {
            string value = Environment.GetEnvironmentVariable(primaryName);
            return string.IsNullOrWhiteSpace(value) ? Environment.GetEnvironmentVariable(legacyName) ?? string.Empty : value;
        }

        internal static bool TryGetServerCredentials(out string serverId, out string credential)
        {
            serverId = GetCommandLineValue("-serverId");
            if (string.IsNullOrWhiteSpace(serverId))
            {
                serverId = GetEnvironmentValue("RAV_SERVER_ID", "WOM_SERVER_ID");
            }
            credential = GetEnvironmentValue("RAV_SERVER_CREDENTIAL", "WOM_SERVER_CREDENTIAL");
            return string.IsNullOrWhiteSpace(serverId) == false
                   && string.IsNullOrWhiteSpace(credential) == false;
        }

        internal static string GetCommandLineValue(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return string.Empty;
            }

            string[] args = System.Environment.GetCommandLineArgs();
            string prefix = key + "=";

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                {
                    continue;
                }

                if (string.Equals(arg, key, System.StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length)
                    {
                        return args[i + 1];
                    }

                    return string.Empty;
                }

                if (arg.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring(prefix.Length);
                }
            }

            return string.Empty;
        }
    }
}
