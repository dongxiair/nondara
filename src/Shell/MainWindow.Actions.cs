using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private Dictionary<string, TaskItem> importBefore;
        private Dictionary<string, TaskItem> importAfter;
        private readonly Stack<KeyValuePair<string, WidgetPlacement>> moveHistory = new Stack<KeyValuePair<string, WidgetPlacement>>();

        private void AddTask()
        {
            OpenCenter();
            EditTask(new TaskItem(), true);
        }

        private void OpenTask(string id)
        {
            OpenCenter();
            var task = store.Data.Tasks.FirstOrDefault(item => item.Id == id);
            if (task == null) { SetFlash("该任务已不存在。"); return; }
            if (task.CompletedUtc.HasValue)
            {
                using (var archive = new TaskViewer(task, store.Data)) archive.ShowDialog(this);
                return;
            }
            EditTask(task, false);
        }

        private void EditTask(TaskItem task, bool create)
        {
            using (var editor = new TaskEditor(task, store.Data, create))
            {
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                switch (editor.Command)
                {
                    case "copy":
                        var copy = task.Clone();
                        copy.Id = Guid.NewGuid().ToString("N");
                        copy.Title += "（副本）";
                        copy.CreatedUtc = DateTime.UtcNow;
                        copy.CompletedUtc = copy.DeletedUtc = null;
                        copy.ResetSeries();
                        EditTask(copy, true);
                        break;
                    case "complete": Complete(task.Id); break;
                    case "delete": UpdateTasks("delete", new[] { task.Id }); break;
                    case "restore": UpdateTasks("restore", new[] { task.Id }); break;
                    default:
                        if (!RunAction(delegate
                        {
                            store.Change(data =>
                            {
                                var result = editor.Result;
                                int index = data.Tasks.FindIndex(item => item.Id == task.Id);
                                if (create) data.Tasks.Add(result);
                                else if (index >= 0) data.Tasks[index] = result;
                            });
                        })) return;
                        selectedId = previewId = editor.Result.Id;
                        if (page == "calendar")
                        {
                            selectedDay = editor.Result.DueUtc.ToLocalTime().Date;
                            if (calendarFilter == 2) calendarFilter = 0;
                        }
                        AfterDataChange();
                        SetFlash(create ? "任务已创建。" : "修改已保存。");
                        break;
                }
            }
        }

        private void Batch(string command)
        {
            if (selected.Count == 0) { SetFlash("请先勾选要操作的任务。"); return; }
            UpdateTasks(command, selected.ToArray());
        }

        private void UpdateTasks(string command, string[] ids)
        {
            var targets = new HashSet<string>(ids);
            DateTime now = DateTime.UtcNow;
            if (command == "delete")
            {
                var deleting = store.Data.Tasks.Where(t => targets.Contains(t.Id) && !t.DeletedUtc.HasValue).ToList();
                if (deleting.Count == 0) return;
                string subject = deleting.Count == 1 ? "「" + deleting[0].Title + "」" : "选中的 " + deleting.Count + " 项任务";
                if (!AppPrompt.Confirm(this, "移至回收站？", subject + "可在移入后 30 天内恢复。",
                    "移至回收站", Glyph.Trash, true)) return;
                now = DateTime.UtcNow;
            }
            if (!RunAction(delegate
            {
                if (command == "complete") store.CompleteMany(ids, now);
                else if (command == "delete") store.MoveToTrash(ids, now);
                else store.Change(data =>
                {
                    foreach (TaskItem task in data.Tasks.Where(item => targets.Contains(item.Id)))
                    {
                        if (command == "restore" && task.DeletedUtc.HasValue && now - task.DeletedUtc.Value < TimeSpan.FromDays(30))
                            task.DeletedUtc = null;
                    }
                });
            })) return;
            selected.Clear();
            AfterDataChange();
            if (command == "complete" && companion != null) companion.Celebrate();
            SetFlash(command == "complete" ? "所选任务已归档。" : command == "delete" ? "所选任务已移至回收站。" : "有效的回收站任务已恢复。");
        }

        private void BatchEdit()
        {
            if (selected.Count == 0) { SetFlash("请先勾选要编辑的任务。"); return; }
            using (var dialog = new SimpleDialog("批量编辑 · " + selected.Count + " 项", 445, 287))
            {
                var category = Ui.Catalog(store.Data.Categories, "", "未分类");
                category.Enabled = false;
                var changeCategory = new SwitchBox("修改分类",false);
                changeCategory.CheckedChanged += delegate { category.Enabled = changeCategory.Checked; };
                var levels = Ui.Select(new[] { "保持原值", "P0", "P1", "P2", "P3", "P4", "P5" }, 0);
                dialog.AddField("优先级", levels, 55);
                Ui.Place(dialog, changeCategory, 22, 110, 170, 22);
                Ui.Place(dialog, category, 22, 144, 399, 24);
                var component = Ui.Select(new[] { "保持原值", "显示桌面组件", "隐藏桌面组件" }, 0);
                dialog.AddField("桌面可见性", component, 180);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Mutate(data =>
                {
                    foreach (TaskItem task in data.Tasks.Where(item => selected.Contains(item.Id) && IsOpen(item)))
                    {
                        if (levels.SelectedIndex > 0) task.Priority = levels.SelectedIndex - 1;
                        if (changeCategory.Checked) task.Category = Ui.CatalogValue(category);
                        if (component.SelectedIndex > 0) task.Desktop = component.SelectedIndex == 1;
                    }
                });
            }
        }

        private void ChangePanelTask(string panelId, string taskId, bool add)
        {
            Mutate(data =>
            {
                var panel = data.Panels.FirstOrDefault(p => p.Id == panelId);
                if (panel == null) return;
                if (add && !panel.TaskIds.Contains(taskId)) panel.TaskIds.Add(taskId);
                else if (!add) panel.TaskIds.Remove(taskId);
            });
        }

        private void EditPanel(PanelDefinition existing)
        {
            var panel = existing ?? new PanelDefinition();
            using (var dialog = new SimpleDialog(existing == null ? "新建桌面任务面板" : "编辑桌面任务面板", 556, 574))
            {
                var name = Ui.Input(panel.Name);
                var category = Ui.Catalog(store.Data.Categories, panel.Category, "不限");
                var tag = Ui.Catalog(store.Data.Tags, panel.Tag, "不限");
                var priority = Ui.Select(new[] { "不限", "P0", "P1", "P2", "P3", "P4", "P5" }, panel.Priority + 1);
                var orientation = Ui.Select(new[] { "纵向", "横向", "网格" }, panel.Orientation == "horizontal" ? 1 : panel.Orientation == "grid" ? 2 : 0);
                var hours = new SafeNumber { Minimum = 0, Maximum = 8760, Value = Math.Max(0, Math.Min(8760, panel.MaxHours)), BackColor = Ui.Field, ForeColor = Ui.Ink };
                var tasks = store.Data.Tasks.Where(IsOpen).OrderBy(t => t.DueUtc).ToList();
                var members = new ChoiceList {
                    BackColor = Ui.Field, ForeColor = Ui.Ink, CheckOnClick = true, BorderStyle = BorderStyle.None
                };
                foreach (var task in tasks) members.Items.Add(task.Title, panel.TaskIds.Contains(task.Id));
                dialog.AddField("面板名称", name, 47);
                dialog.AddField("自动收录 · 分类", category, 101);
                dialog.AddField("自动收录 · 标签", tag, 155);
                dialog.AddField("自动收录 · 剩余小时上限（0 表示不限）", hours, 209);
                dialog.AddField("自动收录 · 优先级", priority, 263);
                dialog.AddField("排列方式", orientation, 317);
                dialog.AddField("手动收录 · 勾选任务", members, 371, 121);
                dialog.ValidateChoice = delegate { return name.Text.Trim().Length > 0 ? null : "请输入面板名称。"; };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Mutate(data =>
                {
                    var target = data.Panels.FirstOrDefault(p => p.Id == panel.Id);
                    if (target == null)
                    {
                        target = new PanelDefinition { Id = panel.Id };
                        data.Panels.Add(target);
                    }
                    target.Name = name.Text.Trim();
                    target.Category = Ui.CatalogValue(category);
                    target.Tag = Ui.CatalogValue(tag);
                    target.Priority = priority.SelectedIndex - 1;
                    target.MaxHours = Decimal.ToInt32(hours.Value);
                    target.Orientation = new[] { "vertical", "horizontal", "grid" }[orientation.SelectedIndex];
                    target.TaskIds = members.CheckedIndices.Cast<int>().Select(i => tasks[i].Id).ToList();
                });
            }
        }

        private void SaveLayout()
        {
            using (var dialog = new SimpleDialog("复制当前桌面布局", 450, 164))
            {
                var input = Ui.Input("布局 " + (store.Data.Layouts.Count + 1));
                dialog.AddField("布局名称", input, 52);
                dialog.ValidateChoice = delegate { return String.IsNullOrWhiteSpace(input.Text) ? "请输入布局名称。" : null; };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Mutate(data =>
                {
                    var source = data.Layouts.FirstOrDefault(l => l.Id == data.ActiveLayout);
                    var positions = source == null ? data.Placements : source.Placements;
                    var copy = new LayoutDefinition { Name = input.Text.Trim(), Placements = new Dictionary<string, WidgetPlacement>(positions) };
                    if (source != null) copy.HiddenIds.AddRange(source.HiddenIds);
                    data.Layouts.Add(copy);
                    data.ActiveLayout = copy.Id;
                });
                moveHistory.Clear();
            }
        }

        private void UndoPlacement()
        {
            if (moveHistory.Count == 0) { SetFlash("当前布局暂无可撤销的移动。"); return; }
            var move = moveHistory.Peek();
            if (RunAction(delegate
            {
                store.Change(data =>
                {
                    var layout = data.Layouts.FirstOrDefault(l => l.Id == data.ActiveLayout);
                    var positions = layout == null ? data.Placements : layout.Placements;
                    if (move.Value == null) positions.Remove(move.Key);
                    else positions[move.Key] = move.Value;
                });
            }))
            {
                moveHistory.Pop();
                AfterDataChange();
            }
        }

        private void CreateBackup()
        {
            string path = null;
            if (RunAction(delegate { path = store.Backup(store.Data.BackupFolder); }))
            {
                SetFlash(String.IsNullOrWhiteSpace(store.BackupStatus) ? "已创建并校验备份。" : store.BackupStatus);
                AppPrompt.Info(this, "备份完成", path + "\n" + store.BackupStatus, Glyph.Check);
            }
        }

        private void RestoreBackup()
        {
            using (var picker = new OpenFileDialog { Filter = Brand.Name + " ZIP 备份 (*.zip)|*.zip" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                AppData backup = null;
                if (!RunAction(delegate { backup = store.PreviewBackup(picker.FileName); })) return;
                using (var dialog = new SimpleDialog("备份已通过校验", 508, 375))
                {
                    var scope = Ui.Select(new[] { "恢复选中任务", "全量恢复（含日记、账目、课程与设置）" }, 0);
                    dialog.AddField("恢复范围", scope, 54);
                    var tasks = new ChoiceList { BackColor = Ui.Field, ForeColor = Ui.Ink, CheckOnClick = true, BorderStyle = BorderStyle.None };
                    var locked = new HashSet<string>(store.Data.Tasks.Where(t => t.CompletedUtc.HasValue).Select(t => t.Id));
                    var eligible = backup.Tasks.Where(t => !locked.Contains(t.Id)).ToList();
                    foreach (TaskItem task in eligible) tasks.Items.Add(task.Title);
                    dialog.AddField("可恢复任务 · " + eligible.Count + " 项", tasks, 111, 169);
                    scope.SelectedIndexChanged += delegate { tasks.Enabled = scope.SelectedIndex == 0; };
                    dialog.ValidateChoice = delegate { return scope.SelectedIndex == 1 || tasks.CheckedItems.Count > 0 ? null : "请选择要恢复的任务。"; };
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    bool full = scope.SelectedIndex == 1;
                    IEnumerable<string> ids = tasks.CheckedIndices.Cast<int>().Select(i => eligible[i].Id).ToList();
                    if (!AppPrompt.Confirm(this, full ? "恢复全部数据？" : "恢复选中的任务？",
                        full ? "未央会先备份当前数据，再用备份文件替换全部数据。备份中有 " + backup.Journal.Count + " 篇日记、" +
                            backup.Ledger.Count + " 笔账目。" :
                        "未央会先备份当前数据。已有的同一任务将替换为备份版本。",
                        full ? "恢复全部" : "恢复任务", Glyph.Archive, true)) return;
                    if (RunAction(delegate { if (full) store.Restore(picker.FileName); else store.Restore(picker.FileName, ids); }))
                    {
                        AfterDataChange();
                        SetFlash("备份已恢复。");
                    }
                }
            }
        }

        private void ImportTasks()
        {
            using (var file = new OpenFileDialog { Filter = ExchangeFilter })
            {
                if (file.ShowDialog(this) != DialogResult.OK) return;
                List<TaskItem> incoming = null;
                if (!RunAction(delegate { incoming = DataExchange.Read(file.FileName); })) return;
                var existing = store.Data.Tasks.ToList();
                int archived = incoming.RemoveAll(item =>
                {
                    var match = FindDuplicate(existing, item);
                    return match != null && match.CompletedUtc.HasValue;
                });
                if (incoming.Count == 0) { SetFlash(archived > 0 ? "重复任务已归档，未覆盖。" : "没有可导入的任务。"); return; }
                using (var dialog = new SimpleDialog("导入预览 · " + incoming.Count + " 项", 652, 432))
                {
                    var duplicates = Ui.Select(new[] { "跳过重复任务", "更新重复任务" }, 0);
                    dialog.AddField("重复规则 · 优先按标识，再按名称与截止时间", duplicates, 51);
                    var list = new ChoiceList { BackColor = Ui.Field, ForeColor = Ui.Ink, CheckOnClick = true, BorderStyle = BorderStyle.None };
                    foreach (var task in incoming)
                    {
                        var match = FindDuplicate(existing, task);
                        bool duplicate = match != null;
                        list.Items.Add((duplicate ? "重复 · " : "新增 · ") + task.Title + "   " + FormatDate(task.DueUtc), true);
                    }
                    dialog.AddField("勾选要导入的记录", list, 111, 235);
                    dialog.ValidateChoice = delegate { return list.CheckedItems.Count > 0 ? null : "请勾选至少一条记录。"; };
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    var before = new Dictionary<string, TaskItem>();
                    var after = new HashSet<string>();
                    if (!RunAction(delegate
                    {
                        store.Change(data =>
                        {
                            foreach (int index in list.CheckedIndices)
                            {
                                var task = incoming[index].Clone();
                                var original = FindDuplicate(data.Tasks, task);
                                if (original != null)
                                {
                                    if (duplicates.SelectedIndex == 0 || original.CompletedUtc.HasValue) continue;
                                    task.Id = original.Id;
                                    if (!before.ContainsKey(original.Id)) before[original.Id] = original.Clone();
                                    task.CreatedUtc = original.CreatedUtc;
                                    task.CompletedUtc = original.CompletedUtc;
                                    task.DeletedUtc = original.DeletedUtc;
                                    data.Tasks[data.Tasks.IndexOf(original)] = task;
                                }
                                else
                                {
                                    if (String.IsNullOrWhiteSpace(task.Id)) task.Id = Guid.NewGuid().ToString("N");
                                    before[task.Id] = null;
                                    data.Tasks.Add(task);
                                }
                                after.Add(task.Id);
                            }
                        });
                    })) return;
                    importBefore = before;
                    // The shared catalog can normalize imported tag spelling during commit.
                    importAfter = store.Data.Tasks.Where(t => after.Contains(t.Id))
                        .ToDictionary(t => t.Id, t => t.Clone());
                    AfterDataChange();
                    SetFlash("导入 " + after.Count + " 项" + (archived > 0 ? "，已跳过 " + archived + " 项归档任务" : "") + "。");
                }
            }
        }

        private static TaskItem FindDuplicate(IEnumerable<TaskItem> items, TaskItem task)
        {
            return items.FirstOrDefault(item => item.Id == task.Id) ??
                items.FirstOrDefault(item => item.Title.Equals(task.Title, StringComparison.CurrentCultureIgnoreCase) && item.DueUtc == task.DueUtc);
        }

        private void UndoImport()
        {
            if (importAfter == null || importAfter.Count == 0) { SetFlash("本次运行暂无可撤销的导入。"); return; }
            int changes = 0;
            if (!RunAction(() => changes = store.UndoImported(importBefore, importAfter))) return;
            int total = importAfter.Count;
            importAfter = null;
            importBefore = null;
            AfterDataChange();
            SetFlash("已撤销 " + changes + " 项" + (changes < total ? "，保留导入后已变更的任务。" : "。"));
        }

        private const string ExchangeFilter = "CSV 表格 (*.csv)|*.csv|" + Brand.Name + " JSON 文件 (*.json)|*.json|Excel 工作簿 (*.xlsx)|*.xlsx|iCalendar 日程 (*.ics)|*.ics";

        private void ExportTasks()
        {
            using (var dialog = new SimpleDialog("导出任务", 443, 183))
            {
                var scope = Ui.Select(new[] { "全部未删除任务", "仅未完成", "仅归档任务" }, 0);
                dialog.AddField("导出范围", scope, 50);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                using (var file = new SaveFileDialog { Filter = ExchangeFilter, FileName = Brand.EnglishName + "-tasks" })
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    var tasks = store.Data.Tasks.Where(t => !t.DeletedUtc.HasValue &&
                        (scope.SelectedIndex == 0 || (scope.SelectedIndex == 1 && !t.CompletedUtc.HasValue) ||
                        (scope.SelectedIndex == 2 && t.CompletedUtc.HasValue)));
                    if (RunAction(delegate { DataExchange.Write(file.FileName, tasks); }))
                        SetFlash("已导出任务 · " + Path.GetFileName(file.FileName));
                }
            }
        }

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static string StartupCommand(string directory, string root)
        {
            string command = "\"" + Application.ExecutablePath + "\" --background";
            string path = Store.ResolveDirectory(root, directory);
            if (path == Store.DefaultDirectory(root)) return command;
            return command + " --data \"" + (path.EndsWith("\\") ? path + "\\" : path) + "\"";
        }

        internal static void RepairAutostart(Store store, string root)
        {
            // Only repair a previously opted-in command generated by this exact executable.
            // A standalone copy must not take over a different installation's startup entry.
            try
            {
                string expected = StartupCommand(store.DirectoryPath, root) + " --data \"" + Store.LegacyDirectory(root) + "\"";
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (key == null || !String.Equals(key.GetValue(Brand.EnglishName) as string, expected, StringComparison.OrdinalIgnoreCase)) return;
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null && String.Equals(key.GetValue(Brand.EnglishName) as string, expected, StringComparison.OrdinalIgnoreCase))
                        key.SetValue(Brand.EnglishName, StartupCommand(store.DirectoryPath, root));
            }
            catch (UnauthorizedAccessException error) { store.Log(error); }
            catch (System.Security.SecurityException error) { store.Log(error); }
            catch (IOException error) { store.Log(error); }
        }

        private void ToggleAutostart()
        {
            if (RunAction(delegate
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key.GetValue(Brand.EnglishName) != null || key.GetValue("NotYet") != null)
                    {
                        key.DeleteValue(Brand.EnglishName,false);
                        key.DeleteValue("NotYet",false);
                    }
                    else key.SetValue(Brand.EnglishName, StartupCommand(store.DirectoryPath,
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
                }
            })) Render();
        }

        private static bool IsAutostart()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && (key.GetValue(Brand.EnglishName) != null || key.GetValue("NotYet") != null);
        }
    }

    internal sealed class SimpleDialog : Form
    {
        private readonly Label error;
        private readonly Button ok;
        internal Func<string> ValidateChoice { get; set; }
        internal void ClearValidation() { error.Text = ""; }
        internal void ShowValidation(string message) { error.Text = message; }

        internal SimpleDialog(string title, int width, int height, int headerSpace = 0)
        {
            Text = title;
            ClientSize = Ui.DeviceSize(width, height);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Ui.Back;
            ForeColor = Ui.Ink;
            Font = Ui.Font(9);
            HandleCreated += delegate { Ui.StyleTitleBar(this); };
            Load += delegate
            {
                if (Owner != null) Icon = Owner.Icon;
                var area = Screen.FromControl(Owner ?? this).WorkingArea;
                if (Height > area.Height || Width > area.Width)
                {
                    AutoScroll = true;
                    AutoScrollMinSize = ClientSize;
                    Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
                }
            };
            AutoScaleMode = AutoScaleMode.None;
            var heading = Ui.Text(title, 12, Ui.Ink, true);
            heading.Font = Ui.Typeface(TextRole.Section);
            Ui.Place(this, heading, 21, 9, width - 42 - headerSpace, 33);
            error = Ui.Text("", 8, Ui.Red);
            Ui.Place(this, error, 21, height - 58, width - 42, 20);
            ok = Ui.Button("确定", delegate
            {
                if (ValidateChoice != null)
                {
                    error.Text = ValidateChoice() ?? "";
                    if (error.Text.Length > 0) return;
                }
                DialogResult = DialogResult.OK;
            }, true);
            var cancel = Ui.Button("取消", delegate { DialogResult = DialogResult.Cancel; });
            AcceptButton = ok;
            CancelButton = cancel;
            Ui.Place(this, ok, width - 108, height - 40, 86, 30);
            Ui.Place(this, cancel, width - 203, height - 40, 86, 30);
        }

        internal void AddField(string label, Control input, int y, int height = 27)
        {
            Ui.Place(this, Ui.Text(label, 8.5f, Ui.Muted), 22, y, Ui.Units(ClientSize.Width) - 44, 20);
            input.AccessibleName = label;
            if (input is TextBox || input is SafeNumber || input is ListBox)
                Ui.RoundField(this, input, 22, y + 22, Ui.Units(ClientSize.Width) - 44, Math.Max(30,height));
            else Ui.Place(this, input, 22, y + 22, Ui.Units(ClientSize.Width) - 44, height);
        }
    }
}
