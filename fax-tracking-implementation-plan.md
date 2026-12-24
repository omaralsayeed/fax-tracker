# Fax Tracking System Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A WinForms fax tracking system with a Server edition (office) and a Client edition (branches) over one LAN.

**Architecture:** Both apps share a `Core` library. The server app reads and writes MariaDB tables directly; branch users can only execute stored procedures. All business rules that a branch can trigger live in the database.

**Tech Stack:** C#, .NET Framework 4.8, WinForms, MariaDB LTS x64, MySqlConnector, Dapper, DocumentFormat.OpenXml, Word automation (late binding), Microsoft.Windows.SDK.Contracts (Windows.Data.Pdf), PDFsharp, xUnit, Inno Setup.

**Spec:** `fax-tracking-tech-spec.md` (v0.2)

## Global Constraints

- Windows 10, HDD, up to 4 GB RAM. Targets: cold start under 5 s, list or search under 1 s.
- Single LAN, static server IP, port 3306 open to the LAN only. No internet dependency.
- Arabic UI, `RightToLeft = Yes` and `RightToLeftLayout = true` on every form. All tables `utf8mb4`.
- Lists return 50 rows per page and never read attachment data.
- All database and file work is async; no blocking calls on the UI thread.
- Time comes from the server (`NOW()`, `CURDATE()`), never the client PC.
- Registry number: `YYYY-MM-DD-N`, `N` restarts at 1 daily.
- Attachments: images and PDF, max 25 MB per file, stored in 1 MB chunks.
- Client polls every 10 minutes and at startup.
- `audit_log` is append-only.
- Every value passed to SQL is a parameter.

## Plan decisions beyond the spec (confirm before starting)

- "Delivered" / "seen" filters mean **all** recipient branches. In the client they mean the logged-in branch.
- Bulk delivery skips faxes already delivered to that branch, so an earlier receiver is never overwritten.
- Images are saved as JPEG quality 80, longest side at most 2339 px (A4 at 200 DPI).
- Backup runs as a Windows Scheduled Task, because `mariabackup` needs access to the data folder.

## Review Focus

1. Upload fails or is cancelled midway: no half-saved fax or attachment remains (Task 6).
2. Editing a fax's branches: kept branches retain delivery and seen data and are not re-notified (Task 7).
3. A soldier is discharged while the delivery dialog is open: saving is rejected with a clear message (Task 8).
4. Word splits `{{Subject}}` across runs, or a value is empty: output has the value or blank, never a raw placeholder (Task 15).
5. Server PC is off or the cable is pulled: the client stays open, says so, and recovers without restart (Task 17).

## File Structure

```
FaxTracker.sln
db/
  001_schema.sql          tables, indexes
  002_security.sql        role, grants, admin user
  003_branch_procs.sql    procedures used by clients
  004_events.sql          daily discharge
src/Core/
  Models/                 records and enums shared by both apps
  Data/                   Db, Migrator, one repository per aggregate
  Services/               AttachmentProcessor, RegistryNumber, Countdown
  Documents/              TemplateFiller, WordAutomation, PdfTools, PrintService
  Ui/                     RtlForm, AsyncRunner, FaxGrid, FilterPanel, AttachmentViewer
src/ServerApp/            Forms/ (Login, Main, FaxEdit, FaxDetails, Delivery, Settings/*, AuditLog)
src/ClientApp/            Forms/ (Login, Main, FaxDetails, Delivery), Notifier, CredentialStore
src/BackupTool/           console: backup and restore
tests/Core.Tests/         unit tests
tests/Db.Tests/           integration tests against a local MariaDB
installer/                server.iss, client.iss
```

## Shared types (defined in Task 1, used everywhere)

