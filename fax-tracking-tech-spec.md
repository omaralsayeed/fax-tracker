# Fax Tracking System — Technical Specification

Version 0.2

## 1. Purpose and scope

A desktop system for the follow-up office (مكتب المتابعة) to register scanned paper faxes, assign them to one or more branches (أفرع), and track who saw and received them. The server PC does not send anything: faxes are saved in the database, and each branch sees them when its client program reads it.

**Goals:** fast on weak machines, full tracking per branch, printable and exportable records from editable templates.

**Out of scope:** internet/remote access, direct scanner integration, sending over real fax lines.

## 2. Constraints

| Item | Value |
|---|---|
| Target machines | Windows 10, HDD, up to 4 GB RAM |
| Network | Single LAN in one building, server has a static IP |
| Microsoft Word | Installed on all machines |
| Volume | 20–100 faxes/day, 10–30 branches |
| UI | Arabic, right-to-left |

## 3. Architecture

```
[Client: branch] ──┐
[Client: branch] ──┼── LAN, TCP 3306, clients query ──> [Server PC: MariaDB]
[Client: branch] ──┘                                               ▲
                                                     [Server app writes]
```

- Two WinForms apps: **Server edition** (office) and **Client edition** (branches).
- Clients connect **directly** to MariaDB. There is no API layer.
- The server app does not need to be open for clients to work; the MariaDB Windows service does.

### Approaches considered

| Option | Trade-off | Decision |
|---|---|---|
| API service on the server | Safer, more work | Rejected |
| Direct DB connection | Simpler, security depends on DB permissions | **Chosen** |

### Stack

- C#, WinForms, .NET Framework 4.8 (built into Windows 10 1903 and later)
- MariaDB LTS, x64
- MySqlConnector + Dapper
- DocumentFormat.OpenXml (fill templates), Word automation with late binding (print, PDF)
- Windows.Data.Pdf (PDF preview and page rendering), PDFsharp (PDF merging)
- Solution layout: `Core` (models, data access, documents), `ServerApp`, `ClientApp`

## 4. Accounts and security

- **Office:** one `admin` account.
- **Branches:** one account per branch, created and reset from the Branches window. Each is a MariaDB user.
- The client detects its branch from the logged-in DB user. It is never chosen in the UI.
- Branch users get `EXECUTE` on stored procedures only, with no table access. Procedures use `SQL SECURITY DEFINER` and identify the caller with `USER()`.
- No shared DB password is stored on clients. Remembered logins are encrypted with Windows DPAPI.
- Firewall allows port 3306 from the LAN only.

## 5. Data model

| Table | Main columns |
|---|---|
| `branches` | id, name, db_username, is_active |
| `soldiers` | id, branch_id, name, mobile, discharge_date, is_discharged |
| `sources` (جهات الوارد) | id, name |
| `faxes` | id, registry_no (unique), subject, source_id (nullable), source_name, head_endorsement, deputy_endorsement, has_presentation, created_at, is_archived, deleted_at |
| `fax_recipients` | fax_id, branch_id, received_at, receiver_soldier_id, receiver_name, assigned_at |
| `fax_views` | fax_id, branch_id, first_seen_at, last_seen_at |
| `presentations` | fax_id, presenter, scheduled_at, notes, presented_at |
| `attachments` | id, fax_id, file_name, type, size |
| `attachment_chunks` | attachment_id, seq, data (1 MB per chunk) |
| `daily_counters` | day, last_no |
| `templates` | type, file, updated_at |
| `settings` | key, value (logo, reminder time, schema version) |
| `audit_log` | id, at, actor, machine_name, action, entity, entity_id, details (JSON) |

Indexes: `faxes(created_at)`, `faxes(source_id)`, `fax_recipients(branch_id, fax_id)`, `presentations(presented_at, scheduled_at)`.

## 6. Business rules

### 6.1 Registry number (رقم القيد)
- Format `YYYY-MM-DD-N`, for example `2026-12-24-1`.
- Generated automatically; `N` restarts at 1 every day, using the server's date.
- Generated inside the insert transaction so two saves cannot get the same number:

```sql
INSERT INTO daily_counters (day, last_no)
VALUES (CURDATE(), LAST_INSERT_ID(1))
ON DUPLICATE KEY UPDATE last_no = LAST_INSERT_ID(last_no + 1);
```

