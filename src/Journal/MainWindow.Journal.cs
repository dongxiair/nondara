using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace nondara
{
    internal sealed partial class MainWindow
    {
        private DateTime? journalDay;
        private string journalQuery = "", journalId;

        private static void EmptyPanel(Panel panel)
        {
            panel.AutoScrollPosition = Point.Empty;
            foreach (Control child in panel.Controls.Cast<Control>().ToArray()) child.Dispose();
        }

        private static Panel NotebookIndex(Control host, int x, int y, int width, int height)
        {
            var index = Ui.Panel(Ui.Back);
            index.AutoScroll = true;
            Ui.MatchScrollBar(index);
            Ui.Place(host,index,x,y,width,height);
            return index;
        }

        private static ActionButton NotebookAction(Control parent, string text, string name, Glyph symbol, int x, int y, int width, Action action)
        {
            var button = new ActionButton(text,ButtonStyle.Quiet,symbol) {
                ForeColor = symbol == Glyph.Trash ? Ui.Red : Ui.Muted, AccessibleName = name
            };
            button.Click += delegate { action(); };
            Ui.Place(parent,button,x,y,width,35);
            return button;
        }

        private static TextBox JournalText(string text, bool readOnly)
        {
            var input = new TextBox {
                Multiline = true, AcceptsReturn = true, WordWrap = true, ScrollBars = readOnly ? ScrollBars.None : ScrollBars.Vertical,
                MaxLength = JournalEntry.BodyLimit, ReadOnly = readOnly, BorderStyle = BorderStyle.None,
                BackColor = Ui.Surface, ForeColor = Ui.Ink, Font = Ui.Pixels(18),
                AccessibleName = "日记正文", Text = text
            };
            Ui.MatchScrollBar(input);
            return input;
        }

        private void RenderJournal(int width)
        {
            Heading("日记", null, width);
            var day = new ActionButton(journalDay.HasValue ? journalDay.Value.ToString("yyyy.MM.dd") : "全部日期",
                ButtonStyle.Normal, Glyph.Calendar) { AccessibleName = "按日期查找日记" };
            day.Click += delegate
            {
                var choice = PickDay(this, journalDay ?? DateTime.Today, "日记日期", false);
                if (!choice.HasValue) return;
                journalDay = choice.Value;
                Render();
            };
            Ui.Place(main, day, 185, 26, 155, 38);
            if (journalDay.HasValue)
                NotebookAction(main, "全部日期", "清除日期筛选", Glyph.Close, 348, 27, 112,
                    delegate { journalDay = null; Render(); });
            var write = Ui.Button("写日记", () => EditJournal(null), true);
            write.Symbol = Glyph.Edit;
            Ui.Place(main,write,width-94,24,126,43);

            int rail = Math.Min(324, Math.Max(223, width*30/100));
            int height = Ui.Units(main.Height)-131;
            int paperWidth = width-rail-18;
            var index = NotebookIndex(main,32,144,rail,height-53);
            var paper = new SurfacePanel(Ui.Surface,15);
            Ui.Place(main,paper,32+rail+18,91,paperWidth,height);

            Action<JournalEntry> read = entry =>
            {
                journalId = entry == null ? null : entry.Id;
                foreach (var link in index.Controls.OfType<NotebookLink>()) link.Pick(link.Key == journalId);
                paper.SuspendLayout();
                EmptyPanel(paper);
                if (entry == null)
                {
                    string message = store.Data.Journal.Count == 0 ? "还没有日记" : "没有匹配的日记";
                    var label = Ui.Text(message, 14, Ui.Ink, true);
                    label.TextAlign = ContentAlignment.MiddleCenter;
                    Ui.Place(paper, label, 14, height/2-52, paperWidth-28, 40);
                    bool reset = journalDay.HasValue || !String.IsNullOrWhiteSpace(journalQuery);
                    var action = Ui.Button(reset ? "清除筛选" : "写第一篇", delegate
                    {
                        if (reset) { journalDay = null; journalQuery = ""; Render(); }
                        else EditJournal(null);
                    });
                    Ui.Place(paper, action, paperWidth/2-58,height/2+9,116,39);
                }
                else
                {
                    var date = Ui.Text(entry.Date.ToString("yyyy.MM.dd   dddd",Chinese),9,Ui.Accent,true);
                    Ui.Place(paper,date,25,17,paperWidth-202,32);
                    NotebookAction(paper,"编辑","编辑日记",Glyph.Edit,paperWidth-174,16,80,() => EditJournal(entry));
                    NotebookAction(paper,"删除","删除日记",Glyph.Trash,paperWidth-94,16,78,() => DeleteJournal(entry));
                    int top = 65;
                    if (entry.Title.Length > 0)
                    {
                        var title = Ui.Text(entry.Title,15,Ui.Ink,true);
                        title.Font = Ui.Pixels(24,FontStyle.Bold);
                        title.TextAlign = ContentAlignment.MiddleLeft;
                        int lines = Math.Min(3,1+TextRenderer.MeasureText(entry.Title,title.Font).Width/Ui.Px(paperWidth-56));
                        Ui.Place(paper,title,24,top,paperWidth-48,lines*35);
                        top += lines*35+11;
                    }
                    Ui.Place(paper,Ui.Panel(Ui.Border),26,top,paperWidth-52,1);
                    var body = JournalText(entry.Body,true);
                    Ui.Place(paper,body,26,top+23,paperWidth-45,height-top-50);
                    int linesNeeded = body.GetLineFromCharIndex(body.TextLength)+1;
                    if (linesNeeded*body.Font.Height + 4 > body.Height) body.ScrollBars = ScrollBars.Vertical;
                    body.Select(0,0);
                }
                paper.ResumeLayout();
            };

            Action load = delegate
            {
                string term = journalQuery.Trim();
                var entries = store.Data.Journal.AsEnumerable().Reverse()
                    .Where(e => (!journalDay.HasValue || e.Date == journalDay.Value) && e.Matches(term))
                    .OrderByDescending(e => e.Day,StringComparer.Ordinal).ToList();
                var current = entries.Find(e => e.Id == journalId) ?? entries.FirstOrDefault();
                EmptyPanel(index);
                index.SuspendLayout();
                int y = 0;
                int w = rail - (entries.Count*78 > height-53 ? Ui.ScrollWidth+5 : 0);
                NotebookLink active = null;
                foreach (var entry in entries)
                {
                    string text = entry.Title;
                    if (text.Length == 0)
                    {
                        string body = entry.Body.TrimStart();
                        text = body.Substring(0,Math.Min(body.Length,72)).Replace('\r',' ').Replace('\n',' ');
                    }
                    var link = new NotebookLink(entry.Id,text,entry.Date.ToString("yyyy.MM.dd   ddd",Chinese),entry==current);
                    if (entry == current) active = link;
                    link.Click += delegate { read(entry); };
                    Ui.Place(index,link,0,y,w,73);
                    y += 78;
                }
                index.ResumeLayout();
                if (active != null) index.ScrollControlIntoView(active);
                read(current);
            };
            AddSearchField(32,91,rail,journalQuery, text => { journalQuery = text; load(); },label:"搜索日记");
            load();
        }

        private void EditJournal(JournalEntry original)
        {
            bool create = original == null;
            var draft = create ? new JournalEntry { Date = journalDay ?? DateTime.Today } : original.Copy();
            using (var dialog = new SimpleDialog(create ? "写日记" : "编辑日记", 646, 560, 185))
            {
                var date = new ActionButton(draft.Day, ButtonStyle.Normal, Glyph.Calendar) { AccessibleName = "日记日期" };
                date.Click += delegate
                {
                    var chosen = PickDay(dialog, draft.Date, "日记日期", false);
                    if (chosen.HasValue) { draft.Date = chosen.Value; date.Text = draft.Day; }
                };
                Ui.Place(dialog,date,458,8,166,37);
                var title = Ui.Input(draft.Title);
                title.MaxLength = JournalEntry.TitleLimit;
                dialog.AddField("标题（选填）",title,53,40);
                var paper = new SurfacePanel(Ui.Surface,10);
                Ui.Place(dialog,paper,22,132,602,361);
                var body = JournalText(draft.Body,false);
                Ui.Place(paper,body,16,15,577,329);
                paper.TrackFocus(body);
                string startDay = draft.Day, startText = body.Text;
                var words = Ui.Text("",8.5f,Ui.Dim);
                Ui.Place(dialog,words,22,518,165,30);
                Action update = delegate
                {
                    words.Text = body.Text.Count(c => !Char.IsWhiteSpace(c) && !Char.IsLowSurrogate(c))+" 字";
                    dialog.ClearValidation();
                };
                update();
                body.TextChanged += delegate { update(); };
                title.KeyDown += (s,e) => { if (e.KeyCode == Keys.Enter) { body.Focus(); e.SuppressKeyPress = true; } };
                dialog.Shown += delegate { body.Focus(); body.Select(body.TextLength,0); };
                var save = (Button)dialog.AcceptButton;
                save.Text = "保存";
                dialog.KeyPreview = true;
                dialog.KeyDown += (s,e) =>
                {
                    if (e.KeyData != (Keys.Control | Keys.S)) return;
                    e.SuppressKeyPress = true;
                    save.PerformClick();
                };
                dialog.ValidateChoice = delegate
                {
                    if (String.IsNullOrWhiteSpace(body.Text)) { body.Focus(); return "请填写日记正文。"; }
                    draft.Title = title.Text.Trim();
                    draft.Body = body.Text;
                    return RunAction(() => store.SaveJournal(draft,create)) ? null : "日记未保存。";
                };
                dialog.FormClosing += (s,e) =>
                {
                    if (dialog.DialogResult == DialogResult.OK || e.CloseReason == CloseReason.WindowsShutDown) return;
                    if (body.Text == startText && title.Text == (create ? "" : original.Title) && draft.Day == startDay) return;
                    if (!AppPrompt.Confirm(dialog,"放弃修改？","尚未保存的日记内容将丢失。","放弃修改",Glyph.Alert,true))
                        e.Cancel = true;
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                journalId = draft.Id;
                if (journalDay.HasValue) journalDay = draft.Date;
                if (!draft.Matches(journalQuery.Trim())) journalQuery = "";
                Render();
            }
        }

        private void DeleteJournal(JournalEntry entry)
        {
            if (!AppPrompt.Confirm(this,"删除这篇日记？",entry.Day+"   "+entry.Title+"\r\n删除后无法恢复。","删除",Glyph.Trash,true)) return;
            if (RunAction(() => store.Change(d => d.Journal.RemoveAll(e => e.Id == entry.Id)))) Render();
        }
    }
}