```csharp
public sealed record Branch(int Id, string Name, string DbUsername, bool IsActive);
public sealed record Soldier(int Id, int BranchId, string Name, string Mobile, DateTime DischargeDate, bool IsDischarged);
public sealed record Source(int Id, string Name);
public sealed record Presentation(string Presenter, DateTime ScheduledAt, string Notes, DateTime? PresentedAt);
public sealed record RecipientInput(int BranchId, int? SoldierId, DateTime? ReceivedAt);
public sealed record FaxInput(string Subject, int SourceId, string HeadEndorsement, string DeputyEndorsement,
    IReadOnlyList<RecipientInput> Recipients, Presentation Presentation);   // Presentation null = none
public sealed record FaxFilter(string Text, DateTime? From, DateTime? To, IReadOnlyList<int> BranchIds,
    IReadOnlyList<int> SourceIds, bool? Delivered, bool? Seen, bool? HasPresentation);
public enum FaxScope { Active, Archived, Trash }
public sealed record Page<T>(IReadOnlyList<T> Items, int TotalCount);
```

C# records on `net48` need `LangVersion` 10 and an `IsExternalInit` shim in `Core`.

---

## Milestone 1: Foundation

### Task 1: Solution and schema

**Files:** Create `FaxTracker.sln`, all projects, `db/001_schema.sql`, `src/Core/Models/*.cs`, `src/Core/Data/Db.cs`, `src/Core/Data/Migrator.cs`, `tests/Db.Tests/SchemaTests.cs`

**Interfaces:**
- Produces: the shared types; `Db(string connectionString)` with `Task<MySqlConnection> OpenAsync()`; `Task Migrator.ApplyAsync(Db db, string scriptFolder)`; `const int Migrator.SchemaVersion = 1`; test fixture `TestDb` that creates and drops a throwaway database.

Schema follows spec section 5, plus `fax_recipients.id` (auto-increment, used for notifications) and unique keys on `faxes.registry_no`, `fax_recipients(fax_id, branch_id)`, `fax_views(fax_id, branch_id)`.

- [ ] Write failing test `Migrate_CreatesAllTables`: after `ApplyAsync`, `information_schema.tables` contains exactly the 13 tables of spec section 5.
- [ ] Write failing test `Migrate_Twice_IsNoOp`: second call succeeds and `settings.schema_version` is `1`.
- [ ] Run `dotnet test tests/Db.Tests`. Expected: FAIL (no migrator).
- [ ] Write the script and `Migrator`.
- [ ] Run again. Expected: PASS. Commit `chore: solution and schema`.

### Task 2: Accounts and permissions

**Files:** Create `db/002_security.sql`, `src/Core/Data/AccountRepository.cs`, `tests/Db.Tests/SecurityTests.cs`

**Interfaces:**
- Produces: MariaDB role `fax_branch`; DB users `admin` and one per branch;
  `Task CreateBranchAccountAsync(string username, string password)`, `Task ResetPasswordAsync(string username, string password)`, `Task SetLockedAsync(string username, bool locked)`, `Task DropAccountAsync(string username)`.

`CREATE USER` cannot take parameters: accept only usernames matching `^[a-z0-9_]{3,32}$`, never `admin` or `root`, and escape the password with `MySqlHelper.EscapeString`. Locking uses `ALTER USER ... ACCOUNT LOCK`. Grant `admin` rights table by table, with only `SELECT, INSERT` on `audit_log`.

- [ ] Write failing tests: `BranchUser_CannotSelectFaxes` (error 1142), `Admin_CannotUpdateOrDeleteAuditLog` (error 1142), `LockedUser_CannotConnect`, `CreateAccount_RejectsUsername("a'; DROP")` throws `ArgumentException`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Commit `feat: database accounts and permissions`.

### Task 3: Audit log

**Files:** Create `src/Core/Data/AuditRepository.cs`, `src/Core/Models/AuditEntry.cs`, `tests/Db.Tests/AuditTests.cs`

**Interfaces:**
- Produces: `enum AuditAction { Login, FaxAdd, FaxEdit, FaxArchive, FaxRestore, FaxDelete, FaxPurge, AttachmentAdd, AttachmentRemove, Download, Print, Export, Delivery, FirstView, Presented, SettingsChange, Backup, Restore, Discharge }`
- `Task WriteAsync(MySqlTransaction tx, AuditAction action, string entity, int? entityId, object details)`
- `Task<Page<AuditEntry>> SearchAsync(DateTime? from, DateTime? to, string actor, AuditAction? action, string registryNo, int page)`

