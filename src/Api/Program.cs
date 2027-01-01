using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Api.Auth;
using FaxTracker.Api.Services;
using FaxTracker.Contracts;
using FaxTracker.Core.Data;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace FaxTracker.Api
{
    public static class Program
    {
        private const string AuthItemKey = "FaxTracker.AuthenticatedUser";
        private const string RawTokenItemKey = "FaxTracker.RawToken";
        private const string MachineNameHeader = "X-Machine-Name";

        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Host.UseWindowsService(opts => opts.ServiceName = "FaxTrackerApi");

            var maxUpload = builder.Configuration.GetValue<long?>("MaxUploadSizeBytes") ?? (100L * 1024 * 1024);
            builder.WebHost.ConfigureKestrel(k =>
            {
                k.Limits.MaxRequestBodySize = maxUpload;
            });

            var connStr = builder.Configuration.GetConnectionString("FaxTracker");
            if (string.IsNullOrWhiteSpace(connStr))
                throw new InvalidOperationException("Missing ConnectionStrings:FaxTracker configuration.");

            var sessionHours = builder.Configuration.GetValue<int?>("ApiAuth:SessionLifetimeHours") ?? 12;

            builder.Services.AddSingleton(new Db(connStr));
            builder.Services.AddSingleton<AuditRepository>();
            builder.Services.AddSingleton<AttachmentRepository>();
            builder.Services.AddSingleton<DeliveryRepository>();
            builder.Services.AddSingleton<FaxRepository>();
            builder.Services.AddSingleton<SettingsRepository>();
            builder.Services.AddSingleton<SoldierRepository>();
            builder.Services.AddSingleton<SourceRepository>();
            builder.Services.AddSingleton<ApiBranchService>();
            builder.Services.AddSingleton<ApiBranchFaxService>();
            builder.Services.AddSingleton<ApiTemplateService>();
            builder.Services.AddSingleton(sp => new AuthService(
                sp.GetRequiredService<Db>(),
                sp.GetRequiredService<AuditRepository>(),
                sessionHours));
            builder.Services.AddHostedService<DischargeBackgroundService>();

            var app = builder.Build();

            // Bootstrap initial admin account on first startup when password is supplied.
            var bootstrapUser = builder.Configuration["ApiAuth:BootstrapAdminUsername"] ?? "admin";
            var bootstrapPassword = Environment.GetEnvironmentVariable("FAX_TRACKER_ADMIN_PASSWORD")
                                    ?? builder.Configuration["ApiAuth:BootstrapAdminPassword"];
            if (!string.IsNullOrEmpty(bootstrapPassword))
            {
                try
                {
                    await app.Services.GetRequiredService<AuthService>()
                        .EnsureBootstrapAdminAsync(bootstrapUser, bootstrapPassword);
                }
                catch (Exception ex)
                {
                    app.Logger.LogWarning(ex, "Could not run bootstrap admin user check on startup.");
                }
            }

            // Global exception -> Arabic JSON error mapping.
            app.Use(async (ctx, next) =>
            {
                try
                {
                    await next();
                }
                catch (UnauthorizedAccessException ex)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status401Unauthorized, "unauthorized", ex.Message);
                }
                catch (KeyNotFoundException ex)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status404NotFound, "not_found", ex.Message);
                }
                catch (ArgumentException ex)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status400BadRequest, "bad_request", ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status409Conflict, "conflict", ex.Message);
                }
                catch (MySqlException ex) when (ex.Number == 1062)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status409Conflict, "duplicate", "توجد بيانات مكررة بالفعل.");
                }
                catch (MySqlException ex) when (ex.Number == 1142)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status403Forbidden, "forbidden", "ليس لديك صلاحية لتنفيذ هذا الإجراء.");
                }
                catch (MySqlException ex) when (ex.Number == 1042 || ex.Number == 2002 || ex.Number == 2003)
                {
                    app.Logger.LogError(ex, "Database connection error.");
                    await WriteErrorAsync(ctx, StatusCodes.Status503ServiceUnavailable, "db_unavailable", "تعذر الاتصال بخادم قاعدة البيانات.");
                }
                catch (Exception ex)
                {
                    app.Logger.LogError(ex, "Unhandled API error on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                    await WriteErrorAsync(ctx, StatusCodes.Status500InternalServerError, "server_error", "حدث خطأ غير متوقع في الخادم.");
                }
            });

            // Bearer token authentication & ambient audit context middleware.
            app.Use(async (ctx, next) =>
            {
                var path = ctx.Request.Path.Value ?? string.Empty;
                var isPublic =
                    path.Equals("/api/health", StringComparison.OrdinalIgnoreCase) ||
                    path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase);

                if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) || isPublic)
                {
                    await next();
                    return;
                }

                var authHeader = ctx.Request.Headers.Authorization.ToString();
                if (!authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status401Unauthorized, "unauthorized", "يرجى تسجيل الدخول أولاً.");
                    return;
                }

                var rawToken = authHeader.Substring("Bearer ".Length).Trim();
                var authService = ctx.RequestServices.GetRequiredService<AuthService>();
                var user = await authService.ValidateTokenAsync(rawToken, ctx.RequestAborted);
                if (user == null)
                {
                    await WriteErrorAsync(ctx, StatusCodes.Status401Unauthorized, "unauthorized", "انتهت الجلسة أو الحساب معطل. يرجى تسجيل الدخول مجدداً.");
                    return;
                }

                var machineName = ctx.Request.Headers[MachineNameHeader].ToString();
                if (string.IsNullOrWhiteSpace(machineName))
                    machineName = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

                ctx.Items[AuthItemKey] = user;
                ctx.Items[RawTokenItemKey] = rawToken;

                using (AuditRepository.UseContext(user.Username, machineName))
                {
                    await next();
                }
            });

            // ---- Health & Auth ----
            app.MapGet("/api/health", async (Db db, HttpContext ctx) =>
            {
                var version = await Migrator.GetSchemaVersionAsync(db, ctx.RequestAborted);
                using var conn = await db.OpenAsync(ctx.RequestAborted);
                var now = await conn.ExecuteScalarAsync<DateTime>(new CommandDefinition("SELECT NOW();", cancellationToken: ctx.RequestAborted));
                return Results.Ok(new HealthResponse("ok", version, now));
            });

            app.MapGet("/api/server/now", async (Db db, HttpContext ctx) =>
            {
                using var conn = await db.OpenAsync(ctx.RequestAborted);
                var now = await conn.ExecuteScalarAsync<DateTime>(new CommandDefinition("SELECT NOW();", cancellationToken: ctx.RequestAborted));
                return Results.Ok(new ServerNowResponse(now));
            });

            app.MapPost("/api/auth/login", async (LoginRequest req, AuthService auth, HttpContext ctx) =>
            {
                var machine = !string.IsNullOrWhiteSpace(req.MachineName)
                    ? req.MachineName
                    : ctx.Request.Headers[MachineNameHeader].ToString();
                var response = await auth.LoginAsync(req.Username, req.Password, machine, ctx.RequestAborted);
                return Results.Ok(response);
            });

            app.MapPost("/api/auth/logout", async (AuthService auth, HttpContext ctx) =>
            {
                if (ctx.Items.TryGetValue(RawTokenItemKey, out var tok) && tok is string rawToken)
                    await auth.LogoutAsync(rawToken, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapGet("/api/auth/me", async (Db db, HttpContext ctx) =>
            {
                var user = GetUser(ctx);
                var version = await Migrator.GetSchemaVersionAsync(db, ctx.RequestAborted);
                return Results.Ok(new MeResponse(user.Username, user.Role, version, user.Branch));
            });

            // ---- Faxes ----
            app.MapGet("/api/faxes", async (
                HttpContext ctx,
                FaxRepository faxes,
                ApiBranchFaxService branchFaxes,
                string? scope,
                string? text,
                DateTime? from,
                DateTime? to,
                string? branchIds,
                string? sourceIds,
                bool? delivered,
                bool? seen,
                bool? hasPresentation,
                bool? presentationsOnly,
                bool? includeOthers,
                int? page) =>
            {
                var user = GetUser(ctx);
                var pageNum = page.GetValueOrDefault(1) < 1 ? 1 : page.GetValueOrDefault(1);
                var filter = new FaxFilter(
                    text,
                    from,
                    to,
                    ParseIds(branchIds),
                    ParseIds(sourceIds),
                    delivered,
                    seen,
                    hasPresentation);

                if (IsAdmin(user))
                {
                    var faxScope = Enum.TryParse<FaxScope>(scope, ignoreCase: true, out var parsed)
                        ? parsed
                        : FaxScope.Active;
                    var result = await faxes.SearchAsync(faxScope, filter, presentationsOnly ?? false, pageNum, ctx.RequestAborted);
                    return Results.Ok(result);
                }
                else
                {
                    var result = await branchFaxes.ListFaxesAsync(
                        user.Branch!.Id,
                        filter,
                        includeOthers ?? false,
                        presentationsOnly ?? false,
                        pageNum,
                        ctx.RequestAborted);
                    return Results.Ok(result);
                }
            });

            app.MapGet("/api/faxes/next-registry", async (HttpContext ctx, FaxRepository faxes) =>
            {
                var registryNo = await faxes.PreviewNextRegistryNoAsync(ctx.RequestAborted);
                return Results.Ok(new { registryNo });
            });

            app.MapGet("/api/faxes/{id:int}", async (int id, HttpContext ctx, FaxRepository faxes, ApiBranchFaxService branchFaxes) =>
            {
                var user = GetUser(ctx);
                var details = IsAdmin(user)
                    ? await faxes.GetAsync(id, ctx.RequestAborted)
                    : await branchFaxes.GetFaxAsync(user.Branch!.Id, id, ctx.RequestAborted);

                return details == null
                    ? Results.NotFound(new ApiErrorResponse("not_found", "الفاكس غير موجود."))
                    : Results.Ok(details);
            });

            app.MapPost("/api/faxes", async (CreateFaxRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                var id = await faxes.CreateAsync(req.Input, req.Attachments ?? Array.Empty<PreparedFile>(), ctx.RequestAborted);
                return Results.Ok(new IdResponse(id));
            });

            app.MapPut("/api/faxes/{id:int}", async (int id, UpdateFaxRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.UpdateAsync(id, req.Input, req.Added, req.Removed, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/archive", async (SetArchivedRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.SetArchivedAsync(req.Ids, req.Archived, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/trash", async (BulkIdsRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.TrashAsync(req.Ids, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/restore", async (BulkIdsRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.RestoreAsync(req.Ids, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/purge", async (BulkIdsRequest req, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.PurgeAsync(req.Ids, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/{id:int}/present", async (int id, HttpContext ctx, FaxRepository faxes) =>
            {
                RequireAdmin(ctx);
                await faxes.MarkPresentedAsync(id, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/faxes/{id:int}/log", async (int id, LogFaxActionRequest req, HttpContext ctx, Db db, AuditRepository audit) =>
            {
                var user = GetUser(ctx);
                if (!IsAdmin(user) &&
                    req.Action != AuditAction.Download &&
                    req.Action != AuditAction.Print &&
                    req.Action != AuditAction.Export)
                {
                    return Results.Json(new ApiErrorResponse("forbidden", "ليس لديك صلاحية لتنفيذ هذا الإجراء."), statusCode: StatusCodes.Status403Forbidden);
                }

                using var conn = await db.OpenAsync(ctx.RequestAborted);
                if (!IsAdmin(user))
                {
                    var exists = await conn.ExecuteScalarAsync<int>(
                        new CommandDefinition("SELECT COUNT(*) FROM faxes WHERE id = @id AND deleted_at IS NULL;", new { id }, cancellationToken: ctx.RequestAborted));
                    if (exists == 0)
                        return Results.NotFound(new ApiErrorResponse("not_found", "الفاكس غير موجود أو محذوف."));
                }

                using var tx = await conn.BeginTransactionAsync(ctx.RequestAborted);
                object? detailsObj = string.IsNullOrWhiteSpace(req.DetailsJson)
                    ? (IsAdmin(user) ? null : new { branch_id = user.Branch!.Id })
                    : Newtonsoft.Json.JsonConvert.DeserializeObject<object>(req.DetailsJson);

                await audit.WriteAsync(tx, req.Action, "fax", id, detailsObj, null, ctx.RequestAborted);
                await tx.CommitAsync(ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Deliveries & Notifications ----
            app.MapPost("/api/faxes/{id:int}/deliver", async (int id, DeliverRequest req, HttpContext ctx, DeliveryRepository delivery) =>
            {
                var user = GetUser(ctx);
                var targetBranchId = IsAdmin(user) ? req.BranchId : user.Branch!.Id;
                await delivery.DeliverAsync(id, targetBranchId, req.SoldierId, req.ReceivedAt, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/deliveries/bulk", async (BulkDeliverRequest req, HttpContext ctx, DeliveryRepository delivery) =>
            {
                RequireAdmin(ctx);
                var result = await delivery.DeliverManyAsync(req.FaxIds, req.BranchId, req.SoldierId, req.ReceivedAt, ctx.RequestAborted);
                return Results.Ok(result);
            });

            app.MapGet("/api/notifications/new-since", async (long? lastRecipientId, HttpContext ctx, ApiBranchFaxService branchFaxes) =>
            {
                var user = GetUser(ctx);
                if (IsAdmin(user))
                    return Results.Ok(Array.Empty<NewFaxNotification>());

                var rows = await branchFaxes.NewSinceAsync(user.Branch!.Id, lastRecipientId.GetValueOrDefault(0), ctx.RequestAborted);
                return Results.Ok(rows);
            });

            // ---- Attachments (streaming) ----
            app.MapGet("/api/faxes/{id:int}/attachments", async (int id, HttpContext ctx, AttachmentRepository attachments) =>
            {
                var list = await attachments.ListAsync(id, ctx.RequestAborted);
                return Results.Ok(list);
            });

            app.MapPost("/api/faxes/{id:int}/attachments", async (int id, HttpContext ctx, Db db, AttachmentRepository attachments) =>
            {
                RequireAdmin(ctx);
                if (!ctx.Request.HasFormContentType)
                    return Results.BadRequest(new ApiErrorResponse("bad_request", "يجب إرسال المرفق بصيغة multipart/form-data."));

                var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file == null || file.Length == 0)
                    return Results.BadRequest(new ApiErrorResponse("bad_request", "الملف المرفق فارغ."));

                var fileName = !string.IsNullOrWhiteSpace(form["fileName"]) ? form["fileName"].ToString() : file.FileName;
                var type = !string.IsNullOrWhiteSpace(form["type"]) ? form["type"].ToString() : Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();

                using var ms = new MemoryStream();
                await file.CopyToAsync(ms, ctx.RequestAborted);
                using var conn = await db.OpenAsync(ctx.RequestAborted);
                using var tx = await conn.BeginTransactionAsync(ctx.RequestAborted);
                var attId = await attachments.AddAsync(tx, id, new PreparedFile(fileName, type, ms.ToArray()), ctx.RequestAborted);
                await tx.CommitAsync(ctx.RequestAborted);
                return Results.Ok(new IdResponse(attId));
            });

            app.MapGet("/api/attachments/{id:int}/download", async (int id, HttpContext ctx, Db db, AttachmentRepository attachments, ApiBranchFaxService branchFaxes) =>
            {
                var user = GetUser(ctx);
                AttachmentInfo? info;
                if (IsAdmin(user))
                {
                    using var conn = await db.OpenAsync(ctx.RequestAborted);
                    info = await conn.QuerySingleOrDefaultAsync<AttachmentInfo>(
                        new CommandDefinition(
                            "SELECT id AS Id, fax_id AS FaxId, file_name AS FileName, `type` AS Type, `size` AS Size FROM attachments WHERE id = @id;",
                            new { id },
                            cancellationToken: ctx.RequestAborted));
                }
                else
                {
                    info = await branchFaxes.GetVisibleAttachmentAsync(id, ctx.RequestAborted);
                }

                if (info == null)
                    return Results.NotFound(new ApiErrorResponse("not_found", "المرفق غير موجود."));

                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.ContentLength = info.Size;
                ctx.Response.Headers.ContentDisposition = $"attachment; filename*=UTF-8''{Uri.EscapeDataString(info.FileName)}";
                await attachments.CopyToAsync(id, ctx.Response.Body, ctx.RequestAborted);
                return Results.Empty;
            });

            app.MapDelete("/api/attachments/{id:int}", async (int id, HttpContext ctx, AttachmentRepository attachments) =>
            {
                RequireAdmin(ctx);
                await attachments.RemoveAsync(id, ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Branches ----
            app.MapGet("/api/branches", async (bool? includeInactive, HttpContext ctx, ApiBranchService branches) =>
            {
                var user = GetUser(ctx);
                var list = IsAdmin(user)
                    ? await branches.ListAsync(includeInactive ?? false, hideUsernames: false, ctx.RequestAborted)
                    : await branches.ListAsync(includeInactive: false, hideUsernames: true, ctx.RequestAborted);
                return Results.Ok(list);
            });

            app.MapPost("/api/branches", async (CreateBranchRequest req, HttpContext ctx, ApiBranchService branches) =>
            {
                RequireAdmin(ctx);
                var id = await branches.AddAsync(req.Name, req.Username, req.Password, ctx.RequestAborted);
                return Results.Ok(new IdResponse(id));
            });

            app.MapPut("/api/branches/{id:int}", async (int id, UpdateBranchRequest req, HttpContext ctx, ApiBranchService branches) =>
            {
                RequireAdmin(ctx);
                await branches.UpdateAsync(id, req.Name, req.NewPassword, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPatch("/api/branches/{id:int}/active", async (int id, SetBranchActiveRequest req, HttpContext ctx, ApiBranchService branches) =>
            {
                RequireAdmin(ctx);
                await branches.SetActiveAsync(id, req.IsActive, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPut("/api/branches/{id:int}/password", async (int id, ResetPasswordRequest req, HttpContext ctx, ApiBranchService branches) =>
            {
                RequireAdmin(ctx);
                await branches.ResetPasswordAsync(id, req.Password, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapDelete("/api/branches/{id:int}", async (int id, HttpContext ctx, ApiBranchService branches) =>
            {
                RequireAdmin(ctx);
                await branches.DeleteAsync(id, ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Soldiers ----
            app.MapGet("/api/soldiers/counts", async (HttpContext ctx, SoldierRepository soldiers) =>
            {
                GetUser(ctx);
                var counts = await soldiers.GetActiveCountsByBranchAsync(ctx.RequestAborted);
                return Results.Ok(new SoldierCountsResponse(counts));
            });

            app.MapGet("/api/branches/{id:int}/soldiers", async (int id, HttpContext ctx, SoldierRepository soldiers) =>
            {
                var user = GetUser(ctx);
                var targetBranchId = IsAdmin(user) ? id : user.Branch!.Id;
                var list = await soldiers.ListActiveAsync(targetBranchId, ctx.RequestAborted);
                return Results.Ok(list);
            });

            app.MapPost("/api/soldiers", async (CreateSoldierRequest req, HttpContext ctx, SoldierRepository soldiers) =>
            {
                RequireAdmin(ctx);
                var id = await soldiers.AddAsync(new Soldier(0, req.BranchId, req.Name, req.Mobile, req.DischargeDate, false), ctx.RequestAborted);
                return Results.Ok(new IdResponse(id));
            });

            app.MapPut("/api/soldiers/{id:int}", async (int id, UpdateSoldierRequest req, HttpContext ctx, SoldierRepository soldiers) =>
            {
                RequireAdmin(ctx);
                await soldiers.UpdateAsync(new Soldier(id, req.BranchId, req.Name, req.Mobile, req.DischargeDate, false), ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/soldiers/discharge-due", async (HttpContext ctx, SoldierRepository soldiers) =>
            {
                RequireAdmin(ctx);
                var count = await soldiers.DischargeDueAsync(ctx.RequestAborted);
                return Results.Ok(new CountResponse(count));
            });

            // ---- Sources ----
            app.MapGet("/api/sources", async (HttpContext ctx, SourceRepository sources) =>
            {
                var list = await sources.ListAsync(ctx.RequestAborted);
                return Results.Ok(list);
            });

            app.MapPost("/api/sources", async (CreateSourceRequest req, HttpContext ctx, SourceRepository sources) =>
            {
                RequireAdmin(ctx);
                var id = await sources.AddAsync(req.Name, ctx.RequestAborted);
                return Results.Ok(new IdResponse(id));
            });

            app.MapPut("/api/sources/{id:int}", async (int id, RenameSourceRequest req, HttpContext ctx, SourceRepository sources) =>
            {
                RequireAdmin(ctx);
                await sources.RenameAsync(id, req.Name, ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapDelete("/api/sources/{id:int}", async (int id, HttpContext ctx, SourceRepository sources) =>
            {
                RequireAdmin(ctx);
                await sources.DeleteAsync(id, ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Settings ----
            app.MapGet("/api/settings/{key}", async (string key, HttpContext ctx, SettingsRepository settings) =>
            {
                var user = GetUser(ctx);
                if (!IsAdmin(user) &&
                    !string.Equals(key, SettingsRepository.LogoKey, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(key, SettingsRepository.ReminderMinutesKey, StringComparison.OrdinalIgnoreCase))
                {
                    return Results.Json(new ApiErrorResponse("forbidden", "ليس لديك صلاحية لتنفيذ هذا الإجراء."), statusCode: StatusCodes.Status403Forbidden);
                }

                var bytes = await settings.GetAsync(key, ctx.RequestAborted);
                return bytes == null || bytes.Length == 0
                    ? Results.NoContent()
                    : Results.File(bytes, "application/octet-stream");
            });

            app.MapPut("/api/settings/{key}", async (string key, HttpContext ctx, SettingsRepository settings) =>
            {
                RequireAdmin(ctx);
                using var ms = new MemoryStream();
                await ctx.Request.Body.CopyToAsync(ms, ctx.RequestAborted);
                await settings.SetAsync(key, ms.ToArray(), ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Templates ----
            app.MapGet("/api/templates/{type}", async (string type, HttpContext ctx, ApiTemplateService templates) =>
            {
                if (!Enum.TryParse<TemplateType>(type, ignoreCase: true, out var parsed))
                    return Results.BadRequest(new ApiErrorResponse("bad_request", "نوع القالب غير صالح."));

                var bytes = await templates.GetCustomBytesAsync(parsed, ctx.RequestAborted);
                return bytes == null || bytes.Length == 0
                    ? Results.NoContent()
                    : Results.File(bytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            });

            app.MapPut("/api/templates/{type}", async (string type, HttpContext ctx, ApiTemplateService templates) =>
            {
                RequireAdmin(ctx);
                if (!Enum.TryParse<TemplateType>(type, ignoreCase: true, out var parsed))
                    return Results.BadRequest(new ApiErrorResponse("bad_request", "نوع القالب غير صالح."));

                using var ms = new MemoryStream();
                await ctx.Request.Body.CopyToAsync(ms, ctx.RequestAborted);
                await templates.SaveAsync(parsed, ms.ToArray(), ctx.RequestAborted);
                return Results.NoContent();
            });

            app.MapPost("/api/templates/{type}/reset", async (string type, HttpContext ctx, ApiTemplateService templates) =>
            {
                RequireAdmin(ctx);
                if (!Enum.TryParse<TemplateType>(type, ignoreCase: true, out var parsed))
                    return Results.BadRequest(new ApiErrorResponse("bad_request", "نوع القالب غير صالح."));

                await templates.ResetAsync(parsed, ctx.RequestAborted);
                return Results.NoContent();
            });

            // ---- Audit Log ----
            app.MapGet("/api/audit", async (
                HttpContext ctx,
                AuditRepository audit,
                DateTime? from,
                DateTime? to,
                string? actor,
                string? action,
                string? registryNo,
                int? page) =>
            {
                RequireAdmin(ctx);
                AuditAction? parsedAction = null;
                if (!string.IsNullOrWhiteSpace(action) && Enum.TryParse<AuditAction>(action, ignoreCase: true, out var act))
                    parsedAction = act;

                var pageNum = page.GetValueOrDefault(1) < 1 ? 1 : page.GetValueOrDefault(1);
                var result = await audit.SearchAsync(from, to, actor, parsedAction, registryNo, pageNum, ctx.RequestAborted);
                return Results.Ok(result);
            });

            await app.RunAsync();
        }

        private static AuthenticatedUser GetUser(HttpContext ctx)
        {
            if (ctx.Items.TryGetValue(AuthItemKey, out var obj) && obj is AuthenticatedUser user)
                return user;
            throw new UnauthorizedAccessException("يرجى تسجيل الدخول أولاً.");
        }

        private static bool IsAdmin(AuthenticatedUser user) =>
            string.Equals(user.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase);

        private static void RequireAdmin(HttpContext ctx)
        {
            if (!IsAdmin(GetUser(ctx)))
                throw new UnauthorizedAccessException("هذا الإجراء مخصص لمكتب المتابعة (admin) فقط.");
        }

        private static IReadOnlyList<int>? ParseIds(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv))
                return null;

            var list = new List<int>();
            foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out var id) && id > 0)
                    list.Add(id);
            }

            return list.Count > 0 ? list : null;
        }

        private static Task WriteErrorAsync(HttpContext ctx, int statusCode, string code, string message)
        {
            if (ctx.Response.HasStarted)
                return Task.CompletedTask;

            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.WriteAsJsonAsync(new ApiErrorResponse(code, message));
        }
    }
}