### 6.2 Delivery (تسليم)
- Tracked **per branch**. A fax for 3 branches shows, for example, "delivered 2 of 3".
- Receiver (المستلم) and date/time (تاريخ ووقت استلام الفرع) can be entered optionally in the add form, or set by the Deliver button.
- Deliver: choose a soldier from a list of that branch's active soldiers. Time is filled automatically and is editable.
- Both the office and the branch itself can record delivery.
- The soldier's name is copied into `receiver_name` so history survives discharge.

### 6.3 Seen tracking
- Recorded when a branch **opens the details page**, storing first and last time.
- Also recorded when a branch opens another branch's fax.

### 6.4 Editing
- Edits are silent for branches: no notification, seen status is kept. The audit log still records them.
- A newly added recipient branch is notified as for a new fax.

### 6.5 Archive (أرشفة)
- Moves the fax to the office Archive page. It can be restored.
- Branches still see it.

### 6.6 Delete (حذف)
- Soft delete to a trash page (سلة المحذوفات) with restore.
- Deleted faxes are hidden from branches. Registry numbers are never reused.
- Permanent delete is manual, from the trash, with confirmation.

### 6.7 Branches
- Disabling hides the branch from selection and locks its account. Its faxes remain.
- Permanent delete is allowed only for a branch with no faxes.

### 6.8 Sources
- Add, rename, delete. A source can be used by any number of faxes and is never disabled.
- Deleting a source removes it from the list; old faxes keep its name. Renaming updates the name on linked faxes.

### 6.9 Audit log
- **Logged:** logins; fax add, edit, archive, restore, delete, permanent delete; attachment add, remove, download; print and export; delivery recorded or changed; first view by a branch; presentation marked done; changes to branches, soldiers, sources, accounts, logo and templates; backup and restore; automatic discharge (actor `system`).
- Each entry stores time (server), actor, PC name, action, record, and old/new values for edits.
- Entries are written in the same transaction as the change they describe.
- Append-only: the apps cannot edit or delete entries, and they are kept permanently.
- Visible to the office only.

### 6.10 Soldiers
- Fields: name, mobile number, discharge date (تاريخ التسريح).
- On the discharge date the soldier is removed automatically from all lists and the mobile number is erased. The name stays on past deliveries.
- Runs as a daily MariaDB event and again when the server app starts.

## 7. Server edition screens

### 7.1 Faxes list (main)
- Columns: registry number, subject, source, branches, delivery status, seen status, personal presentation, date added.
- Row actions: **View, Archive, Deliver**.
- Top bar: Add fax, Settings.
- Pages: Faxes, Personal presentations, Archive, Trash, Audit log.
- Delete is available as a bulk action (select one or more). Print is in the details page and bulk actions.

### 7.2 Add / edit fax
| Field | Notes |
|---|---|
| موضوع الفاكس | Required |
| الأفرع المعنية | One or more, required |
| جهة الوارد | From the sources list, required |
| رقم القيد | Automatic, read-only |
| تاريخ ووقت استلام الفرع | Optional, per branch |
| المستلم من الفرع | Optional, per branch |
| تأشيرة رئيس الشعبة | Text, optional |
| تأشيرة نائب رئيس الشعبة | Text, optional |
| المرفقات | Images and PDF, multiple files |
| له عرض شخصي؟ | If yes, shows the fields below |
| القائم بالعرض | Free text |
| تاريخ ووقت العرض | Required if presentation |
| ملاحظات | Multiline |

Saving makes the fax visible to the selected branches.

### 7.3 Fax details
- All data, per-branch delivery and seen log.
- Buttons: **Edit, Print full fax, Print personal presentation, Export Word/PDF**.
- Attachments: preview or download each one, or download all.

### 7.4 Bulk actions
| Action | Behavior |
|---|---|
| Archive selected | All selected |
| Delete selected | All selected, with confirmation |
| Deliver selected | Pick branch and soldier. Only selected faxes addressed to that branch are marked, for that branch only. Skipped faxes are listed |
| Print selected | Full report per fax, one after another |

### 7.5 Personal presentations page
- Same layout as the faxes list, only faxes with a presentation.
- Live countdown to the presentation time, based on server time.
- Reminder before the time (default 30 minutes, configurable) and at the time.
- Overdue rows are red and stay until marked **"تم العرض"**.
- Presented items leave the pending view and can be shown with a filter.