Actor is taken from `USER()`, time from `NOW()`, PC name from a parameter filled with `Environment.MachineName`. Details are JSON; edits store `{"field": {"old": ..., "new": ...}}`.

- [ ] Write failing tests: `Write_InRolledBackTransaction_LeavesNoEntry`; `Search_ByActionAndDate_ReturnsNewestFirst`; `Search_Page2_SkipsFirst50`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: audit log`.

### Task 4: Branches, soldiers, sources

**Files:** Create `src/Core/Data/BranchRepository.cs`, `SoldierRepository.cs`, `SourceRepository.cs`, `db/004_events.sql`, `tests/Db.Tests/ReferenceDataTests.cs`

**Interfaces:**
- Consumes: `AccountRepository`, `AuditRepository`.
- Produces: `BranchRepository.AddAsync(string name, string username, string password)`, `SetActiveAsync(int id, bool active)`, `DeleteAsync(int id)`, `ListAsync(bool includeInactive)`; `SoldierRepository.AddAsync(Soldier s)`, `UpdateAsync`, `ListActiveAsync(int branchId)`, `DischargeDueAsync()`; `SourceRepository.AddAsync(string name)`, `RenameAsync(int id, string name)`, `DeleteAsync(int id)`, `ListAsync()`.

Each change writes an audit entry. The event `ev_discharge` runs daily at 00:05 and does the same work as `DischargeDueAsync`.

- [ ] Write failing tests:
  - `DeleteBranch_WithFaxes_Throws`; `Deactivate_LocksAccount`.
  - `Discharge_DueToday`: `is_discharged = 1`, `mobile IS NULL`, absent from `ListActiveAsync`; a soldier due tomorrow is unchanged.
  - `DeleteSource_UsedByFax`: succeeds, `faxes.source_id IS NULL`, `source_name` unchanged.
  - `RenameSource_UpdatesLinkedFaxNames`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: reference data and discharge`.

## Milestone 2: Fax domain

### Task 5: Create fax

**Files:** Create `src/Core/Data/FaxRepository.cs`, `src/Core/Services/FaxValidator.cs`, `tests/Db.Tests/FaxCreateTests.cs`, `tests/Core.Tests/FaxValidatorTests.cs`

**Interfaces:**
- Produces: `Task<int> FaxRepository.CreateAsync(FaxInput input, IReadOnlyList<PreparedFile> files)` (files are wired in Task 6); `IReadOnlyList<string> FaxValidator.Validate(FaxInput input)` returning Arabic messages; `Task<FaxDetails> GetAsync(int id)`.

Required: subject, source, at least one branch, and presentation time when there is a presentation. Get `N` inside the insert transaction:

```sql
INSERT INTO daily_counters (day, last_no) VALUES (CURDATE(), LAST_INSERT_ID(1))
ON DUPLICATE KEY UPDATE last_no = LAST_INSERT_ID(last_no + 1);
```

- [ ] Write failing tests: `FirstFaxOfDay_Is_yyyy_MM_dd_1`; `TwentyParallelCreates_GiveUniqueNumbers1To20`; `NewDay_RestartsAt1` (seed a counter for yesterday); `Validate_NoBranches_ReturnsError`; `Validate_PresentationWithoutTime_ReturnsError`; `Create_SavesBothEndorsements`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: create fax`.

### Task 6: Attachments

**Files:** Create `src/Core/Services/AttachmentProcessor.cs`, `src/Core/Data/AttachmentRepository.cs`, tests in both projects.

**Interfaces:**
- Produces: `record PreparedFile(string Name, string Type, byte[] Data)`; `PreparedFile AttachmentProcessor.Prepare(string path)`; `AttachmentRepository.AddAsync(MySqlTransaction tx, int faxId, PreparedFile file)`, `ListAsync(int faxId)` (metadata only), `CopyToAsync(int attachmentId, Stream target, CancellationToken ct)`, `RemoveAsync(int attachmentId)`.

Accept `.jpg .jpeg .png .bmp .tif .pdf`, checking the file header as well as the extension. Read chunks one at a time so a large file is never loaded twice in memory. Multi-page TIFF becomes one image per page.

- [ ] Write failing tests: `Prepare_LargeImage_LongSideIs2339`; `Prepare_SmallImage_NotUpscaled`; `Prepare_Over25MB_Throws`; `Prepare_ExeRenamedToPdf_Throws`; `RoundTrip_3_5MB_Uses4Chunks_SameSha256`; `Create_WhenSecondFileFails_NoFaxNoChunksSaved`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: attachments`.

