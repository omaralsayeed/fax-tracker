using System;
using System.IO;
using FaxTracker.Core.Data;
using FaxTracker.Core.Documents;
using MySqlConnector;
using Newtonsoft.Json;

namespace FaxTracker.ServerApp
{
    internal sealed class ServerConnectionSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 3306;
        public string Database { get; set; } = "fax_tracker";

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            "server-config.json");

        public static ServerConnectionSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    return JsonConvert.DeserializeObject<ServerConnectionSettings>(json) ?? new ServerConnectionSettings();
                }
            }
            catch
            {
                // Fall back to defaults on corrupt config.
            }

            return new ServerConnectionSettings();
        }

        public void Save()
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        public string BuildConnectionString(string username, string password)
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim(),
                Port = (uint)(Port > 0 ? Port : 3306),
                Database = string.IsNullOrWhiteSpace(Database) ? "fax_tracker" : Database.Trim(),
                UserID = username,
                Password = password,
                CharacterSet = "utf8mb4"
            };
            return builder.ConnectionString;
        }
    }

    internal sealed class ServerServices
    {
        public ServerServices(Db db, string username)
        {
            Db = db;
            Username = username;
            Audit = new AuditRepository(db);
            Accounts = new AccountRepository(db);
            Branches = new BranchRepository(db, Accounts, Audit);
            Soldiers = new SoldierRepository(db, Audit);
            Sources = new SourceRepository(db, Audit);
            Attachments = new AttachmentRepository(db, Audit);
            Delivery = new DeliveryRepository(db, Audit);
            Faxes = new FaxRepository(db, Audit, Attachments);
            Settings = new SettingsRepository(db, Audit);
            Templates = new TemplateRepository(db, Audit);
            Print = new PrintService(
                () => new WordAutomation(),
                (type, ct) => Templates.GetAsync(type, ct),
                ct => Settings.GetAsync(SettingsRepository.LogoKey, ct),
                (attId, stream, ct) => Attachments.CopyToAsync(attId, stream, ct));
        }

        public Db Db { get; }
        public string Username { get; }
        public AuditRepository Audit { get; }
        public AccountRepository Accounts { get; }
        public BranchRepository Branches { get; }
        public SoldierRepository Soldiers { get; }
        public SourceRepository Sources { get; }
        public AttachmentRepository Attachments { get; }
        public DeliveryRepository Delivery { get; }
        public FaxRepository Faxes { get; }
        public SettingsRepository Settings { get; }
        public TemplateRepository Templates { get; }
        public PrintService Print { get; }
    }
}
