using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Contracts;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using Newtonsoft.Json;

namespace FaxTracker.Core.Api
{
    public sealed class ApiException : Exception
    {
        public ApiException(HttpStatusCode statusCode, string code, string message)
            : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }

        public HttpStatusCode StatusCode { get; }
        public string Code { get; }
    }

    public sealed class FaxTrackerApiClient : IDisposable
    {
        public const string LogoKey = "logo";
        public const string ReminderMinutesKey = "reminder_minutes";
        public const int PageSize = 50;

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind
        };

        private readonly HttpClient _http;

        public FaxTrackerApiClient(string baseUrl, string? token = null, TimeSpan? timeout = null)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                throw new ArgumentException("عنوان الخادم مطلوب.", nameof(baseUrl));

            BaseUrl = NormalizeBaseUrl(baseUrl);
            _http = new HttpClient
            {
                BaseAddress = new Uri(BaseUrl, UriKind.Absolute),
                Timeout = timeout ?? TimeSpan.FromSeconds(60)
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("X-Machine-Name", Environment.MachineName);
            if (!string.IsNullOrWhiteSpace(token))
                SetToken(token);
        }

        public string BaseUrl { get; }
        public string? Token { get; private set; }

        public void SetToken(string? token)
        {
            Token = string.IsNullOrWhiteSpace(token) ? null : token!.Trim();
            _http.DefaultRequestHeaders.Authorization = Token == null
                ? null
                : new AuthenticationHeaderValue("Bearer", Token);
        }

        public static string NormalizeBaseUrl(string raw)
        {
            var text = raw.Trim().TrimEnd('/');
            if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                text = "http://" + text;
            }
            return text + "/";
        }

        public static string BuildBaseUrl(string host, int port, bool useHttps = false)
        {
            var scheme = useHttps ? "https" : "http";
            var cleanHost = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
            var effectivePort = port > 0 && port <= 65535 ? port : 5080;
            return $"{scheme}://{cleanHost}:{effectivePort}/";
        }

        public static bool IsConnectivityError(Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
            {
                if (current is HttpRequestException || current is SocketException || current is TimeoutException)
                    return true;
                if (current is TaskCanceledException)
                    return true;
                if (current is ApiException api &&
                    (api.StatusCode == HttpStatusCode.BadGateway ||
                     api.StatusCode == HttpStatusCode.ServiceUnavailable ||
                     api.StatusCode == HttpStatusCode.GatewayTimeout))
                {
                    return true;
                }
            }
            return false;
        }

        // ---- Health & Auth ----
        public Task<HealthResponse> HealthAsync(CancellationToken ct = default) =>
            GetJsonAsync<HealthResponse>("api/health", ct);

        public async Task<DateTime> ServerNowAsync(CancellationToken ct = default)
        {
            var res = await GetJsonAsync<ServerNowResponse>("api/server/now", ct).ConfigureAwait(false);
            return res.Now;
        }

        public async Task<LoginResponse> LoginAsync(string username, string password, CancellationToken ct = default)
        {
            var req = new LoginRequest(username, password, Environment.MachineName);
            var res = await SendJsonAsync<LoginResponse>(HttpMethod.Post, "api/auth/login", req, ct).ConfigureAwait(false);
            SetToken(res.Token);
            return res;
        }

        public async Task LogoutAsync(CancellationToken ct = default)
        {
            try
            {
                await SendNoContentAsync(HttpMethod.Post, "api/auth/logout", null, ct).ConfigureAwait(false);
            }
            finally
            {
                SetToken(null);
            }
        }

        public Task<MeResponse> MeAsync(CancellationToken ct = default) =>
            GetJsonAsync<MeResponse>("api/auth/me", ct);

        // ---- Faxes ----
        public Task<Page<FaxRow>> SearchFaxesAsync(
            FaxScope scope,
            FaxFilter? filter,
            bool presentationsOnly,
            int page,
            CancellationToken ct = default)
        {
            var url = BuildFaxQueryUrl(scope.ToString(), filter, includeOthers: null, presentationsOnly, page);
            return GetJsonAsync<Page<FaxRow>>(url, ct);
        }

        public Task<Page<FaxRow>> ListBranchFaxesAsync(
            FaxFilter? filter,
            bool includeOthers,
            bool presentationsOnly,
            int page,
            CancellationToken ct = default)
        {
            var url = BuildFaxQueryUrl(null, filter, includeOthers, presentationsOnly, page);
            return GetJsonAsync<Page<FaxRow>>(url, ct);
        }

        public async Task<string?> PreviewNextRegistryNoAsync(CancellationToken ct = default)
        {
            var res = await GetJsonAsync<NextRegistryResponse>("api/faxes/next-registry", ct).ConfigureAwait(false);
            return res?.RegistryNo;
        }

        public async Task<FaxDetails?> GetFaxAsync(int id, CancellationToken ct = default)
        {
            using var res = await _http.GetAsync($"api/faxes/{id}", ct).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.NotFound)
                return null;
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            return await ReadJsonAsync<FaxDetails>(res).ConfigureAwait(false);
        }

        public async Task<int> CreateFaxAsync(FaxInput input, IReadOnlyList<PreparedFile>? attachments = null, CancellationToken ct = default)
        {
            var res = await SendJsonAsync<IdResponse>(HttpMethod.Post, "api/faxes", new CreateFaxRequest(input, attachments), ct).ConfigureAwait(false);
            return res.Id;
        }

        public Task UpdateFaxAsync(
            int id,
            FaxInput input,
            IReadOnlyList<PreparedFile>? added = null,
            IReadOnlyList<int>? removed = null,
            CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Put, $"api/faxes/{id}", new UpdateFaxRequest(input, added, removed), ct);

        public Task SetArchivedAsync(IReadOnlyList<int> ids, bool archived, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, "api/faxes/archive", new SetArchivedRequest(ids, archived), ct);

        public Task TrashAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, "api/faxes/trash", new BulkIdsRequest(ids), ct);

        public Task RestoreAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, "api/faxes/restore", new BulkIdsRequest(ids), ct);

        public Task PurgeAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, "api/faxes/purge", new BulkIdsRequest(ids), ct);

        public Task MarkPresentedAsync(int faxId, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, $"api/faxes/{faxId}/present", null, ct);

        public Task LogFaxActionAsync(int faxId, AuditAction action, object? details = null, CancellationToken ct = default)
        {
            var detailsJson = details == null ? null : JsonConvert.SerializeObject(details, JsonSettings);
            return SendNoContentAsync(HttpMethod.Post, $"api/faxes/{faxId}/log", new LogFaxActionRequest(action, detailsJson), ct);
        }

        // ---- Delivery & Notifications ----
        public Task DeliverAsync(int faxId, int branchId, int soldierId, DateTime? receivedAt, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, $"api/faxes/{faxId}/deliver", new DeliverRequest(branchId, soldierId, receivedAt), ct);

        public Task<BulkResult> DeliverManyAsync(IReadOnlyList<int> faxIds, int branchId, int soldierId, DateTime? receivedAt, CancellationToken ct = default) =>
            SendJsonAsync<BulkResult>(HttpMethod.Post, "api/deliveries/bulk", new BulkDeliverRequest(faxIds, branchId, soldierId, receivedAt), ct);

        public Task<IReadOnlyList<NewFaxNotification>> NewSinceAsync(long lastRecipientId, CancellationToken ct = default) =>
            GetJsonAsync<IReadOnlyList<NewFaxNotification>>($"api/notifications/new-since?lastRecipientId={lastRecipientId}", ct);

        // ---- Attachments ----
        public Task<IReadOnlyList<AttachmentInfo>> ListAttachmentsAsync(int faxId, CancellationToken ct = default) =>
            GetJsonAsync<IReadOnlyList<AttachmentInfo>>($"api/faxes/{faxId}/attachments", ct);

        public async Task<int> AddAttachmentAsync(int faxId, PreparedFile file, CancellationToken ct = default)
        {
            using var form = new MultipartFormDataContent();
            var content = new ByteArrayContent(file.Data);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(content, "file", file.Name);
            form.Add(new StringContent(file.Name, Encoding.UTF8), "fileName");
            form.Add(new StringContent(file.Type, Encoding.UTF8), "type");

            using var res = await _http.PostAsync($"api/faxes/{faxId}/attachments", form, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            var idRes = await ReadJsonAsync<IdResponse>(res).ConfigureAwait(false);
            return idRes.Id;
        }

        public async Task CopyAttachmentToAsync(int attachmentId, Stream target, CancellationToken ct = default)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            using var res = await _http.GetAsync($"api/attachments/{attachmentId}/download", HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            using var stream = await res.Content.ReadAsStreamAsync().ConfigureAwait(false);
            await stream.CopyToAsync(target, 81920, ct).ConfigureAwait(false);
        }

        public Task RemoveAttachmentAsync(int attachmentId, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Delete, $"api/attachments/{attachmentId}", null, ct);

        // ---- Branches ----
        public Task<IReadOnlyList<Branch>> ListBranchesAsync(bool includeInactive, CancellationToken ct = default) =>
            GetJsonAsync<IReadOnlyList<Branch>>($"api/branches?includeInactive={includeInactive.ToString().ToLowerInvariant()}", ct);

        public async Task<int> AddBranchAsync(string name, string username, string password, CancellationToken ct = default)
        {
            var res = await SendJsonAsync<IdResponse>(HttpMethod.Post, "api/branches", new CreateBranchRequest(name, username, password), ct).ConfigureAwait(false);
            return res.Id;
        }

        public Task UpdateBranchAsync(int id, string name, string? newPassword = null, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Put, $"api/branches/{id}", new UpdateBranchRequest(name, newPassword), ct);

        public Task SetBranchActiveAsync(int id, bool isActive, CancellationToken ct = default) =>
            SendNoContentAsync(new HttpMethod("PATCH"), $"api/branches/{id}/active", new SetBranchActiveRequest(isActive), ct);

        public Task ResetBranchPasswordAsync(int branchId, string newPassword, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Put, $"api/branches/{branchId}/password", new ResetPasswordRequest(newPassword), ct);

        public Task DeleteBranchAsync(int id, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Delete, $"api/branches/{id}", null, ct);

        // ---- Soldiers ----
        public async Task<Dictionary<int, int>> GetSoldierCountsAsync(CancellationToken ct = default)
        {
            var res = await GetJsonAsync<SoldierCountsResponse>("api/soldiers/counts", ct).ConfigureAwait(false);
            return res?.Counts ?? new Dictionary<int, int>();
        }

        public Task<IReadOnlyList<Soldier>> ListActiveSoldiersAsync(int branchId, CancellationToken ct = default) =>
            GetJsonAsync<IReadOnlyList<Soldier>>($"api/branches/{branchId}/soldiers", ct);

        public async Task<int> AddSoldierAsync(Soldier soldier, CancellationToken ct = default)
        {
            var req = new CreateSoldierRequest(soldier.BranchId, soldier.Name, soldier.Mobile, soldier.DischargeDate);
            var res = await SendJsonAsync<IdResponse>(HttpMethod.Post, "api/soldiers", req, ct).ConfigureAwait(false);
            return res.Id;
        }

        public Task UpdateSoldierAsync(Soldier soldier, CancellationToken ct = default)
        {
            var req = new UpdateSoldierRequest(soldier.Id, soldier.BranchId, soldier.Name, soldier.Mobile, soldier.DischargeDate);
            return SendNoContentAsync(HttpMethod.Put, $"api/soldiers/{soldier.Id}", req, ct);
        }

        public async Task<int> DischargeDueAsync(CancellationToken ct = default)
        {
            var res = await SendJsonAsync<CountResponse>(HttpMethod.Post, "api/soldiers/discharge-due", null, ct).ConfigureAwait(false);
            return res.Count;
        }

        // ---- Sources ----
        public Task<IReadOnlyList<Source>> ListSourcesAsync(CancellationToken ct = default) =>
            GetJsonAsync<IReadOnlyList<Source>>("api/sources", ct);

        public async Task<int> AddSourceAsync(string name, CancellationToken ct = default)
        {
            var res = await SendJsonAsync<IdResponse>(HttpMethod.Post, "api/sources", new CreateSourceRequest(name), ct).ConfigureAwait(false);
            return res.Id;
        }

        public Task RenameSourceAsync(int id, string name, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Put, $"api/sources/{id}", new RenameSourceRequest(name), ct);

        public Task DeleteSourceAsync(int id, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Delete, $"api/sources/{id}", null, ct);

        // ---- Settings ----
        public async Task<byte[]?> GetSettingAsync(string key, CancellationToken ct = default)
        {
            using var res = await _http.GetAsync($"api/settings/{Uri.EscapeDataString(key)}", ct).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.NoContent || res.StatusCode == HttpStatusCode.NotFound)
                return null;
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            return await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        public async Task SetSettingAsync(string key, byte[] value, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, $"api/settings/{Uri.EscapeDataString(key)}")
            {
                Content = new ByteArrayContent(value ?? Array.Empty<byte>())
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
        }

        public async Task<int> GetReminderMinutesAsync(CancellationToken ct = default)
        {
            var raw = await GetSettingAsync(ReminderMinutesKey, ct).ConfigureAwait(false);
            if (raw == null || raw.Length == 0)
                return 30;
            var text = Encoding.UTF8.GetString(raw).Trim();
            return int.TryParse(text, out var minutes) && minutes >= 0 ? minutes : 30;
        }

        public Task SetReminderMinutesAsync(int minutes, CancellationToken ct = default)
        {
            if (minutes < 0)
                throw new ArgumentOutOfRangeException(nameof(minutes), "قيمة التذكير يجب أن تكون صفراً أو أكثر.");
            return SetSettingAsync(ReminderMinutesKey, Encoding.UTF8.GetBytes(minutes.ToString(CultureInfo.InvariantCulture)), ct);
        }

        // ---- Templates ----
        public async Task<byte[]> GetTemplateAsync(TemplateType type, CancellationToken ct = default)
        {
            using var res = await _http.GetAsync($"api/templates/{type}", ct).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.OK)
            {
                var bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (bytes.Length > 0)
                    return bytes;
            }
            else if (res.StatusCode != HttpStatusCode.NoContent && res.StatusCode != HttpStatusCode.NotFound)
            {
                await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            }

            return TemplateRepository.ReadDefaultBytes(type, Path.Combine(AppContext.BaseDirectory, "templates"));
        }

        public async Task SaveTemplateAsync(TemplateType type, byte[] docxBytes, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, $"api/templates/{type}")
            {
                Content = new ByteArrayContent(docxBytes ?? Array.Empty<byte>())
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
        }

        public Task ResetTemplateAsync(TemplateType type, CancellationToken ct = default) =>
            SendNoContentAsync(HttpMethod.Post, $"api/templates/{type}/reset", null, ct);

        // ---- Audit Log ----
        public Task<Page<AuditEntry>> SearchAuditAsync(
            DateTime? from,
            DateTime? to,
            string? actor,
            AuditAction? action,
            string? registryNo,
            int page,
            CancellationToken ct = default)
        {
            var qs = new List<string> { $"page={Math.Max(1, page)}" };
            if (from.HasValue) qs.Add($"from={Uri.EscapeDataString(from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}");
            if (to.HasValue) qs.Add($"to={Uri.EscapeDataString(to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}");
            if (!string.IsNullOrWhiteSpace(actor)) qs.Add($"actor={Uri.EscapeDataString(actor!.Trim())}");
            if (action.HasValue) qs.Add($"action={action.Value}");
            if (!string.IsNullOrWhiteSpace(registryNo)) qs.Add($"registryNo={Uri.EscapeDataString(registryNo!.Trim())}");
            return GetJsonAsync<Page<AuditEntry>>("api/audit?" + string.Join("&", qs), ct);
        }

        public void Dispose() => _http.Dispose();

        private static string BuildFaxQueryUrl(string? scope, FaxFilter? filter, bool? includeOthers, bool presentationsOnly, int page)
        {
            var qs = new List<string> { $"page={Math.Max(1, page)}", $"presentationsOnly={presentationsOnly.ToString().ToLowerInvariant()}" };
            if (!string.IsNullOrWhiteSpace(scope)) qs.Add($"scope={Uri.EscapeDataString(scope!)}");
            if (includeOthers.HasValue) qs.Add($"includeOthers={includeOthers.Value.ToString().ToLowerInvariant()}");
            if (filter != null)
            {
                if (!string.IsNullOrWhiteSpace(filter.Text)) qs.Add($"text={Uri.EscapeDataString(filter.Text!.Trim())}");
                if (filter.From.HasValue) qs.Add($"from={Uri.EscapeDataString(filter.From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}");
                if (filter.To.HasValue) qs.Add($"to={Uri.EscapeDataString(filter.To.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}");
                if (filter.BranchIds != null && filter.BranchIds.Count > 0) qs.Add($"branchIds={string.Join(",", filter.BranchIds.Distinct())}");
                if (filter.SourceIds != null && filter.SourceIds.Count > 0) qs.Add($"sourceIds={string.Join(",", filter.SourceIds.Distinct())}");
                if (filter.Delivered.HasValue) qs.Add($"delivered={filter.Delivered.Value.ToString().ToLowerInvariant()}");
                if (filter.Seen.HasValue) qs.Add($"seen={filter.Seen.Value.ToString().ToLowerInvariant()}");
                if (filter.HasPresentation.HasValue) qs.Add($"hasPresentation={filter.HasPresentation.Value.ToString().ToLowerInvariant()}");
            }
            return "api/faxes?" + string.Join("&", qs);
        }

        private async Task<T> GetJsonAsync<T>(string relativeUrl, CancellationToken ct)
        {
            using var res = await _http.GetAsync(relativeUrl, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            return await ReadJsonAsync<T>(res).ConfigureAwait(false);
        }

        private async Task<T> SendJsonAsync<T>(HttpMethod method, string relativeUrl, object? body, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(method, relativeUrl);
            if (body != null)
                req.Content = new StringContent(JsonConvert.SerializeObject(body, JsonSettings), Encoding.UTF8, "application/json");
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
            return await ReadJsonAsync<T>(res).ConfigureAwait(false);
        }

        private async Task SendNoContentAsync(HttpMethod method, string relativeUrl, object? body, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(method, relativeUrl);
            if (body != null)
                req.Content = new StringContent(JsonConvert.SerializeObject(body, JsonSettings), Encoding.UTF8, "application/json");
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            await EnsureSuccessAsync(res, ct).ConfigureAwait(false);
        }

        private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage res)
        {
            var json = await ReadBodyAsStringAsync(res).ConfigureAwait(false);
            var value = JsonConvert.DeserializeObject<T>(json, JsonSettings);
            if (value == null)
                throw new InvalidOperationException("استجابة غير متوقعة من الخادم.");
            return value;
        }

        private static async Task<string> ReadBodyAsStringAsync(HttpResponseMessage res)
        {
            var bytes = await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length == 0)
                return string.Empty;

            var charset = res.Content.Headers.ContentType?.CharSet;
            if (!string.IsNullOrWhiteSpace(charset))
            {
                try
                {
                    var enc = Encoding.GetEncoding(charset!.Trim().Trim('"'));
                    return enc.GetString(bytes);
                }
                catch
                {
                    // Fall through to UTF-8.
                }
            }

            var utf8 = Encoding.UTF8.GetString(bytes);
            if (utf8.Length > 0 && utf8[0] == '\uFEFF')
                utf8 = utf8.Substring(1);
            return utf8;
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage res, CancellationToken ct)
        {
            if (res.IsSuccessStatusCode)
                return;

            string? body = null;
            try
            {
                body = await ReadBodyAsStringAsync(res).ConfigureAwait(false);
            }
            catch
            {
                // Ignore read failure.
            }

            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    var err = JsonConvert.DeserializeObject<ApiErrorResponse>(body!, JsonSettings);
                    if (err != null && !string.IsNullOrWhiteSpace(err.Message))
                        throw new ApiException(res.StatusCode, err.Code ?? "error", err.Message);
                }
                catch (JsonException)
                {
                    // Fall through to generic status error.
                }
            }

            var fallback = res.ReasonPhrase;
            var message = string.IsNullOrWhiteSpace(fallback)
                ? $"خطأ في الاتصال بالخادم ({(int)res.StatusCode})."
                : $"خطأ في الاتصال بالخادم ({(int)res.StatusCode}): {fallback}";
            throw new ApiException(res.StatusCode, "http_error", message);
        }
    }
}