### Task 7: Edit, archive, trash

**Files:** Modify `FaxRepository.cs`; test `tests/Db.Tests/FaxLifecycleTests.cs`

**Interfaces:**
- Produces: `UpdateAsync(int id, FaxInput input, IReadOnlyList<PreparedFile> added, IReadOnlyList<int> removed)`, `SetArchivedAsync(IReadOnlyList<int> ids, bool archived)`, `TrashAsync(IReadOnlyList<int> ids)`, `RestoreAsync(IReadOnlyList<int> ids)`, `PurgeAsync(IReadOnlyList<int> ids)`, `MarkPresentedAsync(int faxId)`.

`UpdateAsync` diffs recipients: never delete and reinsert a kept row. Purge is allowed only for trashed faxes and keeps audit entries.

- [ ] Write failing tests: `Update_KeptBranch_RetainsRecipientIdDeliveryAndViews`; `Update_AddedBranch_GetsNewRecipientId`; `Update_DoesNotChangeRegistryNo`; `Update_WritesOldAndNewToAudit`; `Purge_NotTrashed_Throws`; `Create_AfterPurge_DoesNotReuseNumber`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: fax lifecycle`.

### Task 8: Delivery

**Files:** Create `src/Core/Data/DeliveryRepository.cs`, `tests/Db.Tests/DeliveryTests.cs`

**Interfaces:**
- Produces: `DeliverAsync(int faxId, int branchId, int soldierId, DateTime? receivedAt)`; `Task<BulkResult> DeliverManyAsync(IReadOnlyList<int> faxIds, int branchId, int soldierId, DateTime? receivedAt)`; `record BulkResult(int Delivered, IReadOnlyList<SkippedFax> Skipped)`; `record SkippedFax(string RegistryNo, string Reason)`.

`receivedAt` null means `NOW()`. Every delivery and change writes a `Delivery` audit entry. Re-check inside the transaction that the soldier is active and belongs to the branch. Copy the name into `receiver_name`.

- [ ] Write failing tests: `Deliver_OtherBranchSoldier_Throws`; `Deliver_DischargedSoldier_Throws`; `Deliver_OneOfThree_OthersStayPending`; `Bulk_SkipsFaxWithoutBranch_AndAlreadyDelivered`; `ReceiverName_SurvivesDischarge`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: delivery`.

### Task 9: Branch procedures

**Files:** Create `db/003_branch_procs.sql`, `src/Core/Data/BranchGateway.cs`, `tests/Db.Tests/BranchProcTests.cs`

**Interfaces:**
- Produces, as `BranchGateway` methods each calling one `SQL SECURITY DEFINER` procedure:
  `LoginAsync()` (returns `Branch`, schema version), `ListFaxesAsync(FaxFilter f, bool includeOthers, bool presentationsOnly, int page)`, `GetFaxAsync(int id)`, `ReadChunkAsync(int attachmentId, int seq)`, `ListSoldiersAsync()`, `DeliverAsync(int faxId, int soldierId, DateTime? receivedAt)`, `NewSinceAsync(long lastRecipientId)`, `LogAsync(AuditAction action, int faxId)`, `ServerNowAsync()`.

The caller's branch is `SUBSTRING_INDEX(USER(),'@',1)`; no procedure accepts a branch id as the caller's identity. Every procedure rejects inactive branches and hides trashed faxes. `LoginAsync` writes a `Login` audit entry. `GetFaxAsync` records the view. `LogAsync` accepts only `Download`, `Print`, `Export`.

