using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal static partial class UiSmoke
    {
        internal static void CheckLedger(MainWindow window, Store store, Screen screen)
        {
            var today = DateTime.Today;
            var first = today.AddDays(1 - today.Day);
            int tasks = store.Data.Tasks.Count;
            var work = screen.WorkingArea;
            store.Change(d => { d.Theme = "light"; d.InterfaceZoom = 100; });
            window.Bounds = new Rectangle(work.Left + 26, work.Top + 26, 1300, 890);
            Call(window, "Navigate", "home");
            FindButton(window, "记账").PerformClick();
            Func<LedgerRow[]> rows = () => Children(window).OfType<LedgerRow>().ToArray();
            Func<SimpleDialog,string,TextBox> input = (dialog, name) =>
                Children(dialog).OfType<TextBox>().Single(c => c.AccessibleName == name);
            Action create = () => FindButton(window, "记一笔").PerformClick();
            Check(Children(window).Any(c => c.Text == "这个月还没有账目"), "initially empty");
            Capture(window, "ledger-empty");
            WithDialog<SimpleDialog>(create, d =>
            {
                Check(screen.WorkingArea.Contains(d.Bounds), "editor on display 2");
                var amount = input(d, "金额（元）");
                amount.Text = "15.002";
                d.AcceptButton.PerformClick();
                Check(d.DialogResult == DialogResult.None && store.Data.Ledger.Count == 0, "fractional fen refused");
                amount.Text = "28.60";
                input(d, "备注（选填）").Text = "午餐 · 番茄牛腩饭";
                CheckHit(FindButton(d, "记账日期"));
                CheckHit(FindButton(d, "自定义"));
                Capture(d, "ledger-entry");
                d.AcceptButton.PerformClick();
            });
            Check(rows().Single().Entry.Fen == 2860 && !rows().Single().Entry.Income, "expense saved");
            var expense = rows().Single().Entry.Id;
            WithDialog<SimpleDialog>(() => Call(window, "OnKeyDown", new KeyEventArgs(Keys.Control | Keys.N)), d =>
            {
                Children(d).OfType<ViewSwitch>().Single().Choose(1);
                input(d, "金额（元）").Text = "1,900.00";
                FindButton(d, "自定义").PerformClick();
                d.AcceptButton.PerformClick();
                Check(d.DialogResult == DialogResult.None, "blank custom category refused");
                input(d, "自定义分类").Text = "稿费";
                input(d, "备注（选填）").Text = "插画稿费";
                d.AcceptButton.PerformClick();
            });
            Check(rows().Length == 2 && rows().Any(r => r.Entry.Income && r.Entry.Category == "稿费"), "income saved");
            WithDialog<SimpleDialog>(create, d =>
            {
                Children(d).OfType<ViewSwitch>().Single().Choose(1);
                Check(Children(d).OfType<ComboBox>().Single().Items.Contains("稿费"), "custom category reused");
                d.CancelButton.PerformClick();
            });
            var types = Children(window).OfType<ViewSwitch>().Single();
            types.Choose(2);
            Check(rows().Single().Entry.Income, "income tab");
            types.Choose(1);
            Check(!rows().Single().Entry.Income, "expense tab");
            types.Choose(0);
            var category = Children(window).OfType<ComboBox>().Single(c => c.AccessibleName == "账目分类筛选");
            category.SelectedItem = "稿费";
            Check(rows().Single().Entry.Income, "filter category");
            WithDialog<SimpleDialog>(create, d =>
            {
                Check(Children(d).OfType<ViewSwitch>().Single().Selected == 1 &&
                    Children(d).OfType<ComboBox>().Single().Text == "稿费", "filtered direction and category preselected");
                d.CancelButton.PerformClick();
            });
            category.SelectedIndex = 0;
            var search = Children(window).OfType<TextBox>().Single(c => c.AccessibleName == "搜索账目");
            Call(window, "OnKeyDown", new KeyEventArgs(Keys.Control | Keys.F));
            Check(search.Focused, "ledger Ctrl+F");
            search.Text = "番茄";
            Check(rows().Single().Entry.Id == expense, "filter note");
            search.Text = "1900";
            Check(rows().Single().Entry.Income, "filter amount");
            search.Text = "¥1,900.00";
            Check(rows().Single().Entry.Income, "filter formatted amount");
            search.Text = "不存在的备注";
            Check(rows().Length == 0 && Children(window).Any(c => c.Text == "没有符合条件的账目"), "filtered empty");
            FindButton(window, "清除搜索").PerformClick();
            Check(rows().Length == 2, "cleared filters");

            Action edit = () => rows().Single(r => r.Entry.Id == expense).PerformClick();
            WithDialog<SimpleDialog>(edit, d =>
            {
                input(d, "金额（元）").Text = "52";
                d.CancelButton.PerformClick();
            });
            Check(store.Data.Ledger.Single(e => e.Id == expense).Fen == 2860, "cancelled edit");
            WithDialog<SimpleDialog>(edit, d =>
            {
                input(d, "金额（元）").Text = "52";
                WithDialog<SimpleDialog>(() => FindButton(d, "记账日期").PerformClick(), picker =>
                {
                    var grid = Children(picker).OfType<MonthGrid>().Single();
                    for (int i = 0; i < today.Day; i++) Call(grid, "OnKeyDown", new KeyEventArgs(Keys.Left));
                    picker.AcceptButton.PerformClick();
                }, d);
                d.AcceptButton.PerformClick();
            });
            var changed = rows().Single().Entry;
            Check(changed.Id == expense && changed.Fen == 5200 && changed.Date == first.AddDays(-1), "edit follows date to previous month");
            FindButton(window, "下个月").PerformClick();
            Check(rows().Single().Entry.Income, "old month updated");
            FindButton(window, "上个月").PerformClick();
            WithDialog<SimpleDialog>(edit, d =>
            {
                WithDialog<AppPrompt>(() => FindButton(d, "删除").PerformClick(), prompt => prompt.CancelButton.PerformClick());
                Check(store.Data.Ledger.Count == 2, "declined deletion");
                WithDialog<AppPrompt>(() => FindButton(d, "删除").PerformClick(), prompt => FindButton(prompt, "删除").PerformClick());
            });
            Check(rows().Length == 0 && store.Data.Ledger.Count == 1, "confirmed deletion");
            WithDialog<SimpleDialog>(() => FindButton(window, "选择月份").PerformClick(), d =>
            {
                FindButton(d, "上一年").PerformClick();
                FindButton(d, "5 月").PerformClick();
                d.AcceptButton.PerformClick();
            });
            Check(FindButton(window, "选择月份").Text.Contains(" 5 月"), "month picker");
            FindButton(window, "本月").PerformClick();
            Check(rows().Single().Entry.Income && new Store(store.DirectoryPath).Data.Ledger.Count == 1, "saved after reload");
            Console.WriteLine("PASS ledger create, validation, custom category, filters, edit, month change, deletion and reload");
            store.Change(d =>
            {
                Action<string,string,long,int> add = (categoryName, memo, cents, days) =>
                    d.Ledger.Add(new LedgerEntry { Date = today.AddDays(-Math.Min(today.Day - 1, days)), Category = categoryName,
                        Note = memo, Income = cents < 0, Fen = Math.Abs(cents) });
                add("工资", "", -450000, 14);
                add("交通", "公交卡充值", 10000, 12);
                add("购物", "耳机", 34900, 9);
                add("餐饮", "朋友聚餐", 15680, 6);
                add("学习", "绘画课", 26800, 4);
                add("娱乐", "电影票", 6900, 2);
                add("购物", "帆布包", 12900, 1);
                add("学习", "书店 · 城市速写", 5960, 1);
                add("交通", "地铁", 450, 0);
                add("餐饮", "午餐 · 番茄牛腩饭", 2860, 0);
            });
            Call(window, "Navigate", "ledger");
            Capture(window, "ledger");
            foreach (int zoom in new[] { 180, 100 })
            {
                store.Change(d => { d.InterfaceZoom = zoom; d.Theme = zoom == 180 ? "dark" : "light"; });
                window.Size = zoom == 180 ? new Size(Math.Min(work.Width - 55, 2100), Math.Min(work.Height - 55, 1320)) : window.MinimumSize;
                Call(window, "Navigate", "ledger");
                Capture(window, "ledger-" + zoom);
                foreach (string title in new[] { "记账", "记一笔", "本月", "上个月", "下个月", "选择月份", "回收站", "设置" })
                {
                    var button = FindButton(window, title);
                    CheckHit(button);
                    CheckFullyVisible(button, window);
                }
                Check(rows().Length == 11, "all rows at " + zoom);
                CheckFullyVisible(Children(window).OfType<LedgerChart>().Single(), window);
                var list = (Panel)rows().First().Parent;
                list.ScrollControlIntoView(rows().Last());
                CheckFullyVisible(rows().Last(), window);
                WithDialog<SimpleDialog>(create, d =>
                {
                    Check(screen.WorkingArea.Contains(d.Bounds), "zoomed ledger dialog " + zoom);
                    CheckHit(FindButton(d, "保存"));
                    d.CancelButton.PerformClick();
                });
            }
            Check(store.Data.Tasks.Count == tasks, "ledger has not touched tasks");
            store.Change(d => d.Ledger.Add(new LedgerEntry { Date = today, Category = "家庭装修及家用电器采购支出",
                Note = "厨房电器与中央空调", Fen = 12345678901 }));
            Call(window, "Navigate", "ledger");
            Capture(window, "ledger-wide-amount");
            Check(Children(window).OfType<Panel>().All(p => !p.HorizontalScroll.Visible), "no horizontal clipping");
            Console.WriteLine("PASS ledger visuals on " + screen.DeviceName + " at high zoom and minimum size");
        }
    }
}
