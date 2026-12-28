using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Data;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using MySqlConnector;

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
        public static bool IsConnectivity(Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
            {
                if (current is MySqlException my)
                {
                    switch (my.Number)
                    {
                        case 0:
                        case 1040:
                        case 1042:
                        case 1130:
                        case 2002:
                        case 2003:
                        case 2006:
                        case 2013:
                        case 2014:
                        case 2015:
                            return true;
                    }
                }

                if (current is SocketException || current is TimeoutException)
                    return true;
            }

            return false;
        }
    }

    internal sealed class ClientServices
    {
        private IReadOnlyList<Branch>? _branches;
        private IReadOnlyList<Source>? _sources;

        public ClientServices(Db db, Branch branch)
        {
            Db = db ?? throw new ArgumentNullException(nameof(db));
            Branch = branch ?? throw new ArgumentNullException(nameof(branch));
            Gateway = new BranchGateway(db);
            Print = new PrintService(
                () => new WordAutomation(),
                (type, ct) => Gateway.GetTemplateAsync(type, ct),
                ct => Gateway.GetLogoAsync(ct),
                (attachmentId, stream, ct) => Gateway.CopyAttachmentToAsync(attachmentId, stream, ct));
        }

        public Db Db { get; }
        public Branch Branch { get; }
        public BranchGateway Gateway { get; }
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
