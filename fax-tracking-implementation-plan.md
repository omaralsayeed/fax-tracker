# Fax Tracking System Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A WinForms fax tracking system with a Server edition (office) and a Client edition (branches) over one LAN.

**Architecture:** Both apps share a `Core` library. The server app reads and writes MariaDB tables directly; branch users can only execute stored procedures. All business rules that a branch can trigger live in the database.

**Tech Stack:** C#, .NET Framework 4.8, WinForms, ReaLTaiizor `3.8.2.1` (pinned, MIT) wrapped by a shadcn-inspired `FaxTracker.Core.Ui` design system, MariaDB LTS x64, MySqlConnector, Dapper, DocumentFormat.OpenXml, Word automation (late binding), Microsoft.Windows.SDK.Contracts (Windows.Data.Pdf), PDFsharp, xUnit, Inno Setup.

**Spec:** `fax-tracking-tech-spec.md` (v0.2)

## Global Constraints

- Windows 10, HDD, up to 4 GB RAM. Targets: cold start under 5 s, list or search under 1 s.
- Single LAN, static server IP, port 3306 open to the LAN only. No internet dependency.
- Arabic UI, `RightToLeft = Yes` and `RightToLeftLayout = true` on every form. All tables `utf8mb4`.
- **UI kit (strict):** every user-facing screen uses the shared `FaxTracker.Core.Ui` layer and `FaxTheme` tokens. ReaLTaiizor `3.8.2.1` is the only third-party WinForms control library; do not mix Guna UI2, Krypton Toolkit, Syncfusion WinForms, or unstyled stock WinForms controls into screens. `shadcn/ui` is the visual design reference only (web/React, not a runtime dependency). Forms never reference ReaLTaiizor types directly.
- **Modern, colorful, responsive look:** rounded cards, clear hierarchy, generous spacing, vivid indigo primary with cyan accent and semantic success/warning/danger/info colors. Every screen has hover, focus, disabled, loading, empty, and error states. Status is shown by a colored badge plus text/icon, never color alone.
- **Responsive layout:** use `TableLayoutPanel`/`FlowLayoutPanel` with `Dock`, `Anchor`, percent columns, and wrapping toolbars; no absolute pixel placement. Screens must reflow and scroll cleanly at 1024×768, 1366×768, and 1920×1080, at 100%, 125%, and 150% DPI. No clipped or overlapping Arabic text.
- **RTL parity:** every component mirrors correctly with `RightToLeft = Yes` and `RightToLeftLayout = true`; fix RTL/DPI defects inside `FaxTracker.Core.Ui`, not per form.
- **Accessibility:** WCAG AA contrast (4.5:1 body text, 3:1 large text/icons), visible focus, keyboard navigation, `AccessibleName` on icon-only buttons, and click targets at least 36 DIP. Fonts are OS fonts (`Segoe UI`, `Tahoma` fallback); no internet downloads.
- **UI performance:** the component layer must stay within the 5 s cold-start and 4 GB RAM budgets. Lazy-load non-visible pages/tabs and attachments; no idle animation loops; measure startup at Task 10a, Task 11, and Task 21.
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

## UI system (strict — all WinForms screens)

**Toolkit decision:** Use **ReaLTaiizor 3.8.2.1** (MIT, supports `net48`, no dependencies) as the base control library, wrapped behind `FaxTracker.Core.Ui`. Apply a **shadcn-inspired** design system: neutral slate surfaces, rounded bordered cards, restrained shadows, crisp sans-serif typography, one vivid primary plus semantic accent colors, consistent 8-point spacing. `shadcn/ui` is a React/web library, so it is a visual reference only and is never added as a dependency.

**Not used:** Guna UI2 and Syncfusion WinForms (license-gated commercial products, extra deployment/activation risk for an offline LAN installer) and Krypton Toolkit (palette-first look; mixing kits is prohibited). Do not install or reference them. If a ReaLTaiizor control fails RTL, DPI, or startup budget, replace that control with a lightweight custom-drawn control in `FaxTracker.Core.Ui` using the same tokens; never add a second UI library.

### Design tokens (`FaxTheme`)

| Token | Value | Use |
|---|---|---|
| `Background` | `#F6F7FB` | page background |
| `Surface` | `#FFFFFF` | cards, dialogs, grids |
| `SurfaceMuted` | `#F1F5F9` | table headers, disabled fields |
| `Foreground` | `#0F172A` | primary text |
| `MutedForeground` | `#475569` | secondary text, hints |
| `Border` | `#E2E8F0` | card/input/grid borders |
| `Primary` / `PrimaryHover` | `#4F46E5` / `#4338CA` | primary buttons, links, active nav |
| `PrimarySoft` | `#EEF2FF` | selected rows, active nav tint |
| `Accent` / `AccentSoft` | `#0E7490` / `#ECFEFF` | highlights, links/metrics |
| `Success` / `SuccessSoft` | `#047857` / `#ECFDF5` | delivered/seen/connected |
| `Warning` / `WarningSoft` | `#B45309` / `#FEF3C7` | pending/soon/attention |
| `Danger` / `DangerSoft` | `#DC2626` / `#FEF2F2` | overdue/delete/errors |
| `Info` / `InfoSoft` | `#2563EB` / `#EFF6FF` | info banners, neutral badges |
| `BrandGradient` | `#4F46E5` → `#7C3AED` | login/nav header only |

