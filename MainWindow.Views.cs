using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        private Label countLabel;
        private MetricButton[] metrics;
        private Panel rowHost;
        private PreviewCard previewCard;
        private ThemeButton themeShortcut;
        private ActionButton previousPreview, nextPreview;
        private Label desktopCaption, homeDate;
        private Action<DateTime> refreshWidgetDates;
        private string lastPage;
        private bool entering;
        private int rowHeight, rowGap;
        private string previewId;

        private void DrawSidebar(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            var area = Ui.BeginDraw(g, sidebar.ClientSize);
            using (var line = new Pen(Ui.Border))
            {
                g.DrawLine(line, area.Width - 1, 0, area.Width - 1, area.Height);
                g.DrawLine(line, 23, 87, area.Width - 24, 87);
            }
        }

        private void BuildSidebar(bool changing = false)
        {
            sidebar.SuspendLayout();
            var brand = new BrandTitle(brandArt);
            Ui.Place(sidebar, brand, 0, 0, 209, 86);
            AddNav("home", "任务总览", Glyph.Home, 101);
            AddNav("tasks", "全部任务", Glyph.Tasks, 151);
            AddNav("calendar", "日历", Glyph.Calendar, 201);
            AddNav("courses", "课程表", Glyph.Book, 251);
            AddNav("journal", "日记", Glyph.Journal, 301);
            AddNav("ledger", "记账", Glyph.Wallet, 351);
            AddNav("notices", "通知中心", Glyph.Bell, 401);
            AddNav("archive", "归档", Glyph.Archive, 451);
            AddNav("trash", "回收站", Glyph.Trash, 501);
            AddNav("settings", "设置", Glyph.Settings, 480);
            themeShortcut = new ThemeButton(changing);
            themeShortcut.Click += delegate { SetTheme(themeShortcut.RequestLight ? "light" : "dark"); };
            Ui.Place(sidebar, themeShortcut, 16, 540, 178, 46);
            LayoutSidebarFooter();
            sidebar.ResumeLayout();
        }

        private void AddNav(string key, string title, Glyph symbol, int y)
        {
            var button = new ActionButton(title, ButtonStyle.Navigation, symbol);
            button.Click += delegate { Navigate(key); };
            nav[key] = button;
            Ui.Place(sidebar, button, 14, y, 181, 43);
        }

        private static readonly string[] NavAbovePet = { "home", "tasks", "calendar", "courses", "journal", "ledger", "notices", "archive", "trash" };

        private void LayoutSidebarFooter()
        {
            ArrangeSidebar(CanShowCat && store.Data.PetVisible && companion != null ?
                companion.NaturalSize : Size.Empty);
            PlaceCompanion();
        }

        private void ArrangeSidebar(Size petSize)
        {
            if (nav.ContainsKey("settings"))
            {
                int footer = sidebar.Height - Ui.Px(121);
                nav["settings"].Top = footer;
                // Keep the original rhythm whenever it fits. In short windows
                // share the available space between the rows and the pet.
                int room = footer-Ui.Px(101);
                int step = Math.Min(Ui.Px(50), Math.Max(Ui.Px(24), room/NavAbovePet.Length));
                if (!petSize.IsEmpty)
                {
                    // The desktop pet uses monitor DPI, not the manager zoom.
                    // Reserve its fitted height before distributing the rows.
                    int padding = Ui.Px(10)*2;
                    var slot = new Rectangle(0,0,sidebar.Width-padding,petSize.Height);
                    int pet = CatEntrance.PerchBounds(slot,petSize).Height + padding;
                    step = Math.Min(step,Math.Max(Ui.Px(31),(room-pet)/NavAbovePet.Length));
                }
                for (int i=0;i<NavAbovePet.Length;i++)
                {
                    var item = nav[NavAbovePet[i]];
                    int y = step==Ui.Px(50) ? Ui.Px(101+50*i) : Ui.Px(101)+i*step;
                    int height = Math.Min(Ui.Px(43),step-Ui.Px(3));
                    if (item.Top!=y || item.Height!=height)
                        item.SetBounds(item.Left,y,item.Width,height);
                }
                nav["notices"].SetBadge(store.Data.Notices.Count(n => !n.Read));
            }
            if (themeShortcut != null) themeShortcut.Top = sidebar.Height - Ui.Px(65);
            sidebar.Invalidate();
        }

        private void Render()
        {
            if (ClientSize.Width < 700 || ClientSize.Height < 250) return;
            int savedScroll = page == "settings" && lastPage == page && settingsScroll != null
                ? Ui.Units(-settingsScroll.AutoScrollPosition.Y) : 0;
            settingsScroll = null;
            renderedSize = ClientSize;
            lastLayout.Restart();
            Motion.Reduce = store.Data.ReduceMotion;
            entering = intro == null && lastPage != page;
            lastPage = page;
            int zoom = CurrentZoom();
            if (zoomNotice && zoom != Ui.Zoom) flash = "";
            bool themeChanged = Ui.SetLight(UsesLightInterface());
            if (themeChanged || zoom != Ui.Zoom)
            {
                Ui.Zoom = zoom;
                Font = Ui.Font(9);
                sidebar.Width = Ui.Px(210);
                BackColor = main.BackColor = Ui.Back;
                ForeColor = Ui.Ink;
                Ui.StyleTitleBar(this);
                sidebar.BackColor = Ui.Side;
                foreach (Control button in sidebar.Controls.Cast<Control>().ToArray()) button.Dispose();
                nav.Clear();
                BuildSidebar(themeChanged);
            }
            foreach (var item in nav) item.Value.SelectPage(item.Key == page, entering);
            main.SuspendLayout();
            if (gantt != null) ganttOffset = gantt.Offset;
            gantt = null;
            foreach (Control child in main.Controls.Cast<Control>().ToArray())
                if (child != switchingViews) child.Dispose();
            searchBox = null;
            flashLabel = null;
            countLabel = null;
            metrics = null;
            homeDate = null;
            previousPreview = nextPreview = null;
            previewCard = null;
            desktopCaption = null;
            refreshWidgetDates = null;
            taskFlow = null;
            monthBoard = null;
            weekBoard = null;
            agenda = null;
            rowHost = null;
            int width = Ui.Units(main.ClientSize.Width) - 64;
            flashLabel = new MotionLabel(flash, Ui.Pixels(14), Ui.Muted, false);
            Ui.Place(main, flashLabel, 32, Ui.Units(main.Height) - 32, width, 22);
            switch (page)
            {
                case "notices": RenderNotices(width); break;
                case "settings": RenderSettings(width); break;
                case "calendar": RenderCalendar(width); break;
                case "journal": RenderJournal(width); break;
                case "courses": RenderCourses(width); break;
                case "ledger": RenderLedger(width); break;
                case "archive": RenderTaskPage(width, "归档", ""); break;
                case "trash": RenderTaskPage(width, "回收站", "删除后保留 30 天"); break;
                case "tasks": RenderTaskPage(width, "全部任务", ""); break;
                default: RenderOverview(width); break;
            }
            main.ResumeLayout(true);
            if (settingsScroll != null && savedScroll > 0)
                settingsScroll.AutoScrollPosition = new Point(0, Ui.Px(savedScroll));
            entering = false;
        }

        private Label Heading(string title, string caption, int width, bool add = false)
        {
            bool compact = page == "home" && Ui.Units(main.Height) < 730;
            int y = compact ? 13 : 23;
            // Keep the label's hit area clear of the view switch and both calendar actions.
            Ui.Place(main, new MotionLabel(title, Ui.Typeface(TextRole.Page), Ui.Ink, entering), 29, y, 150, 42);
            Label description = null;
            if (!String.IsNullOrEmpty(caption))
            {
                description = Ui.Text(caption, 9, Ui.Muted);
                Ui.Place(main, description, 30, y + 43, width - (add ? 150 : 0), 24);
            }
            if (add)
            {
                var create = Ui.Button("＋  新建任务", AddTask, true);
                create.Symbol = Glyph.Add;
                create.AccessibleName = "新建任务";
                Ui.Place(main, create, 32 + width - 135, y + 9, 135, 44);
            }
            return description;
        }

        private void RenderOverview(int width)
        {
            bool compact = Ui.Units(main.Height) < 730;
            homeDate = Heading("任务总览", OverviewDate(), width, true);
            metrics = new MetricButton[4];
            string[] captions = { "未完成任务", "今日截止", "已逾期", "已完成" };
            Glyph[] symbols = { Glyph.Tasks, Glyph.Calendar, Glyph.Alert, Glyph.Archive };
            Color[] tones = { Ui.Sky, Ui.Orange, Ui.Red, Ui.Accent };
            int gap = width < 800 ? 10 : 15;
            int metricWidth = (width - 3 * gap) / 4;
            int top = compact ? 91 : 104;
            int metricHeight = compact ? 73 : 84;
            for (int i = 0; i < metrics.Length; i++)
            {
                int index = i;
                var metric = new MetricButton(captions[i], symbols[i], tones[i], entering ? i * 34 : -1);
                metric.Click += delegate { OpenMetric(index); };
                metrics[i] = metric;
                Ui.Place(main, metric, 32 + i * (metricWidth + gap), top,
                    i == 3 ? width - (metricWidth + gap) * 3 : metricWidth, metricHeight);
            }

            int previewWidth = Math.Min(370, Math.Max(236, width / 3));
            int listWidth = width - previewWidth - (width < 800 ? 18 : 24);
            int previewX = 32 + width - previewWidth;
            int section = top + metricHeight + (compact ? 12 : 18);
            int bodyY = section + (compact ? 40 : 48);
            int footer = Ui.Units(main.Height) - 38;
            Ui.Place(main, Ui.Text("任务队列", 14, Ui.Ink, true), 30, section, 105, 34);
            countLabel = Ui.Text("", 8.5f, Ui.Dim);
            Ui.Place(main, countLabel, 134, section + 3, 100, 30);
            var all = new ActionButton("查看全部", ButtonStyle.Link, Glyph.Arrow);
            all.Click += delegate
            {
                if (view == "甘特图") view = "列表";
                filter = "全部状态";
                categoryFilter = "所有分类";
                priorityFilter = "所有优先级";
                Navigate("tasks");
            };
            Ui.Place(main, all, listWidth + 32 - 105, section, 105, 34);
            Ui.Place(main, Ui.Text("倒计时预览", 14, Ui.Ink, true), previewX - 2, section, previewWidth - 78, 34);
            previousPreview = PreviewArrow(-1, previewX + previewWidth - 74, section);
            nextPreview = PreviewArrow(1, previewX + previewWidth - 34, section);
            AddSearch(32, bodyY, listWidth);
            int listY = bodyY + (compact ? 48 : 54);
            rowHost = Ui.Panel(Ui.Back);
            Ui.Place(main, rowHost, 32, listY, listWidth, footer - listY);
            previewCard = new PreviewCard(entering);
            previewCard.Click += delegate { if (previewCard.Task != null) OpenTask(previewCard.Task.Id); };
            int previewHeight = Math.Min(545, footer - bodyY);
            Ui.Place(main, previewCard, previewX, bodyY, previewWidth, previewHeight);
            LoadRows();
            RefreshReadings();
        }

        private static string OverviewDate()
        {
            return DateTime.Now.ToString("yyyy 年 M 月 d 日    dddd", Chinese);
        }

        private ActionButton PreviewArrow(int step, int x, int y)
        {
            var arrow = new ActionButton("", ButtonStyle.Normal, step < 0 ? Glyph.Back : Glyph.Next);
            arrow.AccessibleName = step < 0 ? "预览上一个任务" : "预览下一个任务";
            arrow.Click += delegate
            {
                if (lastRows.Count < 2) return;
                int current = lastRows.IndexOf(previewCard.Task);
                int index = (current + step + lastRows.Count) % lastRows.Count;
                ShowPreview(lastRows[index]);
                var visibleRow = taskFlow.Controls.OfType<TaskRow>().FirstOrDefault(row => row.TaskId == previewId);
                if (visibleRow != null) taskFlow.ScrollControlIntoView(visibleRow);
            };
            Ui.Place(main, arrow, x, y, 34, 34);
            return arrow;
        }

        private void OpenMetric(int index)
        {
            if (view == "甘特图") view = "列表";
            archiveCategory = null;
            archiveQuery = "";
            query = "";
            categoryFilter = "所有分类";
            priorityFilter = "所有优先级";
            filter = index == 1 ? "今日截止" : index == 2 ? "已逾期" : "全部状态";
            Navigate(index == 3 ? "archive" : "tasks");
        }

        private static readonly string[] TaskViews = { "列表", "卡片", "甘特图" };
        private static readonly string[] PriorityOptions = { "所有优先级", "P0", "P1", "P2", "P3", "P4", "P5" };
        private ViewSwitch switchingViews;
        private bool ViewingGantt { get { return page == "tasks" && view == "甘特图"; } }
        private string archiveCategory, archiveQuery = "", trashQuery = "";
        private string RowQuery
        {
            get { return page == "archive" ? archiveQuery : page == "trash" ? trashQuery : query; }
            set
            {
                if (page == "archive") archiveQuery = value;
                else if (page == "trash") trashQuery = value;
                else query = value;
            }
        }

        private void SwitchTaskView(int index)
        {
            bool wasGantt = ViewingGantt;
            view = TaskViews[index];
            if (wasGantt == ViewingGantt) { LoadRows(true); return; }
            selected.Clear();
            if (ViewingGantt)
            {
                ganttStatus = Math.Max(0, Array.IndexOf(GanttStates, filter));
                ganttOffset = 0;
            }
            else filter = ganttStatus <= 1 || ganttStatus == 5 ? "全部状态" : GanttStates[ganttStatus];
            // Keep the same tab control alive for keyboard focus and its slide animation.
            switchingViews = (ViewSwitch)main.Controls["TaskViews"];
            try { Render(); }
            finally { switchingViews = null; }
        }

        private static string TaskCategory(TaskItem task)
        {
            return String.IsNullOrWhiteSpace(task.Category) ? "未分类" : task.Category.Trim();
        }

        private void RenderTaskPage(int width, string title, string caption)
        {
            bool active = page == "tasks";
            Heading(title, caption, width, active && !ViewingGantt);
            if (active)
            {
                if (switchingViews == null)
                {
                    var layout = new ViewSwitch("任务视图", TaskViews, Array.IndexOf(TaskViews, view), SwitchTaskView) { Name = "TaskViews" };
                    Ui.Place(main, layout, 189, 27, 270, 39);
                }
                if (ViewingGantt) { RenderGantt(width); return; }
            }
            bool filtersWrap = active && width < 775;
            int extra = (filtersWrap ? 49 : 0) - (page == "trash" ? 0 : 26);
            if (page == "archive")
            {
                // Include historical names, even when they have left the live catalog.
                var names = store.Data.Tasks.Where(t => t.CompletedUtc.HasValue && !t.DeletedUtc.HasValue)
                    .Select(TaskCategory).Distinct().OrderBy(c => c == "未分类").ThenBy(c => c).ToList();
                if (!names.Contains(archiveCategory)) archiveCategory = null;
                var group = Ui.Select(new[] { "所有分类" }.Concat(names).ToArray(), names.IndexOf(archiveCategory)+1);
                group.AccessibleName = "归档分类";
                group.DropDownWidth = Ui.Px(320);
                group.SelectedIndexChanged += delegate
                {
                    archiveCategory = group.SelectedIndex > 0 ? group.Text : null;
                    selected.Clear();
                    LoadRows(true);
                };
                AddSearch(32, 86, width-223);
                Ui.RoundField(main, group, width-178, 86, 210, 40);
            }
            else AddSearch(32, page == "trash" ? 112 : 86, !active || filtersWrap ? width : width - 519);
            if (active)
            {
                int x = filtersWrap ? 32 : 32 + width - 507;
                int space = filtersWrap ? (width - 507) / 4 : 0;
                int y = 116 + extra;
                AddPicker(x, y, 111 + space, new[] { "全部状态", "今日截止", "未开始", "进行中", "已逾期" }, filter, v => filter = v);
                string[] categories = new[] { "所有分类", "未分类" }.Concat(store.Data.Categories.OrderBy(c => c)).Distinct().ToArray();
                if (!categories.Contains(categoryFilter)) categoryFilter = "所有分类";
                AddPicker(x + 121 + space, y, 124 + space, categories, categoryFilter, v => categoryFilter = v);
                AddPicker(x + 255 + 2 * space, y, 121 + space, PriorityOptions, priorityFilter, v => priorityFilter = v);
                AddPicker(x + 386 + 3 * space, y, 121 + space, new[] { "按剩余时间", "按优先级", "按创建时间", "按开始时间", "按名称", "按分类" }, sort, v => sort = v);
            }
            countLabel = Ui.Text("", 9, Ui.Dim);
            Ui.Place(main, countLabel, 32, 171 + extra, 220, 36);
            if (active)
            {
                Ui.Place(main, Ui.Button("批量完成", () => Batch("complete")), width + 32 - 302, 173 + extra, 96, 32);
                Ui.Place(main, Ui.Button("批量编辑", BatchEdit), width + 32 - 199, 173 + extra, 96, 32);
                Ui.Place(main, Ui.Button("移至回收站", () => Batch("delete")), width + 32 - 96, 173 + extra, 96, 32);
            }
            else if (page == "archive")
            {
                var remove = Ui.Button("移至回收站", () => Batch("delete"));
                remove.Name = "RemoveArchived";
                remove.Symbol = Glyph.Trash;
                remove.AccessibleName = "删除选中归档";
                // Changing Enabled after attaching a WinForms button triggers a
                // synchronous repaint, even while the page's layout is suspended.
                remove.Enabled = selected.Count > 0;
                Ui.Place(main, remove, width-101, 173+extra, 133, 32);
            }
            else if (page == "trash")
                Ui.Place(main, Ui.Button("批量恢复", () => Batch("restore")), width - 64, 173, 96, 32);
            rowHost = Ui.Panel(Ui.Back);
            Ui.MatchScrollBar(rowHost);
            Ui.Place(main, rowHost, 32, 224 + extra, width, Ui.Units(main.Height) - 272 - extra);
            LoadRows();
        }

        private void AddSearch(int x, int y, int width)
        {
            AddSearchField(x, y, width, RowQuery, value =>
            {
                RowQuery = value;
                selected.Clear();
                LoadRows();
            });
        }

        private void AddSearchField(int x, int y, int width, string initial, Action<string> changed, bool ledger = false, string label = null)
        {
            var field = new SurfacePanel(Ui.Surface, 11) { Symbol = Glyph.Search };
            var input = searchBox = Ui.Input(initial);
            input.BorderStyle = BorderStyle.None;
            input.Font = Ui.Pixels(16);
            input.AccessibleName = label ?? (ledger ? "搜索账目" : "搜索任务");
            input.BackColor = field.BackColor;
            field.TrackFocus(input);
            string prompt = width < 292 || label != null ? input.AccessibleName : ledger ? "搜索分类、备注或金额" : "搜索任务、标签或简介";
            bool showingHint = initial.Length == 0;
            if (showingHint)
            {
                input.ForeColor = Ui.Dim;
                input.Text = prompt;
            }
            Ui.Place(field, input, 41, (40 - Ui.Units(input.PreferredHeight)) / 2, width - 82, 22);
            var clear = new ActionButton("", ButtonStyle.Quiet, Glyph.Close) { AccessibleName = "清除搜索", Visible = !showingHint };
            Ui.Place(field, clear, width - 36, 5, 30, 30);
            clear.Click += delegate { input.Focus(); input.Clear(); };
            input.GotFocus += delegate
            {
                if (!showingHint) return;
                input.Clear();
                showingHint = false;
                input.ForeColor = Ui.Ink;
            };
            input.LostFocus += delegate
            {
                if (input.TextLength != 0) return;
                showingHint = true;
                input.ForeColor = Ui.Dim;
                input.Text = prompt;
            };
            input.TextChanged += delegate
            {
                if (showingHint) return;
                clear.Visible = input.TextLength > 0;
                changed(input.Text);
            };
            input.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Escape) return;
                input.Clear();
                e.SuppressKeyPress = true;
            };
            Ui.Place(main, field, x, y, width, 40);
        }

        private void AddPicker(int x, int y, int width, string[] values, string value, Action<string> change)
        {
            var box = Ui.Select(values, Array.IndexOf(values, value));
            box.SelectedIndexChanged += delegate
            {
                change(box.Text);
                selected.Clear();
                LoadRows(true);
            };
            Ui.Place(main, box, x, y, width, 27);
        }

        private DateTime nextRowChange = DateTime.MaxValue;
        private Dictionary<string,int> archiveCounts;

        private bool MatchesTaskFilters(TaskItem item)
        {
            if (categoryFilter == "未分类" && TaskCategory(item) != "未分类") return false;
            if (categoryFilter != "所有分类" && categoryFilter != "未分类" && item.Category != categoryFilter &&
                !(item.Category ?? "").StartsWith(categoryFilter + "/", StringComparison.Ordinal)) return false;
            return priorityFilter == "所有优先级" || "P" + item.Priority == priorityFilter;
        }

        private void LoadRows(bool transition = false, bool keepPosition = false)
        {
            if (rowHost == null || rowHost.IsDisposed) return;
            int offset = keepPosition && taskFlow != null ? -taskFlow.AutoScrollPosition.Y : 0;
            DateTime now = DateTime.UtcNow;
            // Include tasks outside the current filter, e.g. the first item about to become active.
            nextRowChange = DateTime.MaxValue;
            if (page == "tasks" || page == "home")
                foreach (var task in store.Data.Tasks.Where(IsOpen))
                {
                    DateTime next = task.CountdownTarget(now);
                    if (next > now && next < nextRowChange) nextRowChange = next;
                }
            IEnumerable<TaskItem> rows = store.Data.Tasks;
            if (page == "archive") rows = rows.Where(t => t.CompletedUtc.HasValue && !t.DeletedUtc.HasValue);
            else if (page == "trash") rows = rows.Where(t => t.DeletedUtc.HasValue);
            else rows = rows.Where(IsOpen);
            if (!String.IsNullOrWhiteSpace(RowQuery))
            {
                string keyword = RowQuery.Trim();
                rows = rows.Where(t => String.Join(" ", t.Title, t.Category, t.Tags, t.Notes)
                    .IndexOf(keyword, StringComparison.CurrentCultureIgnoreCase) >= 0);
            }
            if (page == "tasks")
            {
                if (filter == "今日截止") rows = rows.Where(t => t.DueUtc.ToLocalTime().Date == DateTime.Today);
                else if (filter != "全部状态") rows = rows.Where(t => Ui.State(t, now) == filter);
                rows = rows.Where(MatchesTaskFilters);
            }
            if (page == "archive")
            {
                if (archiveCategory != null) rows = rows.Where(t => TaskCategory(t) == archiveCategory);
                rows = rows.OrderBy(t => TaskCategory(t) == "未分类").ThenBy(TaskCategory).ThenByDescending(t => t.CompletedUtc);
            }
            else if (page == "trash") rows = rows.OrderByDescending(t => t.DeletedUtc);
            else if (page != "home" && sort == "按优先级") rows = rows.OrderBy(t => t.Priority).ThenBy(t => t.DueUtc);
            else if (page != "home" && sort == "按创建时间") rows = rows.OrderByDescending(t => t.CreatedUtc);
            else if (page != "home" && sort == "按名称") rows = rows.OrderBy(t => t.Title);
            else if (page != "home" && sort == "按开始时间") rows = rows.OrderBy(t => t.StartUtc);
            else if (page != "home" && sort == "按分类") rows = rows.OrderBy(t => t.Category).ThenBy(t => t.DueUtc);
            else rows = rows.OrderBy(t => t.CountdownTarget(now)).ThenBy(t => t.CreatedUtc);
            lastRows = rows.ToList();
            archiveCounts = page == "archive" ? lastRows.GroupBy(TaskCategory).ToDictionary(g => g.Key, g => g.Count()) : null;
            if (selected.Count > 0) selected.IntersectWith(lastRows.Select(t => t.Id));
            UpdateRowCount();
            foreach (Control child in rowHost.Controls.Cast<Control>().ToArray()) child.Dispose();
            taskFlow = null;
            rowHost.AutoScroll = false;
            rowHost.AutoScrollMinSize = Size.Empty;
            if (lastRows.Count == 0)
            {
                RenderEmptyRows();
                UpdatePreview();
                return;
            }
            bool cards = page == "tasks" && view == "卡片";
            taskFlow = new FlowLayoutPanel {
                AutoScroll = true, Dock = DockStyle.Fill, FlowDirection = cards ? FlowDirection.LeftToRight : FlowDirection.TopDown,
                WrapContents = cards, BackColor = Ui.Back
            };
            Ui.MatchScrollBar(taskFlow);
            rowHost.Controls.Add(taskFlow);
            // Keep flow metrics in device pixels so five rounded rows never overflow the viewport.
            rowGap = Ui.Px(cards ? 12 : 3);
            rowHeight = page == "home" ? Math.Min(Ui.Px(94), Math.Max(Ui.Px(54), (rowHost.Height - 4 * rowGap) / 5)) :
                Ui.Px(cards ? 154 : 76);
            int lines = cards ? (lastRows.Count + 2) / 3 : lastRows.Count;
            int headers = archiveCounts == null ? 0 : archiveCounts.Count * Ui.Px(40);
            bool scroll = lines * (rowHeight + rowGap) - rowGap + headers > rowHost.Height;
            int available = rowHost.Width - (scroll ? SystemInformation.VerticalScrollBarWidth + Ui.Px(5) : 0);
            int cardWidth = cards ? (available - 2 * rowGap) / 3 : available;
            currentLimit = Math.Min(lastRows.Count, Math.Max(keepPosition ? currentLimit : 0, cards ? 60 : 70));
            AddRows(currentLimit, 0, cardWidth, entering || transition);
            if (currentLimit < lastRows.Count) AddLoadMore(cardWidth);
            if (offset > 0) taskFlow.AutoScrollPosition = new Point(0, offset);
            UpdatePreview();
        }

        private int currentLimit;

        private void AddRows(int end, int start, int width, bool animate = false)
        {
            bool cards = page == "tasks" && view == "卡片";
            taskFlow.SuspendLayout();
            for (int i = start; i < end; i++)
            {
                TaskItem task = lastRows[i];
                if (archiveCounts != null && (i == 0 || TaskCategory(lastRows[i-1]) != TaskCategory(task)))
                {
                    string name = TaskCategory(task);
                    var group = Ui.Text(name + "   ·   " + archiveCounts[name], 10, Ui.Accent, true);
                    group.AccessibleName = "归档分组 " + name;
                    group.Size = new Size(width-Ui.Px(12), Ui.Px(40));
                    group.Margin = new Padding(Ui.Px(12),0,0,0);
                    taskFlow.Controls.Add(group);
                }
                var row = new TaskRow(task, cards, page != "home", selected.Contains(task.Id),
                    task.Id == (page == "home" ? previewId : selectedId), FormatDate, animate && i - start < 9 ? (i - start) * 26 : -1);
                row.Size = new Size(width, rowHeight);
                if (page == "archive" || (page == "trash" && task.CompletedUtc.HasValue))
                {
                    bool restore = page == "trash";
                    var action = new ActionButton(restore ? "恢复" : "删除", ButtonStyle.Quiet, restore ? Glyph.Archive : Glyph.Trash)
                    {
                        AccessibleName = (restore ? "恢复归档 " : "删除归档 ") + task.Title,
                        ForeColor = restore ? Ui.Accent : Ui.Red
                    };
                    action.Click += delegate { UpdateTasks(restore ? "restore" : "delete", new[] { task.Id }); };
                    Ui.Place(row, action, Ui.Units(width)-87, 20, 83, 36);
                }
                bool lastLine = cards ? i / 3 == (lastRows.Count - 1) / 3 : i == lastRows.Count - 1;
                row.Margin = new Padding(0, 0, cards && i % 3 != 2 ? rowGap : 0, lastLine ? 0 : rowGap);
                if (page == "home") row.Preview += delegate { ShowPreview(task); };
                row.Open += delegate
                {
                    selectedId = previewId = task.Id;
                    OpenTask(task.Id);
                };
                row.Selection += delegate(bool checkedNow)
                {
                    if (checkedNow) selected.Add(task.Id); else selected.Remove(task.Id);
                    UpdateRowCount();
                };
                taskFlow.Controls.Add(row);
            }
            taskFlow.ResumeLayout();
        }

        private void AddLoadMore(int width)
        {
            Button more = null;
            more = Ui.Button("载入更多任务", delegate
            {
                more.Dispose();
                int start = currentLimit;
                currentLimit = Math.Min(lastRows.Count, start + 70);
                AddRows(currentLimit, start, width, true);
                if (currentLimit < lastRows.Count) AddLoadMore(width);
            });
            more.Size = new Size(Math.Min(Ui.Px(240), width), Ui.Px(33));
            taskFlow.Controls.Add(more);
        }

        private void UpdateRowCount()
        {
            if (countLabel == null) return;
            countLabel.Text = lastRows.Count + " 项任务" + (selected.Count > 0 ? " · 已选 " + selected.Count + " 项" : "");
            if (page == "archive") main.Controls["RemoveArchived"].Enabled = selected.Count > 0;
        }

        private void RenderEmptyRows()
        {
            var empty = new SurfacePanel(Ui.Surface);
            int h = Math.Min(460, Ui.Units(rowHost.Height));
            Ui.Place(rowHost, empty, 0, 0, Ui.Units(rowHost.Width), h);
            bool isSearch = !String.IsNullOrWhiteSpace(RowQuery) || (page == "archive" && archiveCategory != null) || (page == "tasks" &&
                (filter != "全部状态" || categoryFilter != "所有分类" || priorityFilter != "所有优先级"));
            bool create = !isSearch && (page == "home" || page == "tasks");
            string title = isSearch ? "没有匹配的任务" : page == "archive" ? "还没有完成记录" :
                page == "trash" ? "回收站为空" : "从第一个任务开始";
            int art = Math.Min(139, Math.Max(0, h - 172));
            int y = (h - art - (create || isSearch ? 104 : 48)) / 2;
            int cx = Ui.Units(empty.Width) / 2;
            if (art > 60) Ui.Place(empty, new EmptyIllustration(entering), cx - 126, y, 252, art);
            y += art + 6;
            var headline = Ui.Text(title, 14, Ui.Ink, true);
            headline.TextAlign = ContentAlignment.MiddleCenter;
            Ui.Place(empty, headline, 14, y, Ui.Units(empty.Width) - 28, 32);
            if (isSearch)
                Ui.Place(empty, Ui.Button("清除筛选", ClearFilters), cx - 58, y + 53, 116, 39);
            else if (create)
            {
                var add = Ui.Button("新建任务", AddTask, true);
                add.Symbol = Glyph.Add;
                Ui.Place(empty, add, cx - 130, y + 53, 121, 39);
                Ui.Place(empty, Ui.Button("载入示例任务", LoadExamples), cx + 3, y + 53, 127, 39);
            }
        }

        private void ClearFilters()
        {
            RowQuery = "";
            selected.Clear();
            if (page == "archive") archiveCategory = null;
            if (page == "home" || page == "tasks")
            {
                filter = "全部状态";
                categoryFilter = "所有分类";
                priorityFilter = "所有优先级";
            }
            Render();
        }

        private void LoadExamples()
        {
            if (RunAction(delegate { DemoData.Seed(store, false); })) AfterDataChange();
        }

        private void UpdatePreview()
        {
            if (previewCard == null || previewCard.IsDisposed) return;
            previousPreview.Enabled = nextPreview.Enabled = lastRows.Count > 1;
            ShowPreview(lastRows.FirstOrDefault(t => t.Id == previewId) ??
                lastRows.FirstOrDefault(t => t.Desktop && t.DueUtc > DateTime.UtcNow) ??
                lastRows.FirstOrDefault(t => t.Desktop) ?? lastRows.FirstOrDefault());
        }

        private void ShowPreview(TaskItem task)
        {
            if (previewCard == null || previewCard.IsDisposed) return;
            previewCard.Display(task, store.Data);
            if (task == null || taskFlow == null) return;
            previewId = task.Id;
            foreach (var row in taskFlow.Controls.OfType<TaskRow>())
                row.Highlight(row.TaskId == previewId);
        }

        private void RefreshReadings()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            if (flash.Length > 0 && DateTime.UtcNow > flashUntil)
            {
                flash = "";
                if (flashLabel != null) flashLabel.Text = "";
            }
            if (desktopCaption != null && desktopCaption.Text != DesktopCaption())
                desktopCaption.Text = DesktopCaption();
            DateTime now = DateTime.UtcNow;
            if (refreshWidgetDates != null) refreshWidgetDates(now);
            if (gantt != null) RefreshGanttTime(now);
            if (page == "ledger" && paintedToday != DateTime.Today)
            {
                if (ledgerMonth == LedgerMonthStart(paintedToday)) ledgerMonth = LedgerMonthStart(DateTime.Today);
                Render();
                return;
            }
            if ((monthBoard != null || weekBoard != null) && paintedToday != DateTime.Today)
            {
                if (selectedDay == paintedToday) selectedDay = DateTime.Today;
                Render();
                return;
            }
            if (metrics != null)
            {
                int[] counts = { store.Data.Tasks.Count(IsOpen), store.Data.Tasks.Count(t => IsOpen(t) && t.DueUtc.ToLocalTime().Date == DateTime.Today),
                    store.Data.Tasks.Count(t => IsOpen(t) && t.DueUtc <= now), store.Data.Tasks.Count(t => t.CompletedUtc.HasValue && !t.DeletedUtc.HasValue) };
                for (int i = 0; i < metrics.Length; i++) metrics[i].SetCount(counts[i]);
                homeDate.Text = OverviewDate();
            }
            if ((page == "tasks" || page == "home") && now >= nextRowChange && Control.MouseButtons == MouseButtons.None)
                LoadRows(false,true);
            if (taskFlow != null && !taskFlow.IsDisposed && taskFlow.Visible)
                foreach (TaskRow row in taskFlow.Controls.OfType<TaskRow>())
                    if (row.Bottom >= 0 && row.Top <= taskFlow.ClientSize.Height) row.RefreshReading(now);
            if (previewCard != null && !previewCard.IsDisposed) previewCard.RefreshReading(now);
        }

        private string FormatDate(DateTime utc)
        {
            return utc.ToLocalTime().ToString("MM.dd  HH:mm", Chinese);
        }
    }
}