- [ ] Write failing tests:
  - `Get_Twice_KeepsFirstSeen_UpdatesLastSeen`, one `FirstView` audit entry.
  - `Get_OtherBranchFax_Allowed_AndLogged`.
  - `Deliver_FaxNotAddressedToCaller_Fails`.
  - `Get_TrashedFax_ReturnsNothing`; `Get_ArchivedFax_Works`.
  - `DeactivatedBranch_OpenConnection_IsRejected`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: branch procedures`.

### Task 10: Listing, search, filters

**Files:** Modify `FaxRepository.cs`, `db/003_branch_procs.sql`; test `tests/Db.Tests/SearchTests.cs`

**Interfaces:**
- Produces: `Task<Page<FaxRow>> SearchAsync(FaxScope scope, FaxFilter filter, bool presentationsOnly, int page)`; `FaxRow(Id, RegistryNo, Subject, SourceName, BranchNames, DeliveredCount, SeenCount, RecipientCount, ScheduledAt, PresentedAt, CreatedAt)`.

OR within a filter, AND across filters. `To` includes the whole day. Admin and branch queries must give the same result for the same filter.

- [ ] Write failing tests: `TwoSources_OneBranch_CombinesCorrectly`; `ToDate_IncludesFaxAt2359`; `ArabicSubjectSearch_Matches`; `PercentSign_IsLiteral`; `Page_Returns50AndTotal`; `Delivered_True_RequiresAllBranches`.
- [ ] Add `Search_30000Faxes_Under1s` using a seed script.
- [ ] Run, expect FAIL. Implement. Run, expect PASS. Commit `feat: search and filters`.

## Milestone 3: Server app

UI tasks keep logic in testable presenter classes; layout is verified by hand.

### Task 11: Shell and login

**Files:** Create `src/Core/Ui/RtlForm.cs`, `AsyncRunner.cs`, `src/ServerApp/Program.cs`, `Forms/LoginForm.cs`, `Forms/MainForm.cs`

**Interfaces:**
- Produces: `RtlForm : Form`; `Task AsyncRunner.RunAsync(Control owner, Func<CancellationToken, Task> work)` (wait cursor, disables the owner, Arabic error dialog, file log).

- [ ] Implement login as `admin`, schema version check, discharge on startup, global exception logging, single instance.
- [ ] Verify: wrong password shows an Arabic message; correct password opens the main form laid out right-to-left.
- [ ] Commit `feat: server shell`.

### Task 12: Fax list, add/edit, details, delivery

**Files:** Create `src/Core/Ui/FaxGrid.cs`, `FilterPanel.cs`, `AttachmentViewer.cs`, `src/ServerApp/Forms/FaxListView.cs`, `FaxEditForm.cs`, `FaxDetailsForm.cs`, `DeliveryForm.cs`; test `tests/Core.Tests/FaxListPresenterTests.cs`

**Interfaces:**
- Consumes: Tasks 5 to 10.
- Produces: `FaxGrid` (checkbox column, paging, configurable row buttons); `FilterPanel.Changed(FaxFilter)`; `AttachmentViewer.Show(int attachmentId, Func<int, Stream, Task> loader)`.

- [ ] Write failing presenter tests: `FilterChange_ResetsToPage1`; `PageChange_ClearsSelection`; `BulkButtons_DisabledWithoutSelection`.
- [ ] Implement presenter; run, expect PASS.
- [ ] Build list with row actions **View, Archive, Deliver**, bulk **Archive, Delete, Deliver, Print** (Print wired in Task 16), Archive and Trash pages, Refresh button.
- [ ] Build add/edit form with all fields of spec 7.2; presentation fields appear only when checked. Optional receiver per branch row.
- [ ] Build details form: delivery and seen per branch; preview, download one, download all (audited as `Download`). PDF preview renders one page at a time.
- [ ] Verify: add a fax with 2 branches and 3 files; deliver to one; list shows 1 of 2.
- [ ] Commit `feat: server fax screens`.

### Task 13: Settings and audit screens

**Files:** Create `src/ServerApp/Forms/Settings/SettingsForm.cs`, `BranchesForm.cs`, `SoldiersForm.cs`, `SourcesForm.cs`, `LogoForm.cs`, `Forms/AuditLogView.cs`

- [ ] Create `src/Core/Data/SettingsRepository.cs` (`GetAsync(string key)`, `SetAsync(string key, byte[] value)`) for the logo and reminder minutes.
- [ ] Each settings button opens its own window: Branches (with soldiers and account), Sources, Logo, Templates (Task 15), Backup (Task 19).
- [ ] Audit page: read-only, filters for date, actor, action, registry number.
- [ ] Verify: disabled branch disappears from the fax form; new logo appears after restart; every change shows in the audit page.
- [ ] Commit `feat: settings and audit screens`.

### Task 14: Personal presentations page

**Files:** Create `src/Core/Services/Countdown.cs`, `src/ServerApp/Forms/PresentationsView.cs`, `tests/Core.Tests/CountdownTests.cs`

**Interfaces:**
- Produces: `CountdownState Countdown.Get(DateTime scheduledAt, DateTime serverNow, TimeSpan lead)` returning `(string Text, bool IsDue, bool IsOverdue, bool ShouldRemind)`.

- [ ] Write failing tests: `31MinutesBefore_NoRemind`; `30MinutesBefore_Remind`; `AtTime_IsDue`; `OneSecondAfter_IsOverdue`; `TwoDaysBefore_TextShowsDays`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Build page: one 1-second timer for visible rows, overdue rows red, "تم العرض" button, filter for presented items, one reminder before and one at the time per fax.
- [ ] Commit `feat: presentations page`.

## Milestone 4: Documents

### Task 15: Template module

**Files:** Create `src/Core/Documents/TemplateFiller.cs`, `TemplateRepository.cs`, `templates/fax.docx`, `templates/presentation.docx`, `tests/Core.Tests/TemplateFillerTests.cs`

**Interfaces:**
- Produces: `void TemplateFiller.Fill(Stream docx, IReadOnlyDictionary<string,string> values, byte[] logo)`; `TemplateRepository.GetAsync(TemplateType type)`, `SaveAsync`, `ResetAsync`.
- Placeholders: `RegistryNo, Subject, Source, Branches, CreatedAt, ReceivedAt, Receiver, HeadEndorsement, DeputyEndorsement, Presenter, ScheduledAt, Notes, Logo`.

Merge runs per paragraph before replacing; process body, tables, headers, footers, and text boxes. Line breaks in values become Word breaks.

- [ ] Write failing tests: `SplitRuns_AreReplaced`; `PlaceholderInHeaderAndTable_Replaced`; `EmptyValue_LeavesBlank`; `UnknownPlaceholder_IsRemoved`; `ArabicValue_KeepsRtlRunProperties`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Add the Templates window: open in Word, replace, restore default.
- [ ] Commit `feat: templates`.

### Task 16: Print and export

**Files:** Create `src/Core/Documents/WordAutomation.cs`, `PdfTools.cs`, `PrintService.cs`; tests `tests/Core.Tests/PrintServiceTests.cs`

**Interfaces:**
- Produces: `interface IWordAutomation { Task ToPdfAsync(string docx, string pdf); }`; `PrintService.ExportAsync(IReadOnlyList<FaxDetails> faxes, TemplateType type, ExportFormat format, string target, IProgress<int> progress, CancellationToken ct)`; `PrintService.PrintAsync(...)` with the same inputs and a printer name.

Run Word on one STA thread, reuse one instance per job, and always close it. Build each full fax as PDF: filled template, then image pages and PDF pages. Word export appends attachments as images.

- [ ] Write failing tests with a fake `IWordAutomation`: `FullFax_PageOrderIsTemplateThenAttachments`; `Bulk_ThreeFaxes_InSelectedOrder`; `Cancel_StopsAndDeletesTempFiles`; `WordThrows_TempFilesDeleted`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Wire **Print full fax, Print personal presentation, Export Word/PDF, Print selected**, with audit entries.
- [ ] Verify on a real printer; no `WINWORD.EXE` remains afterward.
- [ ] Commit `feat: printing and export`.

## Milestone 5: Client, operations, release

### Task 17: Client app

**Files:** Create `src/ClientApp/Program.cs`, `Forms/LoginForm.cs`, `MainForm.cs`, `FaxDetailsForm.cs`, `DeliveryForm.cs`, `CredentialStore.cs`; test `tests/Core.Tests/ClientPermissionTests.cs`

**Interfaces:**
- Consumes: `BranchGateway`, shared UI controls, `PrintService`.
- Produces: `ClientActions.For(bool isOwnFax)` returning `(CanDownload, CanPrint, CanDeliver)`; `CredentialStore.Save/Load/Clear` using DPAPI `CurrentUser`; server IP in a local config file.

- [ ] Write failing tests: own fax gives `(true, true, true)`; other branch gives `(true, true, false)`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Build login, list with "show other branches" checkbox, details, delivery, presentations page with read-only countdown, filters, Refresh. No add, edit, archive, delete, or settings.
- [ ] Verify: stop the MariaDB service; the client shows a disconnected banner and does not crash; start it; the next Refresh works.
- [ ] Commit `feat: client app`.

### Task 18: Tray and notifications

**Files:** Create `src/ClientApp/Notifier.cs`, `tests/Core.Tests/NotifierTests.cs`

**Interfaces:**
- Consumes: `NewSinceAsync`.
- Produces: `Notifier.CheckAsync()` with a saved watermark per branch; interval 10 minutes.

- [ ] Write failing tests: `NewRows_NotifyOnceWithCount`; `SameRows_NoSecondNotify`; `Failure_KeepsWatermark`; `FirstRun_SetsWatermarkWithoutNotifying`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Add tray icon, popup with sound, check at startup, close-to-tray, start with Windows (`HKCU\...\Run`), single instance.
- [ ] Commit `feat: notifications`.

### Task 19: Backup and restore

**Files:** Create `src/BackupTool/Program.cs`, `BackupPlanner.cs`, `src/ServerApp/Forms/Settings/BackupForm.cs`, `tests/Core.Tests/BackupPlannerTests.cs`

**Interfaces:**
- Produces: `BackupPlan BackupPlanner.Next(IReadOnlyList<BackupInfo> existing, DateTime now)` (`Full` or `Incremental`, folders to delete); CLI `BackupTool backup` and `BackupTool restore <date>`.

Full weekly, incremental daily, keep 4 weeks. Delete whole chains only, and only after a successful new full backup.

- [ ] Write failing tests: `NoBackups_IsFull`; `SixDaysAfterFull_Incremental`; `SevenDays_Full`; `FailedFull_DeletesNothing`; `Retention_NeverOrphansIncrementals`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Add scheduled task, "backup now", restore with confirmation and elevation, warning when the drive is missing or the last run failed.
- [ ] Verify by restoring a full plus two incrementals onto a second PC and opening an attachment.
- [ ] Commit `feat: backup and restore`.

### Task 20: Installers

**Files:** Create `installer/server.iss`, `installer/client.iss`, `installer/my.ini`

- [ ] Server: check .NET 4.8, install MariaDB silently as a service, set `innodb_buffer_pool_size=512M` and `event_scheduler=ON`, ask for the admin password, run migrations, add the LAN firewall rule and backup task.
- [ ] Client: check .NET 4.8, ask for the server IP, test the connection.
- [ ] Upgrading keeps data and runs new migrations only.
- [ ] Verify on clean Windows 10 VMs without internet. Commit `build: installers`.

### Task 21: Acceptance on target hardware

- [ ] Seed 30,000 faxes on the server.
- [ ] On a 4 GB HDD PC, measure cold start (under 5 s) and search (under 1 s); record the numbers.
- [ ] Run two clients and the server together for a full working day scenario.
- [ ] Walk through every item in spec section 15 and tick it.
- [ ] Fix failures with a test first, then tag `v1.0.0`.