- Typography: `Segoe UI` (fallback `Tahoma`); headings 20/16/13.5 pt semibold, body 11 pt, caption 9.5 pt. All fonts come from `FaxTheme`.
- Shape/spacing: radius 10 DIP cards, 8 DIP inputs/buttons; spacing scale 4/8/12/16/24/32; subtle 1 px border + shadow; 40 DIP control height (36 DIP compact).
- Responsive breakpoints (`UiBreakpoints.For(width)`): `Compact` < 1100 DIP (nav collapses to 64 DIP icon rail/top bar, filter panel stacks, secondary grid columns collapse into row detail), `Medium` 1100–1439 DIP, `Expanded` ≥ 1440 DIP. Minimum window 1024×720; dialogs max 90% of the owner working area with scrollable body and pinned footer.
- Status badges: `Pending` warning, `Delivered`/`Seen` success or info, `Overdue` danger, `Archived` neutral/muted, `Presentation due` accent; always include Arabic text + icon, not color alone.
- No literal `Color.FromArgb`, hex values, or `new Font(...)` outside `FaxTheme`; forms and UI controls resolve all colors/fonts through `FaxTheme` tokens.

### Component inventory (`src/Core/Ui/`)

| Component | Responsibility |
|---|---|
| `RtlForm`, `FaxForm : RtlForm` | theme, RTL, DPI scaling, padding, icon, dialog defaults, busy/error state |
| `UiButton` | Primary/Secondary/Outline/Ghost/Danger/Icon variants, loading spinner, focus ring, min 40 DIP height |
| `UiCard`, `UiStatCard`, `UiSectionHeader` | rounded bordered surfaces and dashboard metrics |
| `UiBadge` | colored semantic status pill |
| `UiBanner` | inline info/success/warning/danger message with Arabic text |
| `UiInput`, `UiComboBox`, `UiDatePicker`, `UiCheckBox`, `UiSwitch` | themed inputs with validation state |
| `UiNavRail`, `UiTabs`, `UiPagination` | navigation; collapses at Compact width |
| `UiDataGrid`, `FaxGrid` | RTL-aware themed grid, zebra rows, hover, status cells, checkbox column |
| `UiEmptyState`, `UiSkeleton`, `UiSpinner` | loading and empty-state feedback |
| `UiDialog`, `UiConfirmDialog`, `UiToast` | themed Arabic RTL dialogs/toasts replacing raw `MessageBox` |

`FilterPanel` and `AttachmentViewer` from Task 12 are built on these primitives; all other forms compose them.

### UI definition of done (every UI task)

- [ ] Screen uses only `FaxTracker.Core.Ui` components and `FaxTheme` tokens; no direct ReaLTaiizor types in forms, no unstyled stock controls, no hardcoded colors/fonts.
- [ ] Arabic RTL verified: labels, icons, nav rail, tables, dialogs, validation, scrollbars, and popups mirror correctly.
- [ ] Responsive check passed at 1024×768, 1366×768, and 1920×1080 at 100%, 125%, and 150% DPI; no clipped/overlapping text; scrolling appears where needed.
- [ ] Hover, focus, disabled, loading, empty, and error states are implemented; contrast meets WCAG AA; keyboard tab order and `AccessibleName`s are set.
- [ ] Manual UI check recorded in the task notes/commit message; no raw `MessageBox`, default grey `DataGridView`, or per-form colors remain.

## Review Focus

1. Upload fails or is cancelled midway: no half-saved fax or attachment remains (Task 6).
2. Editing a fax's branches: kept branches retain delivery and seen data and are not re-notified (Task 7).
3. A soldier is discharged while the delivery dialog is open: saving is rejected with a clear message (Task 8).
4. Word splits `{{Subject}}` across runs, or a value is empty: output has the value or blank, never a raw placeholder (Task 15).
5. Server PC is off or the cable is pulled: the client stays open, says so, and recovers without restart (Task 17).
6. Every screen uses the shared UI system in RTL at 1024×768 through 1920×1080 and 100%–150% DPI: no clipped Arabic text, no stock grey controls, no hardcoded colors, and cold start stays under 5 s (Tasks 10a, 11–14, 17–21).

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
  Ui/                     Theme/FaxTheme, UiBreakpoints, RtlForm, FaxForm, Ui controls, AsyncRunner, FaxGrid, FilterPanel, AttachmentViewer
