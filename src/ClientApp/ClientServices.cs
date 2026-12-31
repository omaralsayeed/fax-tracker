using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Api;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;

namespace FaxTracker.ClientApp
{
    internal enum ConnectionState
    {
        Online,
        Offline,
        Retrying
    }

    internal static class ClientErrors
    {
        public static bool IsConnectivity(Exception ex) => FaxTrackerApiClient.IsConnectivityError(ex);
    }

    internal sealed class BranchApiGateway
    {
        private readonly FaxTrackerApiClient _api;
        private readonly Branch _branch;

        public BranchApiGateway(FaxTrackerApiClient api, Branch branch)
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            _branch = branch ?? throw new ArgumentNullException(nameof(branch));
        }

        public Task<Page<FaxRow>> ListFaxesAsync(
            FaxFilter? filter,
            bool includeOthers,
            bool presentationsOnly,
            int page,
            CancellationToken cancellationToken = default) =>
            _api.ListBranchFaxesAsync(filter, includeOthers, presentationsOnly, page, cancellationToken);

        public Task<FaxDetails?> GetFaxAsync(int id, CancellationToken cancellationToken = default) =>
            _api.GetFaxAsync(id, cancellationToken);

        public Task<IReadOnlyList<Soldier>> ListSoldiersAsync(CancellationToken cancellationToken = default) =>
            _api.ListActiveSoldiersAsync(_branch.Id, cancellationToken);

        public Task DeliverAsync(
            int faxId,
            int soldierId,
            DateTime? receivedAt,
            CancellationToken cancellationToken = default) =>
            _api.DeliverAsync(faxId, _branch.Id, soldierId, receivedAt, cancellationToken);

        public Task<IReadOnlyList<NewFaxNotification>> NewSinceAsync(
            long lastRecipientId,
            CancellationToken cancellationToken = default) =>
            _api.NewSinceAsync(lastRecipientId, cancellationToken);

        public Task LogAsync(AuditAction action, int faxId, CancellationToken cancellationToken = default)
        {
            if (action != AuditAction.Download && action != AuditAction.Print && action != AuditAction.Export)
                throw new ArgumentException("الفرع مسموح له بتسجيل التحميل أو الطباعة أو التصدير فقط.", nameof(action));

            return _api.LogFaxActionAsync(faxId, action, new { branch_id = _branch.Id }, cancellationToken);
        }

        public Task<DateTime> ServerNowAsync(CancellationToken cancellationToken = default) =>
            _api.ServerNowAsync(cancellationToken);

        public Task<IReadOnlyList<Branch>> ListBranchesAsync(CancellationToken cancellationToken = default) =>
            _api.ListBranchesAsync(includeInactive: false, cancellationToken);

        public Task<IReadOnlyList<Source>> ListSourcesAsync(CancellationToken cancellationToken = default) =>
            _api.ListSourcesAsync(cancellationToken);

        public Task<byte[]?> GetLogoAsync(CancellationToken cancellationToken = default) =>
            _api.GetSettingAsync(FaxTrackerApiClient.LogoKey, cancellationToken);

        public Task<int> GetReminderMinutesAsync(CancellationToken cancellationToken = default) =>
            _api.GetReminderMinutesAsync(cancellationToken);

        public Task<byte[]> GetTemplateAsync(TemplateType type, CancellationToken cancellationToken = default) =>
            _api.GetTemplateAsync(type, cancellationToken);

        public Task CopyAttachmentToAsync(int attachmentId, Stream target, CancellationToken cancellationToken = default) =>
            _api.CopyAttachmentToAsync(attachmentId, target, cancellationToken);
    }

    internal sealed class ClientServices
    {
        private IReadOnlyList<Branch>? _branches;
        private IReadOnlyList<Source>? _sources;

        public ClientServices(FaxTrackerApiClient api, Branch branch)
        {
            Api = api ?? throw new ArgumentNullException(nameof(api));
            Branch = branch ?? throw new ArgumentNullException(nameof(branch));
            Gateway = new BranchApiGateway(api, branch);
            Print = new PrintService(
                () => new WordAutomation(),
                (type, ct) => Gateway.GetTemplateAsync(type, ct),
                ct => Gateway.GetLogoAsync(ct),
                (attachmentId, stream, ct) => Gateway.CopyAttachmentToAsync(attachmentId, stream, ct));
        }

        public FaxTrackerApiClient Api { get; }
        public Branch Branch { get; }
        public BranchApiGateway Gateway { get; }
        public PrintService Print { get; }

        public ConnectionState ConnectionState { get; private set; } = ConnectionState.Online;
        public event Action<ConnectionState>? ConnectionStateChanged;

        /// <summary>Raised when the user explicitly clicks a Refresh button.</summary>
        public event Action? ManualRefreshRequested;

        public void RaiseManualRefresh() => ManualRefreshRequested?.Invoke();

        public void NotifyFailure()
        {
            if (ConnectionState == ConnectionState.Offline)
                return;
            ConnectionState = ConnectionState.Offline;
            ConnectionStateChanged?.Invoke(ConnectionState.Offline);
        }

        public void NotifyRetrying()
        {
            if (ConnectionState == ConnectionState.Retrying)
                return;
            ConnectionState = ConnectionState.Retrying;
            ConnectionStateChanged?.Invoke(ConnectionState.Retrying);
        }

        public void NotifySuccess()
        {
            if (ConnectionState == ConnectionState.Online)
                return;
            ConnectionState = ConnectionState.Online;
            ConnectionStateChanged?.Invoke(ConnectionState.Online);
        }

        public async Task<(IReadOnlyList<Branch> Branches, IReadOnlyList<Source> Sources)> GetReferenceDataAsync(
            CancellationToken cancellationToken = default)
        {
            if (_branches != null && _sources != null)
                return (_branches, _sources);

            var branches = await Gateway.ListBranchesAsync(cancellationToken);
            var sources = await Gateway.ListSourcesAsync(cancellationToken);
            _branches = branches;
            _sources = sources;
            return (branches, sources);
        }

        /// <summary>
        /// Central error handling for client operations: connectivity failures update
        /// the shared connection state (driving the persistent banner), while other
        /// errors are logged and shown in the caller's banner.
        /// </summary>
        public static void HandleError(ClientServices services, UiBanner? banner, Exception ex)
        {
            if (ClientErrors.IsConnectivity(ex))
            {
                services.NotifyFailure();
                return;
            }

            AsyncRunner.LogException(ex);
            var message = AsyncRunner.ToArabicErrorMessage(ex);
            if (banner != null)
                banner.ShowMessage(UiBannerKind.Danger, message);
            else
                UiDialog.ShowError(null, "حدث خطأ", message);
        }
    }
}
