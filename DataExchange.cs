using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace nondara
{
    public static class DataExchange
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string[] Headers = {
            "Id", "Title", "DueUtc", "StartUtc", "Category", "Priority", "Tags", "Notes", "Type", "Links", "Subtasks",
            "Repeat", "RepeatTrigger", "Desktop", "Unit", "CreatedUtc", "CompletedUtc", "DeletedUtc"
        };

        public static List<TaskItem> Read(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".xlsx") return ReadWorkbook(path);
            string content;
            using (var file = File.OpenRead(path))
            {
                if (file.Length > 64 * 1024 * 1024) throw new InvalidDataException("导入文件过大。");
                using (var reader = new StreamReader(file, Utf8)) content = reader.ReadToEnd();
            }
            switch (extension)
            {
                case ".json": return ReadJson(content);
                case ".csv": return ReadTable(ParseCsv(content), 0, true);
                case ".ics": return ReadCalendar(content);
                default: throw new InvalidDataException("请选择 CSV、JSON、ICS 或 XLSX 文件。");
            }
        }

        public static void Write(string path, IEnumerable<TaskItem> tasks)
        {
            var records = tasks.ToList();
            path = Path.GetFullPath(path);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".json": File.WriteAllText(temporary, Store.Json().Serialize(records), Utf8); break;
                    case ".csv": WriteCsv(temporary, records); break;
                    case ".ics": WriteCalendar(temporary, records); break;
                    case ".xlsx": WriteWorkbook(temporary, records); break;
                    default: throw new InvalidDataException("请选择 CSV、JSON、ICS 或 XLSX 文件。");
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static List<TaskItem> ReadJson(string content)
        {
            var json = Store.Json();
            var rows = json.DeserializeObject(content) as IList;
            if (rows == null) throw new InvalidDataException("JSON 文件应包含任务数组。");
            var tasks = new List<TaskItem>();
            foreach (object value in rows)
            {
                try
                {
                    var row = value as IDictionary<string, object>;
                    if (row == null) throw new FormatException("任务应为 JSON 对象。");
                    var fields = new Dictionary<string, object>(row, StringComparer.OrdinalIgnoreCase);
                    if (!fields.ContainsKey("Title") || !fields.ContainsKey("DueUtc") || fields["DueUtc"] == null)
                        throw new FormatException("缺少任务名称或截止时间。");
                    foreach (string key in new[] { "DueUtc", "StartUtc", "CreatedUtc", "CompletedUtc", "DeletedUtc", "SeriesAnchorUtc" })
                    {
                        object date;
                        if (fields.TryGetValue(key, out date) && date is string) fields[key] = ParseDate((string)date, 0);
                    }
                    var task = json.ConvertToType<TaskItem>(fields);
                    if (!fields.ContainsKey("StartUtc")) task.StartUtc = Earlier(task.CreatedUtc, task.DueUtc);
                    Validate(task);
                    tasks.Add(task);
                }
                catch (Exception exception) { throw RowError(tasks.Count + 1, exception); }
            }
            return tasks;
        }

        private static void WriteCsv(string path, List<TaskItem> records)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true, true)))
            {
                writer.WriteLine(String.Join(",", Headers));
                foreach (var task in records) writer.WriteLine(String.Join(",", Cells(task).Select(EscapeCsv)));
            }
        }

        private static string EscapeCsv(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            if (NeedsCsvLiteralPrefix(value)) value = "'" + value;
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static bool NeedsCsvLiteralPrefix(string value)
        {
            string trimmed = value.TrimStart().TrimStart('\'');
            return trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0;
        }

        internal static List<List<string>> ParseCsv(string content)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool inside = false;
            bool closed = false;
            for (int index = 0; index < content.Length; index++)
            {
                char next = content[index];
                if (inside)
                {
                    if (next == '"' && index + 1 < content.Length && content[index + 1] == '"')
                    {
                        cell.Append('"');
                        index++;
                    }
                    else if (next == '"') { inside = false; closed = true; }
                    else cell.Append(next);
                    continue;
                }
                if (next == ',' || next == '\r' || next == '\n')
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                    closed = false;
                    if (next == ',') continue;
                    if (next == '\r' && index + 1 < content.Length && content[index + 1] == '\n') index++;
                    rows.Add(row);
                    row = new List<string>();
                }
                else if (next == '"' && cell.Length == 0 && !closed) inside = true;
                else if (closed || next == '"') throw new InvalidDataException("CSV 第 " + (rows.Count + 1) + " 行引号无效。");
                else cell.Append(next);
            }
            if (inside) throw new InvalidDataException("CSV 第 " + (rows.Count + 1) + " 行缺少结束引号。");
            if (row.Count != 0 || cell.Length != 0 || closed)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }

        private static string[] Cells(TaskItem task)
        {
            return new[]
            {
                task.Id, task.Title, Iso(task.DueUtc), Iso(task.StartUtc), task.Category, task.Priority.ToString(Invariant),
                task.Tags, task.Notes, task.Type, task.Links, task.Subtasks, task.Repeat, task.RepeatTrigger, task.Desktop.ToString(),
                task.Unit, Iso(task.CreatedUtc), Iso(task.CompletedUtc), Iso(task.DeletedUtc)
            };
        }

        private static string Iso(DateTime? date) { return date.HasValue ? date.Value.ToString("o", Invariant) : ""; }

        private static List<TaskItem> ReadTable(List<List<string>> rows, int dateOffset, bool csv = false)
        {
            if (rows.Count == 0) throw new InvalidDataException("导入文件没有表头。");
            bool restoreCsvLiterals = csv && rows[0].SequenceEqual(Headers);
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < rows[0].Count; index++)
            {
                string header = MapHeader(rows[0][index].Trim());
                if (!String.IsNullOrEmpty(header) && !columns.ContainsKey(header)) columns.Add(header, index);
            }
            if (!columns.ContainsKey("Title") || !columns.ContainsKey("DueUtc"))
                throw new InvalidDataException("表头应包含 Title（任务名称）与 DueUtc（截止时间）。");
            var tasks = new List<TaskItem>();
            for (int index = 1; index < rows.Count; index++)
            {
                var row = rows[index];
                if (row.All(String.IsNullOrWhiteSpace)) continue;
                try
                {
                    Func<string, string> get = name =>
                    {
                        string value = ReadCell(row, columns, name);
                        if (restoreCsvLiterals && value.Length > 1 && value[0] == '\'' && NeedsCsvLiteralPrefix(value.Substring(1)))
                            return value.Substring(1);
                        return value;
                    };
                    DateTime due = ParseDate(get("DueUtc"), dateOffset);
                    DateTime created = OptionalDate(get("CreatedUtc"), dateOffset) ?? DateTime.UtcNow;
                    var task = new TaskItem
                    {
                        Title = get("Title"), DueUtc = due, StartUtc = OptionalDate(get("StartUtc"), dateOffset) ?? Earlier(created, due),
                        CreatedUtc = created, Category = get("Category"), Priority = ParsePriority(get("Priority")), Tags = get("Tags"),
                        Notes = get("Notes"), Type = Default(get("Type"), "deadline"), Links = get("Links"), Subtasks = get("Subtasks"),
                        Repeat = Default(get("Repeat"), "none"), RepeatTrigger = Default(get("RepeatTrigger"), "complete"),
                        Desktop = ParseDesktop(get("Desktop")), Unit = Default(get("Unit"), "auto"),
                        CompletedUtc = OptionalDate(get("CompletedUtc"), dateOffset), DeletedUtc = OptionalDate(get("DeletedUtc"), dateOffset)
                    };
                    string id = get("Id");
                    if (!String.IsNullOrWhiteSpace(id)) task.Id = id;
                    Validate(task);
                    tasks.Add(task);
                }
                catch (Exception exception) { throw RowError(index + 1, exception); }
            }
            return tasks;
        }

        private static string ReadCell(List<string> row, Dictionary<string, int> columns, string name)
        {
            int index;
            return columns.TryGetValue(name, out index) && index < row.Count ? row[index] : "";
        }

        private static string MapHeader(string header)
        {
            switch (header.ToLowerInvariant())
            {
                case "名称": case "任务名称": case "任务名": case "标题": case "name": return "Title";
                case "截止": case "截止时间": case "截止日期": case "due": case "deadline": return "DueUtc";
                case "开始": case "开始时间": case "开始日期": case "start": return "StartUtc";
                case "分类": case "类别": return "Category";
                case "优先级": return "Priority";
                case "标签": return "Tags";
                case "备注": return "Notes";
                case "类型": return "Type";
                case "链接": return "Links";
                case "子任务": return "Subtasks";
                default: return header;
            }
        }

        private static string Default(string value, string fallback) { return String.IsNullOrWhiteSpace(value) ? fallback : value.Trim(); }
        private static DateTime Earlier(DateTime a, DateTime b) { return a < b ? a : b; }

        private static bool ParseDesktop(string value)
        {
            switch (value.Trim().ToLowerInvariant())
            {
                case "false": case "0": case "否": return false;
                case "true": case "1": case "是": case "": return true;
                default: throw new FormatException("桌面显示应为 True 或 False。");
            }
        }

        private static int ParsePriority(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return 2;
            int priority;
            if (!Int32.TryParse(value.Trim().TrimStart('p', 'P'), NumberStyles.Integer, Invariant, out priority) || priority < 0 || priority > 5)
                throw new FormatException("优先级应为 P0 至 P5。");
            return priority;
        }

        private static DateTime? OptionalDate(string value, int dateOffset)
        {
            return String.IsNullOrWhiteSpace(value) ? (DateTime?)null : ParseDate(value, dateOffset);
        }

        private static DateTime ParseDate(string value, int dateOffset)
        {
            DateTimeOffset date;
            if (DateTimeOffset.TryParse(value, Invariant, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date) ||
                DateTimeOffset.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date))
                return date.UtcDateTime;
            double serial;
            if (Double.TryParse(value, NumberStyles.Float, Invariant, out serial) && serial >= 0 && serial < 2950000)
                return DateTime.FromOADate(serial + dateOffset).ToUniversalTime();
            throw new FormatException("无效日期“" + value + "”。");
        }

        private static void Validate(TaskItem task)
        {
            if (String.IsNullOrWhiteSpace(task.Title)) throw new FormatException("任务名称不能为空。");
            if (String.IsNullOrWhiteSpace(task.Id)) throw new FormatException("任务标识不能为空。");
            if (task.StartUtc > task.DueUtc || task.DueUtc == default(DateTime))
                throw new FormatException("任务需要有效截止时间，开始时间须早于或等于截止时间。");
            if (task.Priority < 0 || task.Priority > 5) throw new FormatException("优先级应为 P0 至 P5。");
        }

        private static InvalidDataException RowError(int number, Exception exception)
        {
            return new InvalidDataException("第 " + number + " 条记录：" + exception.Message, exception);
        }

        private static List<TaskItem> ReadCalendar(string content)
        {
            var rows = new List<string>();
            using (var reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (rows.Count > 0 && line.Length > 0 && (line[0] == ' ' || line[0] == '\t')) rows[rows.Count - 1] += line.Substring(1);
                    else rows.Add(line);
                }
            }
            var tasks = new List<TaskItem>();
            Dictionary<string, string> fields = null;
            int depth = 0;
            bool isEvent = false;
            foreach (string row in rows)
            {
                if (row.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase) || row.Equals("BEGIN:VTODO", StringComparison.OrdinalIgnoreCase))
                {
                    fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    isEvent = row.EndsWith("VEVENT", StringComparison.OrdinalIgnoreCase);
                    depth = 1;
                }
                else if (fields != null && row.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) depth++;
                else if (fields != null && row.StartsWith("END:", StringComparison.OrdinalIgnoreCase))
                {
                    if (--depth != 0) continue;
                    try { tasks.Add(CalendarTask(fields, isEvent)); }
                    catch (Exception exception) { throw RowError(tasks.Count + 1, exception); }
                    fields = null;
                }
                else if (fields != null && depth == 1)
                {
                    int separator = row.IndexOf(':');
                    if (separator < 1) continue;
                    string[] key = row.Substring(0, separator).Split(';');
                    fields[key[0]] = row.Substring(separator + 1);
                    foreach (string parameter in key.Skip(1))
                        if (parameter.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase))
                            fields[key[0] + "-TZID"] = parameter.Substring(5).Trim('"');
                }
            }
            if (fields != null || !rows.Any(line => line.Equals("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("iCalendar 文件不完整或格式无效。");
            return tasks;
        }

        private static TaskItem CalendarTask(Dictionary<string, string> fields, bool isEvent)
        {
            Func<string, string> get = key => { string value; return fields.TryGetValue(key, out value) ? value : ""; };
            DateTime? start = CalendarDate(get("DTSTART"), get("DTSTART-TZID"));
            DateTime? due = CalendarDate(get("DUE"), get("DUE-TZID")) ?? CalendarDate(get("DTEND"), get("DTEND-TZID")) ?? start;
            if (!due.HasValue) throw new FormatException("日历任务需要 DUE、DTEND 或 DTSTART 时间。");
            DateTime created = CalendarDate(get("CREATED"), get("CREATED-TZID")) ?? DateTime.UtcNow;
            var task = new TaskItem {
                Title = DecodeCalendarText(get("SUMMARY")), Notes = DecodeCalendarText(get("DESCRIPTION")),
                Category = DecodeCalendarText(get("CATEGORIES")), Links = DecodeCalendarText(get("URL")),
                DueUtc = due.Value, StartUtc = start ?? Earlier(created, due.Value), CreatedUtc = created,
                Type = isEvent ? "event" : "deadline", CompletedUtc = CalendarDate(get("COMPLETED"), get("COMPLETED-TZID"))
            };
            int priority;
            if (Int32.TryParse(get("PRIORITY"), NumberStyles.Integer, Invariant, out priority) && priority >= 1 && priority <= 9)
                task.Priority = (priority - 1) / 2;
            if (get("X-NONDARA-PRIORITY") == "5" || get("X-NOTYET-PRIORITY") == "5") task.Priority = 5;
            string uid = DecodeCalendarText(get("UID"));
            if (!String.IsNullOrWhiteSpace(uid)) task.Id = uid;
            Validate(task);
            return task;
        }

        private static DateTime? CalendarDate(string value, string zone)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            DateTime parsed;
            if (DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", Invariant, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed)) return parsed;
            if (!DateTime.TryParseExact(value, new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd" }, Invariant, DateTimeStyles.None, out parsed))
                throw new FormatException("无效的 iCalendar 日期“" + value + "”。");
            if (String.IsNullOrWhiteSpace(zone)) return parsed.ToUniversalTime();
            if (zone == "Asia/Shanghai") zone = "China Standard Time";
            return TimeZoneInfo.ConvertTimeToUtc(parsed, TimeZoneInfo.FindSystemTimeZoneById(zone));
        }

        private static string DecodeCalendarText(string value)
        {
            var result = new StringBuilder();
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (character == '\\' && index + 1 < value.Length)
                {
                    character = value[++index];
                    if (character == 'n' || character == 'N') character = '\n';
                }
                result.Append(character);
            }
            return result.ToString();
        }

        private static string EncodeCalendarText(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace(",", "\\,").Replace(";", "\\;")
                .Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
        }

        private static void WriteCalendar(string path, List<TaskItem> tasks)
        {
            using (var writer = new StreamWriter(path, false, Utf8))
            {
                writer.NewLine = "\r\n";
                writer.WriteLine("BEGIN:VCALENDAR");
                writer.WriteLine("VERSION:2.0");
                writer.WriteLine("PRODID:-//nondara//nondara Tasks//EN");
                foreach (var task in tasks)
                {
                    string kind = task.Type == "event" ? "VEVENT" : "VTODO";
                    writer.WriteLine("BEGIN:" + kind);
                    WriteCalendarLine(writer, "UID:" + EncodeCalendarText(task.Id));
                    WriteCalendarLine(writer, "SUMMARY:" + EncodeCalendarText(task.Title));
                    WriteCalendarLine(writer, "DESCRIPTION:" + EncodeCalendarText(task.Notes));
                    WriteCalendarLine(writer, "CATEGORIES:" + EncodeCalendarText(task.Category));
                    writer.WriteLine("DTSTAMP:" + FormatCalendarDate(DateTime.UtcNow));
                    writer.WriteLine("CREATED:" + FormatCalendarDate(task.CreatedUtc));
                    writer.WriteLine("DTSTART:" + FormatCalendarDate(task.StartUtc));
                    if (kind == "VTODO") writer.WriteLine("DUE:" + FormatCalendarDate(task.DueUtc));
                    else if (task.DueUtc > task.StartUtc) writer.WriteLine("DTEND:" + FormatCalendarDate(task.DueUtc));
                    writer.WriteLine("PRIORITY:" + Math.Min(9, task.Priority * 2 + 1).ToString(Invariant));
                if (task.Priority == 5) writer.WriteLine("X-NONDARA-PRIORITY:5");
                    if (task.CompletedUtc.HasValue && kind == "VTODO")
                    {
                        writer.WriteLine("STATUS:COMPLETED");
                        writer.WriteLine("COMPLETED:" + FormatCalendarDate(task.CompletedUtc.Value));
                    }
                    writer.WriteLine("END:" + kind);
                }
                writer.WriteLine("END:VCALENDAR");
            }
        }

        private static string FormatCalendarDate(DateTime date) { return date.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", Invariant); }

        private static void WriteCalendarLine(StreamWriter writer, string line)
        {
            int size = 0;
            int start = 0;
            for (int index = 0; index < line.Length;)
            {
                int width = Char.IsSurrogatePair(line, index) ? 2 : 1;
                int bytes = Utf8.GetByteCount(line.Substring(index, width));
                if (size + bytes > 75)
                {
                    writer.WriteLine(line.Substring(start, index - start));
                    writer.Write(' ');
                    start = index;
                    size = 1;
                }
                size += bytes;
                index += width;
            }
            writer.WriteLine(line.Substring(start));
        }

        private static readonly XNamespace WorkbookNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace OfficeRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace ContentNs = "http://schemas.openxmlformats.org/package/2006/content-types";

        private static void WriteWorkbook(string path, List<TaskItem> tasks)
        {
            WriteSheet(path, "Tasks", new[] { Headers }.Concat(tasks.Select(Cells)));
        }

        internal static void WriteSheet(string path, string sheetName, IEnumerable<string[]> rows, bool template = false)
        {
            using (var file = File.Open(path, FileMode.CreateNew))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var types = new XElement(ContentNs + "Types",
                    new XElement(ContentNs + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(ContentNs + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                    new XElement(ContentNs + "Override", new XAttribute("PartName", "/xl/worksheets/sheet1.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
                var relations = Relation("worksheet", "worksheets/sheet1.xml");
                if (template)
                {
                    types.Add(new XElement(ContentNs + "Override", new XAttribute("PartName", "/xl/styles.xml"),
                        new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")));
                    relations.Add(new XElement(RelNs + "Relationship", new XAttribute("Id", "rId2"),
                        new XAttribute("Type", OfficeRelNs.NamespaceName + "/styles"), new XAttribute("Target", "styles.xml")));
                    WritePart(zip, "xl/styles.xml", TemplateStyles());
                }
                WritePart(zip, "[Content_Types].xml", types);
                WritePart(zip, "_rels/.rels", Relation("officeDocument", "xl/workbook.xml"));
                WritePart(zip, "xl/_rels/workbook.xml.rels", relations);
                WritePart(zip, "xl/workbook.xml", new XElement(WorkbookNs + "workbook",
                    new XElement(WorkbookNs + "sheets", new XElement(WorkbookNs + "sheet",
                        new XAttribute("name", sheetName), new XAttribute("sheetId", "1"), new XAttribute(OfficeRelNs + "id", "rId1")))));
                var sheetData = new XElement(WorkbookNs + "sheetData");
                int number = 1;
                foreach (var row in rows)
                {
                    var cells = new XElement(WorkbookNs + "row", new XAttribute("r", number));
                    if (template)
                    {
                        cells.SetAttributeValue("ht", number == 1 ? 30 : 23);
                        cells.SetAttributeValue("customHeight", 1);
                    }
                    for (int column = 0; column < row.Length; column++)
                    {
                        string reference = ((char)('A' + column)).ToString() + number.ToString(Invariant);
                        var value = new XElement(WorkbookNs + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), row[column] ?? "");
                        cells.Add(new XElement(WorkbookNs + "c", new XAttribute("r", reference), new XAttribute("t", "inlineStr"),
                            template ? new XAttribute("s", number == 1 ? 2 : 1) : null, new XElement(WorkbookNs + "is", value)));
                    }
                    sheetData.Add(cells);
                    number++;
                }
                var sheet = new XElement(WorkbookNs + "worksheet");
                if (template)
                {
                    sheet.Add(new XElement(WorkbookNs + "sheetViews", new XElement(WorkbookNs + "sheetView",
                        new XAttribute("workbookViewId", 0), new XElement(WorkbookNs + "pane", new XAttribute("ySplit", 1),
                        new XAttribute("topLeftCell", "A2"), new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))));
                    var columns = new XElement(WorkbookNs + "cols");
                    int[] widths = { 26, 12, 15, 15, 26, 26, 19 };
                    for (int i = 0; i < widths.Length; i++)
                        columns.Add(new XElement(WorkbookNs + "col", new XAttribute("min", i + 1), new XAttribute("max", i + 1),
                            new XAttribute("width", widths[i]), new XAttribute("customWidth", 1), new XAttribute("style", 1)));
                    sheet.Add(columns);
                }
                sheet.Add(sheetData);
                WritePart(zip, "xl/worksheets/sheet1.xml", sheet);
            }
        }

        // Built-in text format 49 keeps teaching weeks like "1-16" from turning into dates
        // when the user edits the sample or appends more rows in a spreadsheet.
        private static XElement TemplateStyles()
        {
            return XElement.Parse(@"<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>
                <fonts count='2'><font><sz val='11'/><name val='Microsoft YaHei UI'/></font>
                    <font><b/><sz val='11'/><color rgb='FFFFFFFF'/><name val='Microsoft YaHei UI'/></font></fonts>
                <fills count='3'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill>
                    <fill><patternFill patternType='solid'><fgColor rgb='FF594CB8'/><bgColor indexed='64'/></patternFill></fill></fills>
                <borders count='1'><border><left/><right/><top/><bottom/><diagonal/></border></borders>
                <cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
                <cellXfs count='3'>
                    <xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/>
                    <xf numFmtId='49' fontId='0' fillId='0' borderId='0' xfId='0' applyNumberFormat='1' applyAlignment='1'>
                        <alignment horizontal='left' vertical='center' indent='1'/></xf>
                    <xf numFmtId='49' fontId='1' fillId='2' borderId='0' xfId='0' applyFont='1' applyFill='1' applyAlignment='1'>
                        <alignment horizontal='left' vertical='center' indent='1'/></xf>
                </cellXfs>
                <cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>");
        }

        private static XElement Relation(string type, string target)
        {
            return new XElement(RelNs + "Relationships", new XElement(RelNs + "Relationship",
                new XAttribute("Id", "rId1"), new XAttribute("Type", OfficeRelNs.NamespaceName + "/" + type), new XAttribute("Target", target)));
        }

        private static void WritePart(ZipArchive zip, string path, XElement element)
        {
            using (var stream = zip.CreateEntry(path).Open())
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = Utf8 }))
                element.WriteTo(writer);
        }

        private static List<TaskItem> ReadWorkbook(string path)
        {
            int dateOffset;
            var rows = ReadSheet(path, out dateOffset);
            return ReadTable(rows, dateOffset);
        }

        internal static List<List<string>> ReadSheet(string path, out int dateOffset)
        {
            using (var file = File.OpenRead(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                var book = ReadPart(zip, "xl/workbook.xml");
                var firstSheet = book.Descendants(WorkbookNs + "sheet").FirstOrDefault();
                if (firstSheet == null) throw new InvalidDataException("工作簿没有工作表。");
                var options = book.Element(WorkbookNs + "workbookPr");
                string date1904 = options == null ? "" : (string)options.Attribute("date1904");
                var relations = ReadPart(zip, "xl/_rels/workbook.xml.rels");
                var sheet = WorkbookPart(zip, relations, rel => (string)rel.Attribute("Id") == (string)firstSheet.Attribute(OfficeRelNs + "id"));
                if (sheet == null) throw new InvalidDataException("工作表关系无效。");
                var shared = WorkbookPart(zip, relations, rel => ((string)rel.Attribute("Type") ?? "").EndsWith("/sharedStrings", StringComparison.Ordinal));
                var sharedStrings = shared == null ? new List<string>() : shared.Elements(WorkbookNs + "si").Select(AllText).ToList();
                var rows = new List<List<string>>();
                foreach (var row in sheet.Descendants(WorkbookNs + "row"))
                {
                    var cells = new List<string>();
                    foreach (var cell in row.Elements(WorkbookNs + "c"))
                    {
                        int column = ColumnIndex((string)cell.Attribute("r"), cells.Count);
                        if (column < 0 || column > 16383) throw new InvalidDataException("工作表列索引无效。");
                        while (cells.Count <= column) cells.Add("");
                        string type = (string)cell.Attribute("t");
                        string value = (string)cell.Element(WorkbookNs + "v") ?? "";
                        if (type == "inlineStr") value = AllText(cell);
                        else if (type == "s")
                        {
                            int index;
                            if (!Int32.TryParse(value, out index) || index < 0 || index >= sharedStrings.Count)
                                throw new InvalidDataException("工作表共享字符串索引无效。");
                            value = sharedStrings[index];
                        }
                        cells[column] = value;
                    }
                    rows.Add(cells);
                }
                dateOffset = date1904 == "true" || date1904 == "1" ? 1462 : 0;
                return rows;
            }
        }

        private static XElement WorkbookPart(ZipArchive zip, XElement relationships, Func<XElement, bool> match)
        {
            var relation = relationships.Elements(RelNs + "Relationship").FirstOrDefault(match);
            if (relation == null || (string)relation.Attribute("TargetMode") == "External") return null;
            string target = (string)relation.Attribute("Target");
            if (String.IsNullOrWhiteSpace(target)) return null;
            var uri = new Uri(new Uri("https://local.invalid/xl/workbook.xml"), target);
            if (uri.Host != "local.invalid") return null;
            return ReadPart(zip, uri.AbsolutePath.TrimStart('/'));
        }

        private static XElement ReadPart(ZipArchive zip, string path)
        {
            var entry = zip.GetEntry(path);
            if (entry == null || entry.Length > 64 * 1024 * 1024) throw new InvalidDataException("工作簿缺少有效数据部件。");
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 };
            using (var stream = entry.Open())
            using (var reader = XmlReader.Create(stream, settings))
                return XElement.Load(reader);
        }

        private static string AllText(XElement parent) { return String.Concat(parent.Descendants(WorkbookNs + "t").Select(item => item.Value)); }

        private static int ColumnIndex(string reference, int fallback)
        {
            if (String.IsNullOrEmpty(reference)) return fallback;
            int index = 0;
            foreach (char character in reference)
            {
                if (character < 'A' || character > 'Z') break;
                index = index * 26 + character - 'A' + 1;
                if (index > 16384) return -1;
            }
            return index - 1;
        }
    }
}