src/ServerApp/            Forms/ (Login, Main, FaxEdit, FaxDetails, Delivery, Settings/*, AuditLog, UiGallery), app.manifest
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

- [x] Write failing test `Migrate_CreatesAllTables`: after `ApplyAsync`, `information_schema.tables` contains exactly the 13 tables of spec section 5. *(Implemented in `tests/Db.Tests/SchemaTests.cs`; pending live MariaDB run)*
- [x] Write failing test `Migrate_Twice_IsNoOp`: second call succeeds and `settings.schema_version` is `1`. *(Implemented in `tests/Db.Tests/SchemaTests.cs`; pending live MariaDB run)*
- [x] Run `dotnet test tests/Db.Tests`. *(Verified against MariaDB 12.3: PASS)*
- [x] Write the script and `Migrator`. *(Plus `SqlScriptParser`, `FaxTracker.sln`, all 6 `.csproj` projects, shared models, and `Core.Tests` passing 31/31)*
- [x] Run again against live MariaDB LTS. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 2: Accounts and permissions

**Files:** Create `db/002_security.sql`, `src/Core/Data/AccountRepository.cs`, `tests/Db.Tests/SecurityTests.cs`

**Interfaces:**
- Produces: MariaDB role `fax_branch`; DB users `admin` and one per branch;
  `Task CreateBranchAccountAsync(string username, string password)`, `Task ResetPasswordAsync(string username, string password)`, `Task SetLockedAsync(string username, bool locked)`, `Task DropAccountAsync(string username)`.

`CREATE USER` cannot take parameters: accept only usernames matching `^[a-z0-9_]{3,32}$`, never `admin` or `root`, and escape the password with `MySqlHelper.EscapeString`. Locking uses `ALTER USER ... ACCOUNT LOCK`. Grant `admin` rights table by table, with only `SELECT, INSERT` on `audit_log`.

- [x] Write tests: `BranchUser_CannotSelectFaxes` (error 1142), `Admin_CannotUpdateOrDeleteAuditLog` (error 1142), `LockedUser_CannotConnect`, `CreateAccount_RejectsUsername("a'; DROP")` throws `ArgumentException`. *(Implemented in `tests/Db.Tests/SecurityTests.cs`; username/password validation also covered and passing in `tests/Core.Tests/AccountValidationTests.cs`)*
- [x] Implement `db/002_security.sql` and `AccountRepository`. *(No hardcoded credentials; `admin` gets `SELECT, INSERT` only on `audit_log`)*
- [x] Run `tests/Db.Tests/SecurityTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*
- [x] Commit `feat: database accounts and permissions`. *(Included in commit `174b884`)*

### Task 3: Audit log

**Files:** Create `src/Core/Data/AuditRepository.cs`, `src/Core/Models/AuditEntry.cs`, `tests/Db.Tests/AuditTests.cs`

**Interfaces:**
- Produces: `enum AuditAction { Login, FaxAdd, FaxEdit, FaxArchive, FaxRestore, FaxDelete, FaxPurge, AttachmentAdd, AttachmentRemove, Download, Print, Export, Delivery, FirstView, Presented, SettingsChange, Backup, Restore, Discharge }`
- `Task WriteAsync(MySqlTransaction tx, AuditAction action, string entity, int? entityId, object details)`
- `Task<Page<AuditEntry>> SearchAsync(DateTime? from, DateTime? to, string actor, AuditAction? action, string registryNo, int page)`

Actor is taken from `USER()`, time from `NOW()`, PC name from a parameter filled with `Environment.MachineName`. Details are JSON; edits store `{"field": {"old": ..., "new": ...}}`.

- [x] Write tests: `Write_InRolledBackTransaction_LeavesNoEntry`; `Search_ByActionAndDate_ReturnsNewestFirst`; `Search_Page2_SkipsFirst50`. *(Implemented in `tests/Db.Tests/AuditTests.cs`; JSON serialization & LIKE escaping covered and passing in `tests/Core.Tests/AuditSerializationTests.cs`)*
- [x] Implement `AuditEntry`, `AuditAction`, and `AuditRepository`. *(Uses `SUBSTRING_INDEX(USER(), '@', 1)` with optional `actorOverride` for `system` discharge entries; uses `ESCAPE '!'` for LIKE patterns)*
- [x] Run `tests/Db.Tests/AuditTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 4: Branches, soldiers, sources

**Files:** Create `src/Core/Data/BranchRepository.cs`, `SoldierRepository.cs`, `SourceRepository.cs`, `db/004_events.sql`, `tests/Db.Tests/ReferenceDataTests.cs`

**Interfaces:**
- Consumes: `AccountRepository`, `AuditRepository`.
- Produces: `BranchRepository.AddAsync(string name, string username, string password)`, `SetActiveAsync(int id, bool active)`, `DeleteAsync(int id)`, `ListAsync(bool includeInactive)`; `SoldierRepository.AddAsync(Soldier s)`, `UpdateAsync`, `ListActiveAsync(int branchId)`, `DischargeDueAsync()`; `SourceRepository.AddAsync(string name)`, `RenameAsync(int id, string name)`, `DeleteAsync(int id)`, `ListAsync()`.

Each change writes an audit entry. The event `ev_discharge` runs daily at 00:05 and does the same work as `DischargeDueAsync`.

- [x] Write tests:
  - `DeleteBranch_WithFaxes_Throws`; `Deactivate_LocksAccount`.
  - `Discharge_DueToday`: `is_discharged = 1`, `mobile IS NULL`, absent from `ListActiveAsync`; a soldier due tomorrow is unchanged.
  - `DeleteSource_UsedByFax`: succeeds, `faxes.source_id IS NULL`, `source_name` unchanged.
  - `RenameSource_UpdatesLinkedFaxNames`.
  *(Implemented in `tests/Db.Tests/ReferenceDataTests.cs`; pending live MariaDB run)*
- [x] Implement `BranchRepository`, `SoldierRepository`, `SourceRepository`, and `db/004_events.sql`. *(Event parsing verified in `tests/Core.Tests/SqlScriptParserTests.cs`)*
- [x] Run `tests/Db.Tests/ReferenceDataTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Milestone 1 Status Note (2026-12-26)

- **Code, build, and tests:** **Complete & verified** against local **MariaDB 12.3**. `Core.Tests` (**44/44**) and `Db.Tests` (**44/44**) both pass with **0 warnings, 0 errors**.
- **Architectural / design notes:**
  - `db/002_security.sql` uses unqualified table names so it applies cleanly to both production and throwaway test databases, contains no hardcoded passwords, grants `admin` `SELECT, INSERT` only on `audit_log`, grants `CREATE USER ON *.*` and `fax_branch WITH ADMIN OPTION`.
  - In MariaDB, a branch user with zero DB/object privileges cannot connect until `003_branch_procs.sql` grants `EXECUTE` on the stored procedures to `fax_branch` (verified in `SecurityTests.BranchUser_CannotSelectFaxes`).
  - `AuditRepository.WriteAsync` stores `SUBSTRING_INDEX(USER(), '@', 1)` by default and accepts an optional `actorOverride` (`"system"` for `SoldierRepository.DischargeDueAsync` per spec 6.10).
  - `AuditRepository.SearchAsync` uses `ESCAPE '!'` for LIKE patterns so escaping does not depend on `NO_BACKSLASH_ESCAPES`.
  - `BranchRepository` creates/locks DB accounts around transactions with compensating rollback/cleanup on failure, since MariaDB user DDL causes implicit commits.
  - `DischargeDueAsync` and `ev_discharge` do not copy erased soldier mobile numbers into `audit_log.details`.
  - `Nullable` is enabled; `Soldier.Mobile`, `FaxInput.Presentation`, and optional text fields are nullable.
  - `Newtonsoft.Json` `13.0.3` is used in `Core` for `audit_log.details` JSON serialization (clean Arabic output and minimal `net48` binding overhead).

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

- [x] Write tests: `FirstFaxOfDay_Is_yyyy_MM_dd_1`; `TwentyParallelCreates_GiveUniqueNumbers1To20`; `NewDay_RestartsAt1` (seed a counter for yesterday); `Validate_NoBranches_ReturnsError`; `Validate_PresentationWithoutTime_ReturnsError`; `Create_SavesBothEndorsements`. *(DB tests in `tests/Db.Tests/FaxCreateTests.cs` pending MariaDB; validator tests passing in `tests/Core.Tests/FaxValidatorTests.cs`)*
- [x] Implement `FaxModels`, `FaxValidator`, and `FaxRepository.CreateAsync` / `GetAsync`.
- [x] Run `tests/Db.Tests/FaxCreateTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 6: Attachments

**Files:** Create `src/Core/Services/AttachmentProcessor.cs`, `src/Core/Data/AttachmentRepository.cs`, tests in both projects.

**Interfaces:**
- Produces: `record PreparedFile(string Name, string Type, byte[] Data)`; `PreparedFile AttachmentProcessor.Prepare(string path)`; `AttachmentRepository.AddAsync(MySqlTransaction tx, int faxId, PreparedFile file)`, `ListAsync(int faxId)` (metadata only), `CopyToAsync(int attachmentId, Stream target, CancellationToken ct)`, `RemoveAsync(int attachmentId)`.

Accept `.jpg .jpeg .png .bmp .tif .pdf`, checking the file header as well as the extension. Read chunks one at a time so a large file is never loaded twice in memory. Multi-page TIFF becomes one image per page.

- [x] Write tests: `Prepare_LargeImage_LongSideIs2339`; `Prepare_SmallImage_NotUpscaled`; `Prepare_Over25MB_Throws`; `Prepare_ExeRenamedToPdf_Throws`; `RoundTrip_3_5MB_Uses4Chunks_SameSha256`; `Create_WhenSecondFileFails_NoFaxNoChunksSaved`. *(Unit tests passing in `tests/Core.Tests/AttachmentProcessorTests.cs`, incl. multi-page TIFF; DB tests in `tests/Db.Tests/AttachmentTests.cs` pending MariaDB)*
- [x] Implement `AttachmentProcessor` (`Prepare` + `PrepareFiles`) and `AttachmentRepository`.
- [x] Run `tests/Db.Tests/AttachmentTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 7: Edit, archive, trash

**Files:** Modify `FaxRepository.cs`; test `tests/Db.Tests/FaxLifecycleTests.cs`

**Interfaces:**
- Produces: `UpdateAsync(int id, FaxInput input, IReadOnlyList<PreparedFile> added, IReadOnlyList<int> removed)`, `SetArchivedAsync(IReadOnlyList<int> ids, bool archived)`, `TrashAsync(IReadOnlyList<int> ids)`, `RestoreAsync(IReadOnlyList<int> ids)`, `PurgeAsync(IReadOnlyList<int> ids)`, `MarkPresentedAsync(int faxId)`.

`UpdateAsync` diffs recipients: never delete and reinsert a kept row. Purge is allowed only for trashed faxes and keeps audit entries.

- [x] Write tests: `Update_KeptBranch_RetainsRecipientIdDeliveryAndViews`; `Update_AddedBranch_GetsNewRecipientId`; `Update_DoesNotChangeRegistryNo`; `Update_WritesOldAndNewToAudit`; `Purge_NotTrashed_Throws`; `Create_AfterPurge_DoesNotReuseNumber`. *(Implemented in `tests/Db.Tests/FaxLifecycleTests.cs`; pending live MariaDB run)*
- [x] Implement `UpdateAsync`, `SetArchivedAsync`, `TrashAsync`, `RestoreAsync`, `PurgeAsync`, `MarkPresentedAsync` in `FaxRepository`.
- [x] Run `tests/Db.Tests/FaxLifecycleTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 8: Delivery

**Files:** Create `src/Core/Data/DeliveryRepository.cs`, `tests/Db.Tests/DeliveryTests.cs`

**Interfaces:**
- Produces: `DeliverAsync(int faxId, int branchId, int soldierId, DateTime? receivedAt)`; `Task<BulkResult> DeliverManyAsync(IReadOnlyList<int> faxIds, int branchId, int soldierId, DateTime? receivedAt)`; `record BulkResult(int Delivered, IReadOnlyList<SkippedFax> Skipped)`; `record SkippedFax(string RegistryNo, string Reason)`.

`receivedAt` null means `NOW()`. Every delivery and change writes a `Delivery` audit entry. Re-check inside the transaction that the soldier is active and belongs to the branch. Copy the name into `receiver_name`.

- [x] Write tests: `Deliver_OtherBranchSoldier_Throws`; `Deliver_DischargedSoldier_Throws`; `Deliver_OneOfThree_OthersStayPending`; `Bulk_SkipsFaxWithoutBranch_AndAlreadyDelivered`; `ReceiverName_SurvivesDischarge`. *(Implemented in `tests/Db.Tests/DeliveryTests.cs`; pending live MariaDB run)*
- [x] Implement `DeliveryRepository` (with shared `ValidateActiveSoldierAsync` helper reused by `FaxRepository`).
- [x] Run `tests/Db.Tests/DeliveryTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 9: Branch procedures

**Files:** Create `db/003_branch_procs.sql`, `src/Core/Data/BranchGateway.cs`, `tests/Db.Tests/BranchProcTests.cs`

**Interfaces:**
- Produces, as `BranchGateway` methods each calling one `SQL SECURITY DEFINER` procedure:
  `LoginAsync()` (returns `Branch`, schema version), `ListFaxesAsync(FaxFilter f, bool includeOthers, bool presentationsOnly, int page)`, `GetFaxAsync(int id)`, `ReadChunkAsync(int attachmentId, int seq)`, `ListSoldiersAsync()`, `DeliverAsync(int faxId, int soldierId, DateTime? receivedAt)`, `NewSinceAsync(long lastRecipientId)`, `LogAsync(AuditAction action, int faxId)`, `ServerNowAsync()`.

The caller's branch is `SUBSTRING_INDEX(USER(),'@',1)`; no procedure accepts a branch id as the caller's identity. Every procedure rejects inactive branches and hides trashed faxes. `LoginAsync` writes a `Login` audit entry. `GetFaxAsync` records the view. `LogAsync` accepts only `Download`, `Print`, `Export`.

- [x] Write tests:
  - `Get_Twice_KeepsFirstSeen_UpdatesLastSeen`, one `FirstView` audit entry.
  - `Get_OtherBranchFax_Allowed_AndLogged`.
  - `Deliver_FaxNotAddressedToCaller_Fails`.
  - `Get_TrashedFax_ReturnsNothing`; `Get_ArchivedFax_Works`.
  - `DeactivatedBranch_OpenConnection_IsRejected`.
  *(Implemented in `tests/Db.Tests/BranchProcTests.cs`; procedure script parsing verified in `tests/Core.Tests/SqlScriptParserTests.cs`)*
- [x] Implement `db/003_branch_procs.sql` (9 `SQL SECURITY DEFINER` procedures + `GRANT EXECUTE` to `fax_branch`) and `BranchGateway`.
- [x] Run `tests/Db.Tests/BranchProcTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3)*

### Task 10: Listing, search, filters

**Files:** Modify `FaxRepository.cs`, `db/003_branch_procs.sql`; test `tests/Db.Tests/SearchTests.cs`

**Interfaces:**
- Produces: `Task<Page<FaxRow>> SearchAsync(FaxScope scope, FaxFilter filter, bool presentationsOnly, int page)`; `FaxRow(Id, RegistryNo, Subject, SourceName, BranchNames, DeliveredCount, SeenCount, RecipientCount, ScheduledAt, PresentedAt, CreatedAt)`.

OR within a filter, AND across filters. `To` includes the whole day. Admin and branch queries must give the same result for the same filter.

- [x] Write tests: `TwoSources_OneBranch_CombinesCorrectly`; `ToDate_IncludesFaxAt2359`; `ArabicSubjectSearch_Matches`; `PercentSign_IsLiteral`; `Page_Returns50AndTotal`; `Delivered_True_RequiresAllBranches`. *(Implemented in `tests/Db.Tests/SearchTests.cs`; pending live MariaDB run)*
- [x] Add `Search_30000Faxes_Under1s` (`[Trait("Category", "Performance")]`).
- [x] Implement `FaxRepository.SearchAsync` and `sp_branch_list_faxes`.
- [x] Run `tests/Db.Tests/SearchTests.cs` against live MariaDB. Expected: PASS. *(Verified on MariaDB 12.3, incl. `Search_30000Faxes_Under1s`)*

### Milestone 2 Status Note (2026-12-26)

- **Code, build, and tests:** **Complete & verified** against local **MariaDB 12.3**. `FaxTracker.sln` builds with **0 warnings, 0 errors**. `Core.Tests` (**44/44**) and `Db.Tests` (**44/44**, including `Search_30000Faxes_Under1s`) all pass.
- **MariaDB 12.3 fixes applied:**
  - Added [FaxRowDto.cs](file:///d:/Projects/fax-tracker/src/Core/Data/FaxRowDto.cs) so Dapper cleanly materializes `COUNT(DISTINCT ...)` (`Int64` in MariaDB) into `FaxRow` `int` properties.
  - Added jittered retry (up to 25 attempts) in `FaxRepository.CreateAsync` on InnoDB errors `1020` (`Record has changed since last read`) and `1213` (`Deadlock`) during concurrent `daily_counters` upserts.
- **Design notes:**
  - `AttachmentProcessor.PrepareFiles(path)` splits multi-page TIFFs into `name_p1.jpg`, `name_p2.jpg`, ... while `Prepare(path)` matches the single-file signature.
  - `AttachmentRepository.CopyToAsync` reads one 1 MB chunk at a time by `seq` so large files are never buffered twice in memory.
  - `BranchGateway` passes `Environment.MachineName` to procedures that write `audit_log` entries (`Login`, `FirstView`, `Delivery`, `Download`/`Print`/`Export`).
  - `sp_branch_list_faxes` evaluates `Delivered` / `Seen` against the logged-in branch only; `FaxRepository.SearchAsync` evaluates them across all recipient branches (per plan decisions).

## Milestone 3: Server app

UI tasks keep logic in testable presenter classes and build every screen from the shared UI system above; layout is verified by hand across the responsive, RTL, and DPI matrix.

### Task 10a: UI design system and component layer

**Files:** Modify `src/Core/Core.csproj` (add pinned `ReaLTaiizor 3.8.2.1` and WinForms references), create `src/Core/Ui/Theme/FaxTheme.cs`, `UiBreakpoints.cs`, `RtlForm.cs`, `FaxForm.cs`, `Controls/*.cs` (all components in the UI system section), `src/ServerApp/app.manifest`, `src/ServerApp/App.config` (WinForms high-DPI config), `src/ServerApp/Forms/UiGalleryForm.cs`, `tests/Core.Tests/UiThemeTests.cs`.

**Interfaces:**
- Consumes: nothing.
- Produces: `FaxTheme` tokens (colors, fonts, spacing, radii); `UiBreakpoints.For(int width)` returning `Compact | Medium | Expanded`; `RtlForm : Form`; `FaxForm : RtlForm`; the `Ui*` controls listed in the UI system section; `UiGalleryForm` for manual visual review.

- [x] Write failing tests: `Theme_KeyTextPairs_MeetWCAGAA` (contrast of `Foreground`/`Background`, `Foreground`/`Surface`, white on `Primary`, `PrimaryHover`, `Accent`, `Success`, `Danger`, `Info`, and the soft badge/text pairs); `Breakpoints_MapWidths` (`1024 -> Compact`, `1100 -> Medium`, `1439 -> Medium`, `1440 -> Expanded`); `StatusColors_AreSemantic` (pending/delivered/seen/overdue/archived badge tokens). *(Verified in `tests/Core.Tests/UiThemeTests.cs`; `Danger` tuned to `#B91C1C` so `Danger/DangerSoft` meets WCAG AA)*
- [x] Implement `FaxTheme`, `UiBreakpoints`, RTL base forms, and the `Ui*` component layer. *(Uses `ReaLTaiizor 3.8.2.1` `HopeSwitch` in `UiSwitch` + flat custom-drawn `Ui*` controls inside `FaxTracker.Core.Ui`)*
- [x] Add DPI manifest/config (`PerMonitorV2` for net48 WinForms), `AutoScaleMode = Dpi` on base forms, and use only `TableLayoutPanel`/`FlowLayoutPanel`/`Dock`/`Anchor` for layout.
- [ ] Build `UiGalleryForm` in RTL showing every control in default, hover, focus, disabled, loading, error, success, warning, and danger states plus a sample list/card layout; verify at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI. *(`UiGalleryForm` implemented via `--ui-gallery`; manual visual/DPI matrix check pending)*
- [ ] Measure cold start of an empty `FaxForm` shell plus `UiGalleryForm` on the 4 GB HDD target and record the numbers; if ReaLTaiizor drawing pushes startup over 5 s, replace the offending controls with custom-drawn controls behind the same `Ui*` API and re-measure.
- [x] Run `dotnet test tests/Core.Tests`; expect PASS. *(60/60 passed)*
- [ ] Commit `feat: ui design system`.

### Task 11: Shell and login

**Files:** Create `src/Core/Ui/AsyncRunner.cs`, `src/ServerApp/Program.cs`, `Forms/LoginForm.cs`, `Forms/MainForm.cs` (modify `App.config`/manifest if needed)

**Interfaces:**
- Consumes: Task 10a `FaxForm`, `FaxTheme`, `Ui*` controls, `UiDialog`.
- Produces: `Task AsyncRunner.RunAsync(Control owner, Func<CancellationToken, Task> work)` (wait cursor, disables the owner, Arabic error dialog via `UiDialog`, file log).

- [x] Implement login as `admin`, schema version check, discharge on startup, global exception logging, single instance.
- [x] Build login as a centered `UiCard` on the brand gradient background; localized Arabic title/subtitle, themed inputs, inline error `UiBanner`, loading button state, Enter to submit/Esc to close, responsive down to 1024×720.
- [x] Build the main shell with a `UiNavRail` (collapses at Compact width), logo/title, user/branch chip, live server-status pill, and a `UiBanner` area for errors/disconnects; all child pages load into the shell and use the same theme.
- [ ] Verify: wrong password shows an Arabic message in the themed banner/dialog; correct password opens the main form laid out right-to-left; verify at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI; cold start stays under 5 s.
- [ ] Commit `feat: server shell`.

### Task 12: Fax list, add/edit, details, delivery

**Files:** Create `src/Core/Ui/FaxGrid.cs`, `FilterPanel.cs`, `AttachmentViewer.cs`, `src/ServerApp/Forms/FaxListView.cs`, `FaxEditForm.cs`, `FaxDetailsForm.cs`, `DeliveryForm.cs`; test `tests/Core.Tests/FaxListPresenterTests.cs`

**Interfaces:**
- Consumes: Tasks 5 to 10 and Task 10a `FaxTheme`/`Ui*` controls.
- Produces: `FaxGrid` (checkbox column, paging, configurable row buttons); `FilterPanel.Changed(FaxFilter)`; `AttachmentViewer.Show(int attachmentId, Func<int, Stream, Task> loader)`.

- [x] Write failing presenter tests: `FilterChange_ResetsToPage1`; `PageChange_ClearsSelection`; `BulkButtons_DisabledWithoutSelection`. *(Verified in `tests/Core.Tests/FaxListPresenterTests.cs`)*
- [x] Implement presenter; run, expect PASS.
- [x] Build the list on `FaxGrid`/`UiDataGrid` with colored status badges, row actions **View, Archive, Deliver**, bulk **Archive, Delete, Deliver, Print** (Print wired in Task 16) using `UiButton` variants, Archive and Trash tabs/pages, Refresh, selection count, pagination, and loading/empty/error states. The filter bar uses `UiInput`/`UiComboBox`/`UiDatePicker` inside a wrapping `FlowLayoutPanel` that stacks at Compact width.
- [x] Build add/edit as a scrollable `UiCard`/section form with all fields of spec 7.2; use `UiSwitch` for presentation and show presentation fields only when checked; optional receiver per branch row; inline validation plus a top `UiBanner`; max 90% of the owner working area with a pinned footer.
- [x] Build details view with `UiCard`/`UiTabs` for delivery and seen per branch using `UiBadge`s; themed attachment list with type icons, preview/download one, download all (audited as `Download`); PDF preview renders one page at a time with `UiButton` previous/next; all dialogs use `UiDialog`.
- [ ] Verify: add a fax with 2 branches and 3 files; deliver to one; list shows 1 of 2 with the correct colors/badges. Verify every screen at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI in RTL, with no clipped Arabic text and no raw stock controls.
- [ ] Commit `feat: server fax screens`.

### Task 13: Settings and audit screens

**Files:** Create `src/ServerApp/Forms/Settings/SettingsForm.cs`, `BranchesForm.cs`, `SoldiersForm.cs`, `SourcesForm.cs`, `LogoForm.cs`, `Forms/AuditLogView.cs`

- [x] Create `src/Core/Data/SettingsRepository.cs` (`GetAsync(string key)`, `SetAsync(string key, byte[] value)`) for the logo and reminder minutes.
- [x] Each settings button opens its own window on `FaxForm` inside a `UiCard`/`UiTabs` layout: Branches (with soldiers and account, using `UiDataGrid` + `UiBadge` active/inactive), Sources, Logo (preview + upload), Templates (Task 15), Backup (Task 19). Toolbars wrap at Compact width.
- [x] Audit page: read-only `UiDataGrid` with filters for date, actor, action, and registry number that wrap/stack responsively; color-code actions with `UiBadge` (delete/error danger, login/info blue, settings/archive neutral, etc.) and show empty/loading/error states.
- [ ] Verify: disabled branch disappears from the fax form; new logo appears after restart; every change shows in the audit page. Verify all settings/audit screens at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI in RTL; no unstyled controls.
- [ ] Commit `feat: settings and audit screens`.

### Task 14: Personal presentations page

**Files:** Create `src/Core/Services/Countdown.cs`, `src/ServerApp/Forms/PresentationsView.cs`, `tests/Core.Tests/CountdownTests.cs`

**Interfaces:**
- Produces: `CountdownState Countdown.Get(DateTime scheduledAt, DateTime serverNow, TimeSpan lead)` returning `(string Text, bool IsDue, bool IsOverdue, bool ShouldRemind)`.

- [x] Write failing tests: `31MinutesBefore_NoRemind`; `30MinutesBefore_Remind`; `AtTime_IsDue`; `OneSecondAfter_IsOverdue`; `TwoDaysBefore_TextShowsDays`. *(Verified in `tests/Core.Tests/CountdownTests.cs`)*
- [x] Run, expect FAIL. Implement. Run, expect PASS.
- [x] Build page on `FaxForm` with `UiCard`/`UiDataGrid`: one 1-second timer for visible rows, countdown text in colored `UiBadge`s (accent upcoming, warning within 30 minutes, danger overdue, success presented), overdue rows tinted danger with red text, themed "تم العرض" button, `UiTabs`/filter for presented items, one reminder before and one at the time per fax. Reflow cards/columns at Compact width and verify RTL + 100%/125%/150% DPI. *(Implemented in `PresentationsView.cs`; manual DPI/RTL check pending)*
- [ ] Commit `feat: presentations page`.

## Milestone 4: Documents

### Task 15: Template module

**Files:** Create `src/Core/Documents/TemplateFiller.cs`, `TemplateRepository.cs`, `templates/fax.docx`, `templates/presentation.docx`, `tests/Core.Tests/TemplateFillerTests.cs`

**Interfaces:**
- Produces: `void TemplateFiller.Fill(Stream docx, IReadOnlyDictionary<string,string> values, byte[] logo)`; `TemplateRepository.GetAsync(TemplateType type)`, `SaveAsync`, `ResetAsync`.
- Placeholders: `RegistryNo, Subject, Source, Branches, CreatedAt, ReceivedAt, Receiver, HeadEndorsement, DeputyEndorsement, Presenter, ScheduledAt, Notes, Logo`.

Merge runs per paragraph before replacing; process body, tables, headers, footers, and text boxes. Line breaks in values become Word breaks.

- [x] Write failing tests: `SplitRuns_AreReplaced`; `PlaceholderInHeaderAndTable_Replaced`; `EmptyValue_LeavesBlank`; `UnknownPlaceholder_IsRemoved`; `ArabicValue_KeepsRtlRunProperties`. *(Verified in `tests/Core.Tests/TemplateFillerTests.cs`, plus `MultilineValue_CreatesWordBreaks`)*
- [x] Run, expect FAIL. Implement. Run, expect PASS.
- [x] Add the Templates window on `FaxForm` using `UiCard`/`UiButton`: open in Word, replace, restore default; responsive and RTL, with confirmation via `UiConfirmDialog`. *(Implemented in `TemplatesForm.cs`, wired in `SettingsForm.cs`; `TemplateRepository` provides `BuildFallbackTemplate` when `templates/*.docx` is not overridden)*
- [ ] Commit `feat: templates`.

### Task 16: Print and export

**Files:** Create `src/Core/Documents/WordAutomation.cs`, `PdfTools.cs`, `PrintService.cs`; tests `tests/Core.Tests/PrintServiceTests.cs`

**Interfaces:**
- Produces: `interface IWordAutomation { Task ToPdfAsync(string docx, string pdf); }`; `PrintService.ExportAsync(IReadOnlyList<FaxDetails> faxes, TemplateType type, ExportFormat format, string target, IProgress<int> progress, CancellationToken ct)`; `PrintService.PrintAsync(...)` with the same inputs and a printer name.

Run Word on one STA thread, reuse one instance per job, and always close it. Build each full fax as PDF: filled template, then image pages and PDF pages. Word export appends attachments as images.

- [x] Write failing tests with a fake `IWordAutomation`: `FullFax_PageOrderIsTemplateThenAttachments`; `Bulk_ThreeFaxes_InSelectedOrder`; `Cancel_StopsAndDeletesTempFiles`; `WordThrows_TempFilesDeleted`. *(Verified in `tests/Core.Tests/PrintServiceTests.cs`)*
- [x] Run, expect FAIL. Implement. Run, expect PASS.
- [x] Wire **Print full fax, Print personal presentation, Export Word/PDF, Print selected**, with audit entries and the shared UI: choices in a `UiDialog`, progress in a themed cancellable `UiDialog` with `UiSpinner`/progress bar and Arabic status, results via `UiBanner`/`UiToast`. *(Implemented via `PrintProgressDialog`, `FaxDetailsForm`, `FaxListView`)*
- [ ] Verify on a real printer; no `WINWORD.EXE` remains afterward.
- [ ] Commit `feat: printing and export`.

## Milestone 5: Client, operations, release

### Task 17: Client app

**Files:** Create `src/ClientApp/Program.cs`, `Forms/LoginForm.cs`, `MainForm.cs`, `FaxDetailsForm.cs`, `DeliveryForm.cs`, `CredentialStore.cs`; test `tests/Core.Tests/ClientPermissionTests.cs`

**Interfaces:**
- Consumes: `BranchGateway`, Task 10a `FaxForm`/`FaxTheme`/`Ui*` controls, `PrintService`.
- Produces: `ClientActions.For(bool isOwnFax)` returning `(CanDownload, CanPrint, CanDeliver)`; `CredentialStore.Save/Load/Clear` using DPAPI `CurrentUser`; server IP in a local config file.

- [ ] Write failing tests: own fax gives `(true, true, true)`; other branch gives `(true, true, false)`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Build login (centered `UiCard` on brand gradient), list with "show other branches" checkbox and colored status badges, details, delivery, presentations page with read-only countdown, filters, and Refresh. No add, edit, archive, delete, or settings. Use the same `FaxTracker.Core.Ui` components/theme as the server; nav/actions collapse or wrap at Compact width.
- [ ] Show disconnects with a persistent `UiBanner` (danger when offline, warning while retrying, success when reconnected); keep the app responsive and keep the last loaded data visible until the next successful Refresh.
- [ ] Verify: stop the MariaDB service; the client shows a themed disconnected banner and does not crash; start it; the next Refresh works without restart. Verify every client screen at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI in RTL; no stock grey controls.
- [ ] Commit `feat: client app`.

### Task 18: Tray and notifications

**Files:** Create `src/ClientApp/Notifier.cs`, `tests/Core.Tests/NotifierTests.cs`

**Interfaces:**
- Consumes: `NewSinceAsync`.
- Produces: `Notifier.CheckAsync()` with a saved watermark per branch; interval 10 minutes.

- [ ] Write failing tests: `NewRows_NotifyOnceWithCount`; `SameRows_NoSecondNotify`; `Failure_KeepsWatermark`; `FirstRun_SetsWatermarkWithoutNotifying`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Add tray icon and a themed RTL `UiToast` popup (borderless topmost form styled by `FaxTheme`, anchored inside `Screen.WorkingArea` near the tray, auto-dismiss, click opens the fax, sound on show — no default grey balloon), check at startup, close-to-tray, start with Windows (`HKCU\...\Run`), single instance. Respect 100%/125%/150% DPI and RTL text.
- [ ] Commit `feat: notifications`.

### Task 19: Backup and restore

**Files:** Create `src/BackupTool/Program.cs`, `BackupPlanner.cs`, `src/ServerApp/Forms/Settings/BackupForm.cs`, `tests/Core.Tests/BackupPlannerTests.cs`

**Interfaces:**
- Produces: `BackupPlan BackupPlanner.Next(IReadOnlyList<BackupInfo> existing, DateTime now)` (`Full` or `Incremental`, folders to delete); CLI `BackupTool backup` and `BackupTool restore <date>`.

Full weekly, incremental daily, keep 4 weeks. Delete whole chains only, and only after a successful new full backup.

- [ ] Write failing tests: `NoBackups_IsFull`; `SixDaysAfterFull_Incremental`; `SevenDays_Full`; `FailedFull_DeletesNothing`; `Retention_NeverOrphansIncrementals`.
- [ ] Run, expect FAIL. Implement. Run, expect PASS.
- [ ] Add scheduled task, "backup now", restore with confirmation and elevation, warning when the drive is missing or the last run failed.
- [ ] Style `BackupForm` with `UiCard`/`UiStatCard`, chain/status `UiBadge`s, `UiBanner` warnings for missing drive or failed last run, and `UiConfirmDialog` for restore; responsive at 1024×768+ and RTL.
- [ ] Verify by restoring a full plus two incrementals onto a second PC and opening an attachment.
- [ ] Commit `feat: backup and restore`.

### Task 20: Installers

**Files:** Create `installer/server.iss`, `installer/client.iss`, `installer/my.ini`

- [ ] Server: check .NET 4.8, install MariaDB silently as a service, set `innodb_buffer_pool_size=512M` and `event_scheduler=ON`, ask for the admin password, run migrations, add the LAN firewall rule and backup task.
- [ ] Client: check .NET 4.8, ask for the server IP, test the connection.
- [ ] Upgrading keeps data and runs new migrations only.
- [ ] Bundle every runtime dependency, including ReaLTaiizor and `FaxTracker.Core.Ui` resources, for offline installation; no internet access at install or runtime.
- [ ] Verify on clean Windows 10 VMs without internet, including RTL layout, theme rendering, and cold start under 5 s. Commit `build: installers`.

### Task 21: Acceptance on target hardware

- [ ] Seed 30,000 faxes on the server.
- [ ] On a 4 GB HDD PC, measure cold start (under 5 s, with the real ReaLTaiizor/FaxTheme UI) and search (under 1 s); record the numbers.
- [ ] UI acceptance: every screen uses the shared `FaxTracker.Core.Ui` theme, is correct in RTL, and passes at 1024×768, 1366×768, and 1920×1080 at 100%/125%/150% DPI with no clipped Arabic text, no overlapping controls, and no unstyled stock controls; contrast/badge-color tests pass.
- [ ] Run two clients and the server together for a full working day scenario.
- [ ] Walk through every item in spec section 15 and tick it.
- [ ] Fix failures with a test first, then tag `v1.0.0`.
