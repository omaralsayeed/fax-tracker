using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class BranchesForm : FaxForm
    {
        private enum RowAction
        {
            None = -1,
            Edit = 0,
            Soldiers = 1,
            ToggleActive = 2,
            Delete = 3
        }

        private sealed class ActionDef
        {
            public ActionDef(RowAction action, string text, string glyph, int minWidth)
            {
                Action = action;
                Text = text;
                Glyph = glyph;
                MinWidth = minWidth;
            }

            public RowAction Action { get; }
            public string Text { get; }
            public string Glyph { get; }
            public int MinWidth { get; }
            public int MeasuredWidth { get; set; }
        }

        private static readonly ActionDef[] ActionDefs =
        {
            new ActionDef(RowAction.Edit, "تعديل", UiIcons.UserPen, 76),
            new ActionDef(RowAction.Soldiers, "إضافة جنود", UiIcons.UserPlus, 112),
            new ActionDef(RowAction.ToggleActive, "تفعيل", UiIcons.PowerOff, 88),
            new ActionDef(RowAction.Delete, "حذف الفرع", UiIcons.TrashCan, 102)
        };

        private const int ActionGap = 6;
        private const int ActionPadX = 10;
        private const int ActionButtonHeight = 32;

        private readonly ServerServices _services;
        private readonly UiDataGrid _grid;
        private readonly DataGridViewTextBoxColumn _actionsCol;
        private readonly UiInput _nameInput;
        private readonly UiInput _passInput;
        private readonly UiBanner _banner;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly Dictionary<int, int> _soldierCounts = new Dictionary<int, int>();

        private int _hoverRow = -1;
        private RowAction _hoverAction = RowAction.None;

        public BranchesForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "إدارة الأفرع والحسابات";
            ApplyDialogBounds(null, 1120, 680);

            var header = new UiSectionHeader
            {
                Title = "الأفرع والحسابات",
                Subtitle = "إنشاء الأفرع وإدارة حساباتها وتفعيلها أو تعطيلها وتعديل الاسم وكلمة المرور"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            _nameInput = new UiInput { AccessibleName = "اسم الفرع" };
            _passInput = new UiInput { UseSystemPasswordChar = true, AccessibleName = "كلمة المرور" };

            var addBtn = MakeButton("إضافة فرع", UiButtonVariant.Primary, 134, new Padding(0, 22, 0, 0));
            addBtn.Click += async (_, _) => await AddAsync();

            var addFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent,
                Padding = new Padding(0)
            };
            addFlow.Controls.Add(MakeField("اسم الفرع *", _nameInput, 280));
            addFlow.Controls.Add(MakeField("كلمة المرور *", _passInput, 250));
            addFlow.Controls.Add(addBtn);

            var autoUserHint = new Label
            {
                AutoSize = false,
                Height = 26,
                Dock = DockStyle.Top,
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "يدخل الفرع إلى البرنامج باسم الفرع نفسه وكلمة المرور، ويُنشأ له اسم مستخدم تقني تلقائياً يظهر في الجدول.",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Padding = new Padding(0, 6, 0, 0)
            };

            var addCard = new UiCard
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
                Padding = new Padding(16, 12, 16, 12)
            };
            addCard.Controls.Add(autoUserHint);
            addCard.Controls.Add(addFlow);

            var gridCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, FaxTheme.Space3, 0, 0),
                Padding = new Padding(12, 10, 12, 10)
            };
            _grid = new UiDataGrid();
            _grid.RowTemplate.Height = 50;
            _grid.Columns.Add(CreateFillColumn("Name", "اسم الفرع", 36, 160));
            _grid.Columns.Add(CreateFillColumn("DbUser", "اسم المستخدم", 30, 150));
            var statusCol = CreateFillColumn("Status", "الحالة", 16, 86);
            statusCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            _grid.Columns.Add(statusCol);

            var soldiersCountCol = new DataGridViewTextBoxColumn
            {
                Name = "SoldiersCount",
                HeaderText = "عدد المجندين",
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                Resizable = DataGridViewTriState.False,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 128,
                MinimumWidth = 128
            };
            soldiersCountCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            soldiersCountCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(soldiersCountCol);

            var actionsWidth = MeasureActionsColumnWidth();
            _actionsCol = new DataGridViewTextBoxColumn
            {
                Name = "Actions",
                HeaderText = "الإجراءات",
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = actionsWidth,
                MinimumWidth = actionsWidth
            };
            _actionsCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(_actionsCol);

            _grid.CellPainting += Grid_CellPainting;
            _grid.CellMouseMove += Grid_CellMouseMove;
            _grid.CellMouseLeave += Grid_CellMouseLeave;
            _grid.CellMouseClick += Grid_CellMouseClick;
            _grid.CellDoubleClick += async (_, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < _branches.Count && e.ColumnIndex != _actionsCol.Index)
                    await EditAsync(_branches[e.RowIndex]);
            };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(addCard);
            Controls.Add(_banner);
            Controls.Add(header);

            Shown += async (_, _) => await LoadAsync();
        }

        private static int MeasureActionsColumnWidth()
        {
            var font = FaxTheme.SmallBold;
            var total = ActionPadX * 2;
            for (var i = 0; i < ActionDefs.Length; i++)
            {
                var def = ActionDefs[i];
                var textW = TextRenderer.MeasureText(def.Text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft).Width;
                if (def.Action == RowAction.ToggleActive)
                {
                    var altW = TextRenderer.MeasureText("تعطيل", font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft).Width;
                    textW = Math.Max(textW, altW);
                }
                // icon (14) + gap (5) + side padding (18)
                def.MeasuredWidth = Math.Max(def.MinWidth, textW + 37);
                total += def.MeasuredWidth;
                if (i < ActionDefs.Length - 1)
                    total += ActionGap;
            }
            return total;
        }

        private static Rectangle[] ComputeButtonRects(Rectangle cellBounds)
        {
            var rects = new Rectangle[ActionDefs.Length];
            var totalButtonsW = 0;
            for (var i = 0; i < ActionDefs.Length; i++)
            {
                totalButtonsW += ActionDefs[i].MeasuredWidth;
                if (i < ActionDefs.Length - 1)
                    totalButtonsW += ActionGap;
            }

            // Center horizontally inside the Actions cell, laid out right-to-left (RTL order)
            var right = cellBounds.Right - Math.Max(ActionPadX, (cellBounds.Width - totalButtonsW) / 2);
            var y = cellBounds.Top + (cellBounds.Height - ActionButtonHeight) / 2;

            for (var i = 0; i < ActionDefs.Length; i++)
            {
                var w = ActionDefs[i].MeasuredWidth;
                rects[i] = new Rectangle(right - w, y, w, ActionButtonHeight);
                right -= w + ActionGap;
            }

            return rects;
        }

        private static bool IsActionEnabled(Branch branch, RowAction action) =>
            branch != null && action != RowAction.None;

        private static UiButton MakeButton(string text, UiButtonVariant variant, int minWidth, Padding margin)
        {
            var btn = new UiButton
            {
                Text = text,
                Variant = variant,
                Height = FaxTheme.ControlHeight,
                Margin = margin
            };
            btn.FitWidth(minWidth, 30);
            return btn;
        }

        private static UiField MakeField(string label, Control control, int width)
        {
            return new UiField(label, control)
            {
                Width = width,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
        }

        private static DataGridViewTextBoxColumn CreateFillColumn(string name, string header, float weight, int minWidth)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = weight,
                MinimumWidth = minWidth
            };
        }

        private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= _branches.Count)
                return;

            var colName = _grid.Columns[e.ColumnIndex].Name;
            if (colName != "Status" && colName != "Actions")
                return;

            var selected = _grid.Rows[e.RowIndex].Selected;
            var branch = _branches[e.RowIndex];
            UiGridPaint.PaintRowBackground(_grid, e.Graphics, e.CellBounds, selected, e.RowIndex % 2 == 1);

            if (colName == "Status")
            {
                UiGridPaint.PaintPill(
                    e.Graphics,
                    e.CellBounds,
                    branch.IsActive ? "نشط" : "معطل",
                    branch.IsActive ? SemanticStatus.Delivered : SemanticStatus.Overdue,
                    font: null,
                    alignStart: true);
            }
            else
            {
                var rects = ComputeButtonRects(e.CellBounds);
                for (var i = 0; i < ActionDefs.Length; i++)
                {
                    var def = ActionDefs[i];
                    var enabled = IsActionEnabled(branch, def.Action);
                    var hovered = enabled && _hoverRow == e.RowIndex && _hoverAction == def.Action;
                    PaintInlineActionButton(e.Graphics, rects[i], def, branch, enabled, hovered);
                }
            }

            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
        }

        private static void PaintInlineActionButton(
            Graphics g,
            Rectangle rect,
            ActionDef def,
            Branch branch,
            bool enabled,
            bool hovered)
        {
            var text = def.Text;
            var glyph = def.Glyph;
            if (def.Action == RowAction.ToggleActive)
            {
                text = branch.IsActive ? "تعطيل" : "تفعيل";
                glyph = branch.IsActive ? UiIcons.PowerOff : UiIcons.CircleCheck;
            }

            Color back, fore, border;
            if (!enabled)
            {
                back = FaxTheme.SurfaceMuted;
                fore = FaxTheme.BorderStrong;
                border = FaxTheme.Border;
            }
            else
            {
                switch (def.Action)
                {
                    case RowAction.Soldiers:
                        back = hovered ? FaxTheme.PrimaryHover : FaxTheme.Secondary;
                        fore = Color.White;
                        border = back;
                        break;
                    case RowAction.ToggleActive:
                        if (branch.IsActive)
                        {
                            back = hovered ? FaxTheme.Danger : FaxTheme.DangerSoft;
                            fore = hovered ? Color.White : FaxTheme.DangerText;
                            border = hovered ? FaxTheme.Danger : FaxTheme.DangerBorder;
                        }
                        else
                        {
                            back = hovered ? FaxTheme.Success : FaxTheme.SuccessSoft;
                            fore = hovered ? Color.White : FaxTheme.SuccessText;
                            border = hovered ? FaxTheme.Success : FaxTheme.SuccessBorder;
                        }
                        break;
                    case RowAction.Delete:
                        back = hovered ? FaxTheme.Danger : FaxTheme.Surface;
                        fore = hovered ? Color.White : FaxTheme.DangerText;
                        border = hovered ? FaxTheme.Danger : FaxTheme.DangerBorder;
                        break;
                    default: // Edit
                        back = hovered ? FaxTheme.PrimarySoft : FaxTheme.Surface;
                        fore = hovered ? FaxTheme.Primary : FaxTheme.Foreground;
                        border = hovered ? FaxTheme.Primary : FaxTheme.BorderStrong;
                        break;
                }
            }

            var prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FaxTheme.CreateRoundedRect(rect, 7))
            {
                using var fill = new SolidBrush(back);
                g.FillPath(fill, path);
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = prevSmooth;

            var font = FaxTheme.SmallBold;
            const int iconBox = 14;
            const int gap = 5;
            var textW = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft).Width;
            var contentW = iconBox + gap + textW;
            var startRight = rect.Right - Math.Max(6, (rect.Width - contentW) / 2);

            var iconRect = new Rectangle(startRight - iconBox, rect.Top, iconBox, rect.Height);
            UiIcons.DrawGlyph(g, glyph, 9f, iconRect, fore);

            var textRect = new Rectangle(rect.Left + 4, rect.Top, Math.Max(1, iconRect.Left - gap - (rect.Left + 4)), rect.Height);
            TextRenderer.DrawText(
                g,
                text,
                font,
                textRect,
                fore,
                TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private RowAction HitTestAction(int rowIndex, Point mouseInCell, Rectangle cellBounds)
        {
            if (rowIndex < 0 || rowIndex >= _branches.Count)
                return RowAction.None;

            var pt = new Point(cellBounds.Left + mouseInCell.X, cellBounds.Top + mouseInCell.Y);
            var rects = ComputeButtonRects(cellBounds);
            for (var i = 0; i < rects.Length; i++)
            {
                if (rects[i].Contains(pt))
                    return ActionDefs[i].Action;
            }
            return RowAction.None;
        }

        private void Grid_CellMouseMove(object? sender, DataGridViewCellMouseEventArgs e)
        {
            var nextRow = -1;
            var nextAction = RowAction.None;

            if (e.RowIndex >= 0 && e.RowIndex < _branches.Count && e.ColumnIndex == _actionsCol.Index)
            {
                var cellBounds = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
                var hit = HitTestAction(e.RowIndex, e.Location, cellBounds);
                if (hit != RowAction.None && IsActionEnabled(_branches[e.RowIndex], hit))
                {
                    nextRow = e.RowIndex;
                    nextAction = hit;
                }
            }

            if (nextRow != _hoverRow || nextAction != _hoverAction)
            {
                var oldRow = _hoverRow;
                _hoverRow = nextRow;
                _hoverAction = nextAction;
                _grid.Cursor = nextAction != RowAction.None ? Cursors.Hand : Cursors.Default;
                if (oldRow >= 0 && oldRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, oldRow);
                if (nextRow >= 0 && nextRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, nextRow);
            }
        }

        private void Grid_CellMouseLeave(object? sender, DataGridViewCellEventArgs e)
        {
            if (_hoverRow >= 0)
            {
                var oldRow = _hoverRow;
                _hoverRow = -1;
                _hoverAction = RowAction.None;
                _grid.Cursor = Cursors.Default;
                if (oldRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, oldRow);
            }
        }

        private async void Grid_CellMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.RowIndex < 0 || e.RowIndex >= _branches.Count || e.ColumnIndex != _actionsCol.Index)
                return;

            var cellBounds = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
            var action = HitTestAction(e.RowIndex, e.Location, cellBounds);
            if (action == RowAction.None)
                return;

            var branch = _branches[e.RowIndex];
            if (!IsActionEnabled(branch, action))
                return;

            switch (action)
            {
                case RowAction.Edit:
                    await EditAsync(branch);
                    break;
                case RowAction.Soldiers:
                    await OpenSoldiersAsync(branch);
                    break;
                case RowAction.ToggleActive:
                    if (branch.IsActive)
                        await DeactivateWithConfirmAsync(branch);
                    else
                        await SetActiveAsync(branch, true);
                    break;
                case RowAction.Delete:
                    await DeleteAsync(branch);
                    break;
            }
        }

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Branches.ListAsync(includeInactive: true, ct);
                var counts = await _services.Soldiers.GetActiveCountsAsync(ct);
                _branches.Clear();
                _branches.AddRange(list);
                _soldierCounts.Clear();
                foreach (var kv in counts)
                    _soldierCounts[kv.Key] = kv.Value;
                _hoverRow = -1;
                _hoverAction = RowAction.None;
                _grid.Rows.Clear();
                foreach (var b in _branches)
                {
                    var count = _soldierCounts.TryGetValue(b.Id, out var c) ? c : 0;
                    _grid.Rows.Add(b.Name, b.DbUsername, b.IsActive ? "نشط" : "معطل", count.ToString(), string.Empty);
                }
            });
        }

        private async Task AddAsync()
        {
            _banner.Clear();
            var branchName = _nameInput.Text.Trim();
            var autoUsername = GenerateAutoUsername(branchName);
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.AddAsync(branchName, autoUsername, _passInput.Text, ct);
                _nameInput.Text = string.Empty;
                _passInput.Text = string.Empty;
                await LoadAsync();
                UiToast.ShowToast(this, $"تم إنشاء الفرع — يدخل الفرع باسم «{branchName}» وكلمة المرور.");
            });
        }

        private string GenerateAutoUsername(string branchName)
        {
            var baseName = TransliterateToAscii(branchName);
            if (baseName.Length < 3)
                baseName = "branch";

            // Avoid reserved names by prefixing br_
            if (baseName == "admin" || baseName == "root" || baseName == "mysql" ||
                baseName == "mariadb" || baseName == "system" || baseName == "public" || baseName == "fax_branch")
            {
                baseName = "br_" + baseName;
            }

            for (var attempt = 1; ; attempt++)
            {
                var suffix = attempt == 1 ? string.Empty : "_" + attempt.ToString();
                var candidate = TruncateUsername(baseName, 32 - suffix.Length) + suffix;
                if (candidate.Length < 3)
                    candidate = "branch" + suffix;

                if (!IsUsernameTaken(candidate))
                    return candidate;
            }
        }

        private bool IsUsernameTaken(string candidate)
        {
            foreach (var b in _branches)
            {
                if (string.Equals(b.DbUsername, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string TruncateUsername(string value, int maxLength)
        {
            var s = value.Length > maxLength ? value.Substring(0, maxLength) : value;
            return s.TrimEnd('_');
        }

        private static string TransliterateToAscii(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var sb = new StringBuilder();
            var prevUnderscore = true; // trims leading separators
            foreach (var raw in text.Trim().ToLowerInvariant())
            {
                char c = raw;
                // Arabic tashkeel / tatweel -> skip
                if (c == '\u0640' || (c >= '\u064B' && c <= '\u065F') || c == '\u0670')
                    continue;

                string mapped;
                switch (c)
                {
                    case 'ا': case 'أ': case 'إ': case 'آ': case 'ٱ': mapped = "a"; break;
                    case 'ء': mapped = ""; break;
                    case 'ؤ': case 'و': mapped = "w"; break;
                    case 'ئ': case 'ي': case 'ى': mapped = "y"; break;
                    case 'ب': mapped = "b"; break;
                    case 'ت': mapped = "t"; break;
                    case 'ث': mapped = "th"; break;
                    case 'ج': mapped = "j"; break;
                    case 'ح': mapped = "h"; break;
                    case 'خ': mapped = "kh"; break;
                    case 'د': mapped = "d"; break;
                    case 'ذ': mapped = "th"; break;
                    case 'ر': mapped = "r"; break;
                    case 'ز': mapped = "z"; break;
                    case 'س': mapped = "s"; break;
                    case 'ش': mapped = "sh"; break;
                    case 'ص': mapped = "s"; break;
                    case 'ض': mapped = "d"; break;
                    case 'ط': mapped = "t"; break;
                    case 'ظ': mapped = "z"; break;
                    case 'ع': mapped = "a"; break;
                    case 'غ': mapped = "gh"; break;
                    case 'ف': mapped = "f"; break;
                    case 'ق': mapped = "q"; break;
                    case 'ك': case 'ک': mapped = "k"; break;
                    case 'ل': mapped = "l"; break;
                    case 'م': mapped = "m"; break;
                    case 'ن': mapped = "n"; break;
                    case 'ه': case 'ة': case 'ھ': mapped = "h"; break;
                    default:
                        if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9')
                        {
                            mapped = c.ToString();
                            break;
                        }
                        mapped = "_";
                        break;
                }

                if (mapped.Length == 0)
                    continue;

                if (mapped == "_")
                {
                    if (prevUnderscore)
                        continue;
                    sb.Append('_');
                    prevUnderscore = true;
                }
                else
                {
                    sb.Append(mapped);
                    prevUnderscore = false;
                }
            }

            return sb.ToString().Trim('_');
        }

        private async Task EditAsync(Branch branch)
        {
            using var dlg = new EditBranchDialog(branch);
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.UpdateAsync(
                    branch.Id,
                    dlg.BranchName,
                    string.IsNullOrEmpty(dlg.NewPassword) ? null : dlg.NewPassword,
                    ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم حفظ تعديلات الفرع بنجاح.");
            });
        }

        private async Task SetActiveAsync(Branch branch, bool active)
        {
            if (branch.IsActive == active) return;

            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.SetActiveAsync(branch.Id, active, ct);
                await LoadAsync();
                UiToast.ShowToast(this, active ? "تم تفعيل الفرع." : "تم تعطيل الفرع.");
            });
        }

        private async Task DeactivateWithConfirmAsync(Branch branch)
        {
            if (!branch.IsActive) return;

            var confirmed = UiConfirmDialog.Show(
                this,
                "تأكيد تعطيل الفرع",
                $"هل تريد تعطيل فرع '{branch.Name}' ومنعه من تسجيل الدخول؟",
                "تأكيد التعطيل",
                "إلغاء",
                danger: true);
            if (!confirmed)
                return;

            await SetActiveAsync(branch, false);
        }

        private async Task OpenSoldiersAsync(Branch branch)
        {
            using var dlg = new SoldiersForm(_services, branch);
            dlg.ShowDialog(this);
            await LoadAsync();
        }

        private async Task DeleteAsync(Branch branch)
        {
            if (!UiConfirmDialog.Show(this, "تأكيد حذف الفرع", $"هل تريد حذف فرع '{branch.Name}' نهائياً؟", danger: true))
                return;

            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.DeleteAsync(branch.Id, ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم حذف الفرع.");
            });
        }

        private sealed class EditBranchDialog : FaxForm
        {
            private readonly UiInput _nameInput;
            private readonly UiInput _passwordInput;
            private readonly UiBanner _banner;

            public EditBranchDialog(Branch branch)
            {
                Text = $"تعديل الفرع — {branch.Name}";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                ApplyDialogBounds(null, 480, 355);

                var card = new UiCard
                {
                    Dock = DockStyle.Fill,
                    Padding = new Padding(18, 16, 18, 14)
                };

                _banner = new UiBanner { Dock = DockStyle.Top };

                _nameInput = new UiInput
                {
                    Text = branch.Name,
                    AccessibleName = "اسم الفرع"
                };
                _passwordInput = new UiInput
                {
                    UseSystemPasswordChar = true,
                    AccessibleName = "كلمة المرور الجديدة"
                };

                var nameField = new UiField("اسم الفرع *", _nameInput) { Dock = DockStyle.Top };
                var passField = new UiField("كلمة المرور الجديدة (اختياري)", _passwordInput) { Dock = DockStyle.Top };

                var hint = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 28,
                    Font = FaxTheme.Caption,
                    ForeColor = FaxTheme.MutedForeground,
                    Text = "اترك كلمة المرور فارغة للإبقاء على كلمة المرور الحالية.",
                    TextAlign = ContentAlignment.MiddleLeft
                };

                var footer = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    Height = 48,
                    FlowDirection = FlowDirection.RightToLeft,
                    BackColor = Color.Transparent,
                    Padding = new Padding(0, 6, 0, 0)
                };

                var saveBtn = new UiButton
                {
                    Text = "حفظ التعديلات",
                    Variant = UiButtonVariant.Primary,
                    Margin = new Padding(0, 0, FaxTheme.Space2, 0)
                };
                saveBtn.FitWidth(134, 28);
                saveBtn.Click += (_, _) =>
                {
                    if (string.IsNullOrWhiteSpace(_nameInput.Text))
                    {
                        _banner.ShowMessage(UiBannerKind.Warning, "يرجى إدخال اسم الفرع.");
                        _nameInput.FocusInput();
                        return;
                    }
                    DialogResult = DialogResult.OK;
                    Close();
                };

                var cancelBtn = new UiButton
                {
                    Text = "إلغاء",
                    Variant = UiButtonVariant.Outline,
                    DialogResult = DialogResult.Cancel,
                    Margin = new Padding(0, 0, FaxTheme.Space2, 0)
                };
                cancelBtn.FitWidth(100, 28);

                footer.Controls.Add(saveBtn);
                footer.Controls.Add(cancelBtn);
                AcceptButton = saveBtn;
                CancelButton = cancelBtn;

                card.Controls.Add(hint);
                card.Controls.Add(passField);
                card.Controls.Add(nameField);
                card.Controls.Add(_banner);
                card.Controls.Add(footer);
                Controls.Add(card);
            }

            public string BranchName => _nameInput.Text.Trim();
            public string NewPassword => _passwordInput.Text;
        }
    }
}
