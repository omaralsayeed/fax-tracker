using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Api;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using Newtonsoft.Json;

namespace FaxTracker.ServerApp
{
    internal sealed class ServerConnectionSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5080;

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            "server-config.json");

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

        public static ServerConnectionSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var loaded = JsonConvert.DeserializeObject<ServerConnectionSettings>(json);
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

            return new ServerConnectionSettings();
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
    }

    internal sealed class ServerServices
    {
        public ServerServices(FaxTrackerApiClient api, string username)
        {
            Api = api ?? throw new ArgumentNullException(nameof(api));
            Username = username;
            Audit = new AuditApiAdapter(api);
            Branches = new BranchApiAdapter(api);
            Soldiers = new SoldierApiAdapter(api);
            Sources = new SourceApiAdapter(api);
            Attachments = new AttachmentApiAdapter(api);
            Delivery = new DeliveryApiAdapter(api);
            Faxes = new FaxApiAdapter(api);
            Settings = new SettingsApiAdapter(api);
            Templates = new TemplatesApiAdapter(api);
            Print = new PrintService(
                () => new WordAutomation(),
                (type, ct) => api.GetTemplateAsync(type, ct),
                ct => api.GetSettingAsync(FaxTrackerApiClient.LogoKey, ct),
                (attId, stream, ct) => api.CopyAttachmentToAsync(attId, stream, ct));
        }

        public FaxTrackerApiClient Api { get; }
        public string Username { get; }
        public AuditApiAdapter Audit { get; }
        public BranchApiAdapter Branches { get; }
        public SoldierApiAdapter Soldiers { get; }
        public SourceApiAdapter Sources { get; }
        public AttachmentApiAdapter Attachments { get; }
        public DeliveryApiAdapter Delivery { get; }
        public FaxApiAdapter Faxes { get; }
        public SettingsApiAdapter Settings { get; }
        public TemplatesApiAdapter Templates { get; }
        public PrintService Print { get; }
    }

    internal sealed class AuditApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public AuditApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<Page<AuditEntry>> SearchAsync(
            DateTime? from, DateTime? to, string? actor, AuditAction? action, string? registryNo, int page, CancellationToken ct = default) =>
            _api.SearchAuditAsync(from, to, actor, action, registryNo, page, ct);
    }

    internal sealed class BranchApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public BranchApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<IReadOnlyList<Branch>> ListAsync(bool includeInactive, CancellationToken ct = default) =>
            _api.ListBranchesAsync(includeInactive, ct);

        public Task<int> AddAsync(string name, string username, string password, CancellationToken ct = default) =>
            _api.AddBranchAsync(name, username, password, ct);

        public Task SetActiveAsync(int id, bool active, CancellationToken ct = default) =>
            _api.SetBranchActiveAsync(id, active, ct);

        public Task UpdateAsync(int id, string name, string? newPassword = null, CancellationToken ct = default) =>
            _api.UpdateBranchAsync(id, name, newPassword, ct);

        public Task ResetPasswordAsync(int branchId, string newPassword, CancellationToken ct = default) =>
            _api.ResetBranchPasswordAsync(branchId, newPassword, ct);

        public Task DeleteAsync(int id, CancellationToken ct = default) =>
            _api.DeleteBranchAsync(id, ct);
    }

    internal sealed class SoldierApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public SoldierApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<IReadOnlyList<Soldier>> ListActiveAsync(int branchId, CancellationToken ct = default) =>
            _api.ListActiveSoldiersAsync(branchId, ct);

        public Task<Dictionary<int, int>> GetActiveCountsAsync(CancellationToken ct = default) =>
            _api.GetSoldierCountsAsync(ct);

        public Task<int> AddAsync(Soldier soldier, CancellationToken ct = default) =>
            _api.AddSoldierAsync(soldier, ct);

        public Task UpdateAsync(Soldier soldier, CancellationToken ct = default) =>
            _api.UpdateSoldierAsync(soldier, ct);

        public Task<int> DischargeDueAsync(CancellationToken ct = default) =>
            _api.DischargeDueAsync(ct);
    }

    internal sealed class SourceApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public SourceApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<IReadOnlyList<Source>> ListAsync(CancellationToken ct = default) =>
            _api.ListSourcesAsync(ct);

        public Task<int> AddAsync(string name, CancellationToken ct = default) =>
            _api.AddSourceAsync(name, ct);

        public Task RenameAsync(int id, string name, CancellationToken ct = default) =>
            _api.RenameSourceAsync(id, name, ct);

        public Task DeleteAsync(int id, CancellationToken ct = default) =>
            _api.DeleteSourceAsync(id, ct);
    }

    internal sealed class AttachmentApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public AttachmentApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<IReadOnlyList<AttachmentInfo>> ListAsync(int faxId, CancellationToken ct = default) =>
            _api.ListAttachmentsAsync(faxId, ct);

        public Task CopyToAsync(int attachmentId, Stream target, CancellationToken ct = default) =>
            _api.CopyAttachmentToAsync(attachmentId, target, ct);

        public Task RemoveAsync(int attachmentId, CancellationToken ct = default) =>
            _api.RemoveAttachmentAsync(attachmentId, ct);
    }

    internal sealed class DeliveryApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public DeliveryApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task DeliverAsync(int faxId, int branchId, int soldierId, DateTime? receivedAt, CancellationToken ct = default) =>
            _api.DeliverAsync(faxId, branchId, soldierId, receivedAt, ct);

        public Task<BulkResult> DeliverManyAsync(IReadOnlyList<int> faxIds, int branchId, int soldierId, DateTime? receivedAt, CancellationToken ct = default) =>
            _api.DeliverManyAsync(faxIds, branchId, soldierId, receivedAt, ct);
    }

    internal sealed class FaxApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public FaxApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<string?> PreviewNextRegistryNoAsync(CancellationToken ct = default) =>
            _api.PreviewNextRegistryNoAsync(ct);

        public Task<int> CreateAsync(FaxInput input, IReadOnlyList<PreparedFile>? attachments = null, CancellationToken ct = default) =>
            _api.CreateFaxAsync(input, attachments, ct);

        public Task<FaxDetails?> GetAsync(int id, CancellationToken ct = default) =>
            _api.GetFaxAsync(id, ct);

        public Task UpdateAsync(int id, FaxInput input, IReadOnlyList<PreparedFile>? added = null, IReadOnlyList<int>? removed = null, CancellationToken ct = default) =>
            _api.UpdateFaxAsync(id, input, added, removed, ct);

        public Task SetArchivedAsync(IReadOnlyList<int> ids, bool archived, CancellationToken ct = default) =>
            _api.SetArchivedAsync(ids, archived, ct);

        public Task TrashAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            _api.TrashAsync(ids, ct);

        public Task RestoreAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            _api.RestoreAsync(ids, ct);

        public Task PurgeAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            _api.PurgeAsync(ids, ct);

        public Task MarkPresentedAsync(int faxId, CancellationToken ct = default) =>
            _api.MarkPresentedAsync(faxId, ct);

        public Task<Page<FaxRow>> SearchAsync(FaxScope scope, FaxFilter? filter, bool presentationsOnly, int page, CancellationToken ct = default) =>
            _api.SearchFaxesAsync(scope, filter, presentationsOnly, page, ct);
    }

    internal sealed class SettingsApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public SettingsApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<byte[]?> GetAsync(string key, CancellationToken ct = default) =>
            _api.GetSettingAsync(key, ct);

        public Task SetAsync(string key, byte[] value, CancellationToken ct = default) =>
            _api.SetSettingAsync(key, value, ct);

        public Task<int> GetReminderMinutesAsync(CancellationToken ct = default) =>
            _api.GetReminderMinutesAsync(ct);

        public Task SetReminderMinutesAsync(int minutes, CancellationToken ct = default) =>
            _api.SetReminderMinutesAsync(minutes, ct);
    }

    internal sealed class TemplatesApiAdapter
    {
        private readonly FaxTrackerApiClient _api;
        public TemplatesApiAdapter(FaxTrackerApiClient api) => _api = api;

        public Task<byte[]> GetAsync(TemplateType type, CancellationToken ct = default) =>
            _api.GetTemplateAsync(type, ct);

        public Task SaveAsync(TemplateType type, byte[] docxBytes, CancellationToken ct = default) =>
            _api.SaveTemplateAsync(type, docxBytes, ct);

        public Task ResetAsync(TemplateType type, CancellationToken ct = default) =>
            _api.ResetTemplateAsync(type, ct);
    }
}
