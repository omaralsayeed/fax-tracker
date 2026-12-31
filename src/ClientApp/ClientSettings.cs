using System;
using System.IO;
using FaxTracker.Core.Api;
using Newtonsoft.Json;

namespace FaxTracker.ClientApp
{
    internal sealed class ClientConnectionSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5080;
        public bool AutoStartConfigured { get; set; }

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            "client-config.json");

        public static ClientConnectionSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var loaded = JsonConvert.DeserializeObject<ClientConnectionSettings>(json);
                    if (loaded != null)
                    {
                        if (string.IsNullOrWhiteSpace(loaded.Host))
                            loaded.Host = "127.0.0.1";
                        // Migrate legacy DB port 3306 configs to default API port 5080.
                        if (loaded.Port <= 0 || loaded.Port > 65535 || loaded.Port == 3306)
                            loaded.Port = 5080;
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to defaults on corrupt config.
            }

            return new ClientConnectionSettings();
        }

        public void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch
            {
                // Config persistence must never block login.
            }
        }

        public string DisplayHost => Port == 5080 ? Host : $"{Host}:{Port}";

        public void ApplyHostInput(string? raw)
        {
            var text = string.IsNullOrWhiteSpace(raw) ? "127.0.0.1" : raw!.Trim();
            if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                text = text.Substring("http://".Length);
            else if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                text = text.Substring("https://".Length);
            text = text.TrimEnd('/');

            var port = Port > 0 && Port <= 65535 ? Port : 5080;

            var colon = text.LastIndexOf(':');
            if (colon > 0 && colon < text.Length - 1 &&
                int.TryParse(text.Substring(colon + 1), out var parsed) &&
                parsed > 0 && parsed <= 65535)
            {
                port = parsed;
                text = text.Substring(0, colon).Trim();
            }

            Host = string.IsNullOrWhiteSpace(text) ? "127.0.0.1" : text;
            Port = port;
        }

        public string BuildBaseUrl() => FaxTrackerApiClient.BuildBaseUrl(Host, Port);
    }
}
