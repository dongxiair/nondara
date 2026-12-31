using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private DateTime ledgerMonth = LedgerMonthStart(DateTime.Today);
        private int ledgerFilter;
        private string ledgerQuery = "", ledgerCategory = "";
        private bool? LedgerDirection { get { return ledgerFilter == 0 ? (bool?)null : ledgerFilter == 2; } }

        private static DateTime LedgerMonthStart(DateTime day)
        {
            return new DateTime(day.Year, day.Month, 1);
        }

        private void ShowLedgerMonth(DateTime day)
        {
            ledgerMonth = LedgerMonthStart(day);
            ledgerFilter = 0;
            ledgerQuery = ledgerCategory = "";
            Render();
        }

        private void RenderLedger(int width)
        {
            paintedToday = DateTime.Today;
            var month = new LedgerMonth(store.Data.Ledger, ledgerMonth);
            Heading("记账", null, width);
            var back = DateArrow(Glyph.Back, "上个月", () => ShowLedgerMonth(ledgerMonth.AddMonths(-1)));
            var next = DateArrow(Glyph.Next, "下个月", () => ShowLedgerMonth(ledgerMonth.AddMonths(1)));
            back.Enabled = ledgerMonth > DateTime.MinValue;
            next.Enabled = ledgerMonth < LedgerMonthStart(DateTime.MaxValue);
            var monthButton = new ActionButton(ledgerMonth.ToString("yyyy 年 M 月", Chinese), ButtonStyle.Quiet, Glyph.Down);
            monthButton.AccessibleName = "选择月份";
            monthButton.Click += delegate { PickLedgerMonth(); };
            var today = Ui.Button("本月", () => ShowLedgerMonth(DateTime.Today));
            today.SetPicked(ledgerMonth == LedgerMonthStart(paintedToday), false);
            var add = Ui.Button("记一笔", () => EditLedgerEntry(null), true);
            add.Symbol = Glyph.Add;
            Ui.Place(main, back, 180, 26, 36, 38);
            Ui.Place(main, monthButton, 216, 26, 150, 38);
            Ui.Place(main, next, 366, 26, 36, 38);
            Ui.Place(main, today, 414, 26, 72, 38);
            Ui.Place(main, add, width - 94, 24, 126, 43);
            Ui.Place(main, new LedgerTotals(month), 32, 81, width, 92);

            var body = Ui.Panel(Ui.Back);
            Ui.Place(main, body, 32, 246, width, Ui.Units(main.Height) - 284);
            var category = Ui.Select(new[] { "全部分类" }, 0);
            category.AccessibleName = "账目分类筛选";
            category.DropDownWidth = Ui.Px(342);
            Action setCategories = delegate
            {
                var kind = LedgerDirection;
                string[] names = month.Entries.Where(e => !kind.HasValue || e.Income == kind.Value)
                    .Select(e => e.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToArray();
                int selected = Array.FindIndex(names, name => String.Equals(name, ledgerCategory, StringComparison.OrdinalIgnoreCase));
                category.BeginUpdate();
                category.Items.Clear();
                category.Items.Add("全部分类");
                category.Items.AddRange(names);
                category.SelectedIndex = selected + 1;
                ledgerCategory = Ui.CatalogValue(category);
                category.EndUpdate();
            };
            setCategories();
            Action update = delegate
            {
                var rows = month.Filter(LedgerDirection, ledgerCategory, ledgerQuery);
                body.SuspendLayout();
                foreach (Control child in body.Controls.Cast<Control>().ToArray()) child.Dispose();
                if (rows.Count == 0)
                {
                    ShowEmptyState(body, width, month.Entries.Count == 0 ? "这个月还没有账目" : "没有符合条件的账目",
                        month.Entries.Count == 0 ? Glyph.Wallet : Glyph.Search);
                }
                else
                {
                    int chartWidth = Math.Max(242, Math.Min(360, width * 35 / 100));
                    int listWidth = width - chartWidth - 18;
                    int height = Ui.Units(body.Height);
                    var list = Ui.Panel(Ui.Back);
                    list.AutoScroll = true;
                    Ui.MatchScrollBar(list);
                    Ui.Place(body, list, 0, 0, listWidth, height);
                    int y = 0;
                    var days = rows.GroupBy(e => e.Day).ToArray();
                    int rowWidth = listWidth - (rows.Count * 65 + days.Length * 42 > height ? Ui.ScrollWidth + 4 : 0);
                    list.SuspendLayout();
                    foreach (var day in days)
                    {
                        DateTime date = day.First().Date;
                        string label = date == paintedToday ? "今天" : date == paintedToday.AddDays(-1) ? "昨天" : date.ToString("dddd", Chinese);
                        Ui.Place(list, Ui.Text(date.ToString("M 月 d 日   ", Chinese) + label, 9, Ui.Muted), 4, y, rowWidth - 8, 31);
                        y += 34;
                        foreach (var entry in day)
                        {
                            var row = new LedgerRow(entry);
                            row.Click += delegate { EditLedgerEntry(entry); };
                            Ui.Place(list, row, 0, y, rowWidth, 61);
                            y += 65;
                        }
                        y += 8;
                    }
                    list.ResumeLayout(true);
                    bool income = rows.All(e => e.Income);
                    var breakdown = LedgerChart.Create(rows.Where(e => e.Income == income), income, chartWidth, height);
                    Ui.Place(body, breakdown, width - chartWidth, 0, chartWidth, height);
                }
                body.ResumeLayout(true);
            };
            bool switching = false;
            var types = new ViewSwitch("收支类型", new[] { "全部", "支出", "收入" }, ledgerFilter, i =>
            {
                ledgerFilter = i;
                switching = true;
                setCategories();
                switching = false;
                update();
            });
            category.SelectedIndexChanged += delegate
            {
                if (switching) return;
                ledgerCategory = Ui.CatalogValue(category);
                update();
            };
            int searchWidth = Math.Min(338, width - 386);
            Ui.Place(main, types, 32, 187, 202, 40);
            Ui.RoundField(main, category, 247, 187, Math.Min(190, width - searchWidth - 231), 40);
            AddSearchField(32 + width - searchWidth, 187, searchWidth, ledgerQuery, value => { ledgerQuery = value; update(); }, true);
            update();
        }

        private void PickLedgerMonth()
        {
            using (var dialog = new SimpleDialog("选择月份", 374, 322))
            {
                int year = ledgerMonth.Year, month = ledgerMonth.Month;
                var label = Ui.Text("", 11, Ui.Ink, true);
                label.TextAlign = ContentAlignment.MiddleCenter;
                Ui.Place(dialog, label, 75, 53, 224, 36);
                var buttons = new ActionButton[12];
                Action redraw = null;
                var prev = DateArrow(Glyph.Back, "上一年", () => { year--; redraw(); });
                var next = DateArrow(Glyph.Next, "下一年", () => { year++; redraw(); });
                Ui.Place(dialog, prev, 21, 53, 38, 36);
                Ui.Place(dialog, next, 315, 53, 38, 36);
                redraw = delegate
                {
                    prev.Enabled = year > 1;
                    next.Enabled = year < 9999;
                    label.Text = year + " 年";
                    for (int i = 0; i < buttons.Length; i++) buttons[i].SetPicked(i + 1 == month, true);
                };
                for (int index = 0; index < 12; index++)
                {
                    int number = index + 1;
                    buttons[index] = Ui.Button(number + " 月", () => { month = number; redraw(); });
                    Ui.Place(dialog, buttons[index], 21 + (index % 4) * 85, 107 + (index / 4) * 49, 77, 41);
                }
                redraw();
                if (dialog.ShowDialog(this) == DialogResult.OK) ShowLedgerMonth(new DateTime(year, month, 1));
            }
        }

        private void EditLedgerEntry(LedgerEntry original)
        {
            bool create = original == null;
            var draft = create ? new LedgerEntry() : original.Copy();
            if (create)
            {
                draft.Date = ledgerMonth == LedgerMonthStart(DateTime.Today) ? DateTime.Today : ledgerMonth;
                draft.Category = ledgerCategory;
                draft.Income = LedgerDirection ?? (ledgerCategory.Length > 0 &&
                    !store.Data.Ledger.Any(e => e.Matches(false, ledgerCategory, null) && LedgerMonthStart(e.Date) == ledgerMonth));
            }
            using (var dialog = new SimpleDialog(create ? "记一笔" : "编辑账目", 454, 435))
            {
                var amount = Ui.Input(create ? "" : draft.Amount.ToString("F2", CultureInfo.InvariantCulture));
                amount.MaxLength = 48;
                var note = Ui.Input(draft.Note);
                note.MaxLength = LedgerEntry.NoteLength;
                var category = Ui.Select(new[] { "" }, 0);
                category.AccessibleName = "账目分类";
                var name = Ui.Input("");
                name.AccessibleName = "自定义分类";
                name.MaxLength = LedgerEntry.CategoryLength;
                var toggle = new ActionButton("自定义", ButtonStyle.Link);
                var custom = Ui.RoundField(dialog, name, 22, 216, 320, 38);
                custom.Visible = false;
                Ui.RoundField(dialog, category, 22, 216, 320, 38);
                Ui.Place(dialog, toggle, 350, 216, 82, 38);
                toggle.Click += delegate
                {
                    bool editing = category.Visible;
                    category.Visible = !editing;
                    custom.Visible = editing;
                    toggle.Text = editing ? "选已有" : "自定义";
                    if (editing) name.Focus(); else category.Focus();
                    dialog.ClearValidation();
                };
                Action loadCategories = delegate
                {
                    var choices = LedgerEntry.Categories(store.Data.Ledger, draft.Income);
                    category.Items.Clear();
                    category.Items.AddRange(choices);
                    category.SelectedIndex = Math.Max(0, Array.FindIndex(choices, s => String.Equals(s, draft.Category, StringComparison.OrdinalIgnoreCase)));
                };
                loadCategories();
                var types = new ViewSwitch("账目类型", new[] { "支出", "收入" }, draft.Income ? 1 : 0, i =>
                {
                    draft.Income = i == 1;
                    loadCategories();
                });
                Ui.Place(dialog, types, 22, 52, 410, 40);
                Ui.Place(dialog, Ui.Text("金额（元）", 9, Ui.Muted), 22, 111, 192, 22);
                amount.AccessibleName = "金额（元）";
                var field = Ui.RoundField(dialog, amount, 22, 137, 213, 41);
                amount.Font = Ui.Pixels(21, FontStyle.Regular, "Segoe UI Semibold");
                amount.Top = Math.Max(1, (field.Height - amount.PreferredHeight) / 2);
                Ui.Place(dialog, Ui.Text("日期", 9, Ui.Muted), 250, 111, 182, 22);
                var date = new ActionButton(draft.Day, ButtonStyle.Normal, Glyph.Calendar) { AccessibleName = "记账日期" };
                date.Click += delegate
                {
                    var result = PickDay(dialog, draft.Date, "记账日期", false);
                    if (result.HasValue) { draft.Date = result.Value; date.Text = draft.Day; }
                };
                Ui.Place(dialog, date, 250, 137, 182, 41);
                Ui.Place(dialog, Ui.Text("分类", 9, Ui.Muted), 22, 190, 410, 22);
                dialog.AddField("备注（选填）", note, 271, 39);
                amount.TextChanged += delegate { dialog.ClearValidation(); };
                name.TextChanged += delegate { dialog.ClearValidation(); };
                ((Button)dialog.AcceptButton).Text = "保存";
                dialog.Shown += delegate { amount.Focus(); amount.SelectAll(); };
                dialog.ValidateChoice = delegate
                {
                    if (!LedgerEntry.TryAmount(amount.Text, out draft.Fen))
                    {
                        amount.Focus();
                        return "请输入大于零的金额，最多保留两位小数。";
                    }
                    draft.Category = (custom.Visible ? name.Text : category.Text).Trim();
                    if (draft.Category.Length == 0) { name.Focus(); return "请输入分类名称。"; }
                    draft.Note = note.Text.Trim();
                    return RunAction(() => store.SaveEntry(draft, create)) ? null : "账目未保存。";
                };
                bool deleted = false;
                if (!create)
                {
                    var remove = new ActionButton("删除", ButtonStyle.Quiet, Glyph.Trash) { ForeColor = Ui.Red };
                    Ui.Place(dialog, remove, 19, 395, 87, 30);
                    remove.Click += delegate
                    {
                        if (!AppPrompt.Confirm(dialog, "删除这笔账目？", original.Day + "   " + original.Category + "   " +
                            LedgerEntry.Money(original.Amount), "删除", Glyph.Trash, true)) return;
                        if (!RunAction(() => store.DeleteEntry(original.Id))) return;
                        deleted = true;
                        dialog.DialogResult = DialogResult.OK;
                    };
                }
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (deleted || (LedgerMonthStart(draft.Date) == ledgerMonth &&
                    draft.Matches(LedgerDirection, ledgerCategory, ledgerQuery.Trim())))
                    Render();
                else ShowLedgerMonth(draft.Date);
            }
        }
    }
}