### 7.6 Audit log page
- Read-only list, newest first, paged.
- Filters: date range, actor, action, registry number.

### 7.7 Search and filters
- Search by subject and registry number.
- Date range (from – to).
- **Multi-select checkboxes** for branches, sources, and status (delivered / not, seen / not, has presentation).
- Values within one filter are OR; different filters are AND.

## 8. Settings (server only)

The Settings button opens a window of buttons; each opens its own window.

1. **Branches:** add, delete, disable; manage each branch's soldiers and account.
2. **Sources (جهات الوارد):** manage the list.
3. **Logo:** upload the image shown in both apps and available to templates.
4. **Templates:** open, replace, restore default.
5. **Backup:** back up now, restore, choose the external drive.

## 9. Client edition

- Login with the branch username and password.
- Shows the branch's own faxes by default.
- Checkbox to show other branches' faxes.
- Has its own Personal presentations page; data is read-only, with the countdown.
- Same search and filters as the office.
- No add, edit, archive, delete, or settings.

| Ability | Own faxes | Other branches' faxes |
|---|---|---|
| View details, preview attachments | Yes | Yes |
| Download attachments | Yes | Yes |
| Print and export | Yes | Yes |
| Record soldier delivery | Yes | No |

**Notifications:** the app starts with Windows, stays in the tray, and checks for new faxes every 10 minutes, and also at startup. A Refresh button checks immediately. New faxes show a popup with sound.

## 10. Documents and printing

- Templates are `.docx` files with placeholders such as `{{RegistryNo}}`, `{{Subject}}`, `{{Source}}`, `{{Branches}}`, `{{ReceivedAt}}`, `{{Receiver}}`, `{{CreatedAt}}`, `{{HeadEndorsement}}`, `{{DeputyEndorsement}}`, `{{Logo}}`.
- Two templates: full fax and personal presentation (`{{Presenter}}`, `{{ScheduledAt}}`, `{{Notes}}`).
- Default templates ship with the program. The active copies are stored in the database so every PC prints the same layout.
- A **document module** in `Core` fills placeholders, including ones Word has split across several text runs.
- **Print full fax:** filled template followed by all attachments.
- **Print personal presentation:** presentation template.
- **Export:** Word or PDF. Attachment images and PDF pages are appended as pages.
- Bulk print processes one fax at a time, with progress and cancel.

## 11. Attachments

- Stored in the database in chunks, loaded only on preview, download, or print.
- Large images are resized to about 200 DPI and compressed before upload. PDFs are stored unchanged.
- Maximum 25 MB per file.

## 12. Performance rules

- Lists load 50 rows per page and never read attachment data.
- All database and file work is async, so the UI does not freeze.
- Only the visible page's countdowns refresh, once per second.
- MariaDB `innodb_buffer_pool_size` about 512 MB on a 4 GB server.
- Targets: cold start under 5 s, list or search under 1 s on the weakest PC.

## 13. Backup

- Automatic daily backup to an external drive, plus manual backup and restore.
- Use `mariabackup`: weekly full, daily incremental, keep 4 weeks.
- Warn the admin if the drive is missing or the last backup failed.
- Growth estimate at an assumed 1 MB per fax and 300 working days: about 6–30 GB per year.

## 14. Errors and deployment

- If the server is unreachable, the client shows a clear status and reconnects automatically. No offline mode.
- Two installers: server (MariaDB, schema, app) and client (app, server IP setting).
- Apps check the schema version at startup and refuse to run when incompatible.
- Errors are logged to a local file.

## 15. Acceptance checklist

- [ ] Two editions, clients connected to the server's static IP
- [ ] Register a fax with all fields (including both endorsements) and attachments, assign to one or many branches
- [ ] Personal presentation fields, page, countdown
- [ ] Row actions: view, archive, deliver
- [ ] Details: edit, print fax, print presentation, preview, download one or all
- [ ] Bulk: archive, delete, deliver (same branch only), print
- [ ] Settings: branches, disable, soldiers, auto-discharge, sources, logo
- [ ] Editable templates filled by the document module (Word/PDF)
- [ ] Branch login, own faxes, checkbox for others (view, download, print), seen log
- [ ] Audit log
- [ ] Search and multi-select filters, notifications, trash, backup
