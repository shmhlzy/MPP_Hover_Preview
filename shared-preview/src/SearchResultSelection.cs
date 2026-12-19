using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using UiaRect = System.Windows.Rect;

namespace TrackpadForceClick
{
    internal enum SearchSource { None, Everything }

    // Search results belong to a particular window. A second SDK query can have
    // a different filter, order or database, even if the visible text is identical.
    internal static class SearchResultSelection
    {
        private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        private const int ListGetTopIndex = 0x1027, ListGetCountPerPage = 0x1028, ListGetView = 0x108F;
        private const int ListDetailsView = 1;

        private static bool IsNativeList(string type)
        {
            return type.Equals("SysListView32", IgnoreCase);
        }

        internal static bool IsList(string type)
        {
            return IsNativeList(type) || type.Equals("EVERYTHING_LISTVIEW", IgnoreCase);
        }

        internal static SearchSource Identify(string executable, string windowClass)
        {
            if (string.IsNullOrEmpty(executable) || !executable.EndsWith(".exe", IgnoreCase)) return SearchSource.None;
            string name = Path.GetFileNameWithoutExtension(executable);
            if ((name.Equals("Everything", IgnoreCase) || name.Equals("Everything64", IgnoreCase) ||
                name.Equals("Everything32", IgnoreCase)) && (windowClass.Equals("EVERYTHING", IgnoreCase) ||
                windowClass.StartsWith("EVERYTHING_(", IgnoreCase))) return SearchSource.Everything;
            return SearchSource.None;
        }

        internal static PreviewTarget Surface(Point point, IntPtr hit, IntPtr root, IntPtr foregroundAtDown)
        {
            // Headers, editors and the search box do not belong to the result list.
            if (hit == IntPtr.Zero || root == IntPtr.Zero || !IsList(Native.ClassName(hit)) ||
                Native.GetAncestor(hit, 2) != root || !Native.IsWindowVisible(hit)) return null;
            uint pid;
            if (Native.GetWindowThreadProcessId(root, out pid) == 0 || !Native.OwnedBy(hit, (int)pid)) return null;
            string image = Native.ProcessImage((int)pid);
            SearchSource source = Identify(image, Native.ClassName(root));
            if (source == SearchSource.None) return null;
            return new PreviewTarget { Search = source, SearchPid = (int)pid, SearchImage = image, ShellView = hit, Hit = hit,
                Foreground = root, ForegroundAtDown = foregroundAtDown, Point = point };
        }

        internal static PreviewTarget Capture(IntPtr root, IntPtr atDown)
        {
            Point point;
            if (Native.GetForegroundWindow() != root || !Native.GetPhysicalCursorPos(out point)) return null;
            foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5b, 0x5c })
                if (Native.GetAsyncKeyState(key) < 0) return null;
            return Surface(point, Native.WindowFromPhysicalPoint(point), root, atDown);
        }

        internal static bool AtPoint(UiaRect list, UiaRect row, Point point)
        {
            return !row.IsEmpty && row.Width > 0 && row.Height > 0 && list.Contains(point.X, point.Y) &&
                row.Contains(point.X, point.Y) && point.X < row.Right && point.Y < row.Bottom;
        }

        private static bool ValidLeaf(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 255 || name.EndsWith(".", StringComparison.Ordinal) ||
                name.EndsWith(" ", StringComparison.Ordinal) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            return device != "CON" && device != "NUL" && device != "PRN" && device != "AUX" &&
                device != "CONIN$" && device != "CONOUT$" && !(device.Length == 4 &&
                (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)) &&
                "0123456789¹²³".IndexOf(device[3]) >= 0);
        }

        private static bool LooksShortened(string value)
        {
            // An ellipsis inside a real name (e.g. “draft…final.txt”) is valid.
            return value.EndsWith("…", StringComparison.Ordinal) || value.IndexOf("…\\", StringComparison.Ordinal) >= 0 ||
                value.EndsWith("...", StringComparison.Ordinal) || value.IndexOf("...\\", StringComparison.Ordinal) >= 0;
        }

        internal static string CheckedFullPath(string value, string expectedName)
        {
            if (string.IsNullOrEmpty(value) || value.Length >= 32767 || LooksShortened(value)) return null;
            string path = CommonPickerSelection.CanonicalPath(value);
            if (path == null) return null;
            string leaf = Path.GetFileName(path);
            if (!ValidLeaf(leaf) || (!string.Equals(leaf,expectedName,StringComparison.Ordinal) &&
                !string.Equals(path,expectedName,StringComparison.Ordinal))) return null;
            return path;
        }

        // Read columns by header and in their current display order. A hidden
        // Path column must never turn a size, date or unrelated string into a path.
        internal static string FromColumns(string rowName, IList<string> headers, IList<string> cells)
        {
            bool conflict;
            return FromColumns(rowName, headers, cells, out conflict);
        }

        internal static string FromColumns(string rowName, IList<string> headers, IList<string> cells, out bool conflict)
        {
            conflict = true;
            if (string.IsNullOrEmpty(rowName) || headers == null || cells == null || headers.Count != cells.Count) return null;
            string parent = null, full = null, name = null;
            for (int i = 0; i < headers.Count; i++)
            {
                switch ((headers[i] ?? "").Trim().ToUpperInvariant())
                {
                    case "NAME": case "FILE NAME": case "FILENAME": case "名称": case "文件名":
                    case "名稱": case "檔名": case "文件名称": case "檔案名稱":
                        if (name != null || string.IsNullOrEmpty(cells[i])) return null;
                        name = cells[i]; break;
                    case "FOLDER": case "LOCATION": case "PATH": case "FOLDER PATH": case "DIRECTORY": case "路径": case "路徑":
                    case "所在路径": case "目录": case "文件夹路径": case "資料夾路徑":
                        if (parent != null || string.IsNullOrEmpty(cells[i])) return null;
                        parent = cells[i]; break;
                    case "FULL PATH": case "FULL PATH AND NAME": case "完整路径": case "完整路徑":
                    case "完整路径和名称": case "完整路径和文件名": case "完整路徑和檔名":
                    case "FULL PATH AND FILE NAME": case "FULL PATH AND FILENAME":
                    case "全路径": case "完整文件名":
                        if (full != null || string.IsNullOrEmpty(cells[i])) return null;
                        full = cells[i]; break;
                }
            }
            if (name == null) name = rowName;
            if (!string.Equals(rowName,name,StringComparison.Ordinal) &&
                !string.Equals(rowName,full,StringComparison.Ordinal)) return null;
            string absolute = CheckedFullPath(name, name);
            if (full != null)
            {
                var verified = CheckedFullPath(full, name);
                if (verified == null || (absolute != null && !string.Equals(verified, absolute, StringComparison.Ordinal))) return null;
                absolute = verified;
            }
            if (parent != null)
            {
                string directory = CommonPickerSelection.CanonicalPath(parent);
                string leaf = absolute == null ? name : Path.GetFileName(absolute);
                if (directory == null || !ValidLeaf(leaf)) return null;
                string candidate = CheckedFullPath(directory.TrimEnd('\\') + "\\" + leaf, leaf);
                if (candidate == null || (absolute != null && !string.Equals(candidate, absolute, StringComparison.Ordinal))) return null;
                absolute = candidate;
            }
            // Unknown columns, such as a shortcut target, neither identify nor contradict the result.
            conflict = false;
            return absolute;
        }

        internal static List<string> Children(AutomationElement parent, out UiaRect firstCell)
        {
            firstCell = UiaRect.Empty;
            if (parent == null) return null;
            var walker = TreeWalker.RawViewWalker;
            var values = new List<string>();
            for (var cell = walker.GetFirstChild(parent); cell != null; cell = walker.GetNextSibling(cell))
            {
                if (values.Count == 64) return null;
                if (values.Count == 0) firstCell = cell.Current.BoundingRectangle;
                values.Add(cell.Current.Name);
            }
            return values;
        }

        private static string DirectPath(PreviewTarget target, AutomationElement row, string name, out bool conflict)
        {
            conflict = false;
            IntPtr header = FindWindowEx(target.ShellView, IntPtr.Zero, "SysHeader32", null);
            if (header != IntPtr.Zero && Native.OwnedBy(header, target.SearchPid) && Native.IsWindowVisible(header))
            {
                UiaRect ignored;
                var cells = Children(row, out target.HitNameCellBounds);
                if (cells == null) { conflict = true; return null; }
                if (cells.Count != 0)
                {
                    var titles = Children(AutomationElement.FromHandle(header), out ignored);
                    if (titles == null || cells.Count != titles.Count) { conflict = true; return null; }
                    var path = FromColumns(name, titles, cells, out conflict);
                    if (path != null || conflict) return path;
                }
            }
            return CheckedFullPath(name, name);
        }

        private static string SelectedPath(PreviewTarget target, AutomationElement row, string name)
        {
            string statusPath = StatusPath(target, name);
            if (statusPath != null) return statusPath;
            // Everything 1.5 also exposes the focused path when Path is hidden.
            // Accept it only for the focused, singly selected row of this window.
            if (!row.Current.HasKeyboardFocus) return null;
            IntPtr focus = FindWindowEx(target.Foreground, IntPtr.Zero, "EVERYTHING_RESULT_LIST_FOCUS", null);
            if (focus == IntPtr.Zero || !Native.OwnedBy(focus,target.SearchPid)) return null;
            var buffer = new StringBuilder(32768);
            IntPtr length;
            ClearLastError(0);
            if (GetText(focus, 0x000D, new IntPtr(buffer.Capacity), buffer, 0x22, 80, out length) == IntPtr.Zero)
            {
                CheckAccess(Marshal.GetLastWin32Error());
                return null;
            }
            if (length.ToInt64() <= 0 || length.ToInt64() >= buffer.Capacity - 1) return null;
            return CheckedFullPath(buffer.ToString(),name);
        }

        // The pre-1.4 owner-drawn list exposes the name and selection but no
        // subitems. Its first status pane can expose the selected absolute path.
        private static string StatusPath(PreviewTarget target, string name)
        {
            IntPtr bar = FindWindowEx(target.Foreground, IntPtr.Zero, "msctls_statusbar32", null);
            if (bar == IntPtr.Zero || !Native.OwnedBy(bar,target.SearchPid) || !Native.IsWindowVisible(bar)) return null;
            return StatusText(AutomationElement.FromHandle(bar), name);
        }

        internal static string StatusText(AutomationElement status, string name)
        {
            if (status == null) return null;
            var pane = TreeWalker.RawViewWalker.GetFirstChild(status);
            if (pane == null || pane.Current.IsOffscreen) return null;
            return CheckedFullPath(pane.Current.Name, name);
        }

        internal static void CheckAccess(int error)
        {
            if (error == 5) throw new UnauthorizedAccessException();
        }

        internal static string Read(PreviewTarget target, out SelectionIssue issue)
        {
            try { return ReadRow(target, out issue); }
            catch (UnauthorizedAccessException) { issue = SelectionIssue.SearchAccessDenied; return null; }
            catch (COMException ex)
            {
                if (ex.ErrorCode != unchecked((int)0x80070005)) throw;
                issue = SelectionIssue.SearchAccessDenied;
                return null;
            }
        }

        private static string ReadRow(PreviewTarget target, out SelectionIssue issue)
        {
            issue = SelectionIssue.ViewPending;
            if (target.Search == SearchSource.None || !Native.OwnedBy(target.Foreground,target.SearchPid) ||
                !Native.OwnedBy(target.ShellView,target.SearchPid) || !Native.IsWindowVisible(target.ShellView) ||
                Native.GetAncestor(target.ShellView,2) != target.Foreground) return null;
            string currentImage = PreviewPipe.ProcessImage(target.SearchPid);
            if (string.IsNullOrEmpty(currentImage) ||
                !string.Equals(currentImage, target.SearchImage, StringComparison.OrdinalIgnoreCase) ||
                Identify(currentImage, Native.ClassName(target.Foreground)) != target.Search)
            { issue = SelectionIssue.SearchRowChanged; return null; }
            if (Native.HasTextInputFocus(target.Foreground,target.ShellView))
            { issue = SelectionIssue.Editing; return null; }

            var list = AutomationElement.FromHandle(target.ShellView);
            if (list == null || list.Current.ProcessId != target.SearchPid) return null;
            bool hover = target.HoverPosition != null;
            var row = hover ? HoverRow(target, list, out issue) : SelectedRow(target, list, out issue);
            if (row == null) return null;
            var current = row.Current;
            var bounds = current.BoundingRectangle;
            var listBounds = list.Current.BoundingRectangle;
            if (current.ProcessId != target.SearchPid || current.IsOffscreen ||
                (current.ControlType != ControlType.DataItem && current.ControlType != ControlType.ListItem) ||
                !AtPoint(listBounds, bounds, target.Point))
            { issue = hover ? SelectionIssue.Blank : SelectionIssue.SelectionPending; return null; }

            string name = current.Name;
            target.HitNameCellBounds = UiaRect.Empty;
            bool conflict;
            string path = DirectPath(target, row, name, out conflict);
            bool selectionBased = path == null && !conflict && IsOnlySelected(target, list, row);
            if (selectionBased) path = SelectedPath(target, row, name);
            if (path == null) { issue = SelectionIssue.SearchPathUnavailable; return null; }
            if (target.SearchPath != null && !string.Equals(path, target.SearchPath, StringComparison.Ordinal))
            { issue = SelectionIssue.SearchRowChanged; return null; }
            if (!Native.OwnedBy(target.Foreground, target.SearchPid) || !Native.OwnedBy(target.ShellView, target.SearchPid) ||
                Native.GetAncestor(target.ShellView, 2) != target.Foreground || row.Current.Name != name || !AtPoint(list.Current.BoundingRectangle, row.Current.BoundingRectangle, target.Point) ||
                (selectionBased && !IsOnlySelected(target, list, row)))
            { issue = SelectionIssue.SearchRowChanged; return null; }

            target.SearchBounds = UiaRect.Intersect(bounds, listBounds);
            if (hover) target.HoverBounds = target.SearchBounds;
            target.SearchPath = path;
            target.SelectedDisplayName = Path.GetFileName(path);
            target.ImageAnchor = PeekImageAnchor.FromHit(bounds, UiaRect.Empty, target.HitNameCellBounds, target.ShellView);
            issue = SelectionIssue.None;
            return path;
        }

        private static AutomationElement HoverRow(PreviewTarget target, AutomationElement list, out SelectionIssue issue)
        {
            issue = SelectionIssue.Blank;
            var hit = HitRowAt(list, target.Point, target.SearchPid);
            if (hit != null || target.CoveringRetainedWindow == IntPtr.Zero) return hit;
            issue = SelectionIssue.CoveredItemPending;
            return CoveredRow(target, list);
        }

        private static AutomationElement HitRowAt(AutomationElement list, Point point, int pid)
        {
            return RowInList(list, AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y)), pid);
        }

        private static AutomationElement RowInList(AutomationElement list, AutomationElement hit, int pid)
        {
            var walker = TreeWalker.RawViewWalker;
            AutomationElement row = null;
            for (int level = 0; hit != null && level < 12; level++, hit = walker.GetParent(hit))
            {
                if (Automation.Compare(hit, list)) return row;
                var item = hit.Current;
                if (item.ProcessId != pid || item.ControlType == ControlType.Edit) break;
                if (item.ControlType == ControlType.ListItem || item.ControlType == ControlType.DataItem) row = hit;
            }
            return null;
        }

        internal static AutomationElement CoveredRow(PreviewTarget target, AutomationElement list)
        {
            var bounds = list.Current.BoundingRectangle;
            if (!AtPoint(bounds, bounds, target.Point)) return null;
            var row = FindVisibleNativeRow(target, list);
            if (row != null) return row;

            // Some custom lists expose only a point hit. Try the same row on
            // either uncovered side of the preview and verify the original point.
            Native.Rect cover;
            if (!Native.GetWindowRect(target.CoveringRetainedWindow, out cover)) return null;
            foreach (int x in new[] { cover.Left - 1, cover.Right })
            {
                var probe = new Point(x, target.Point.Y);
                if (x < bounds.Left || x >= bounds.Right ||
                    Native.WindowFromPhysicalPoint(probe) != target.ShellView) continue;
                row = HitRowAt(list, probe, target.SearchPid);
                if (row != null && AtPoint(bounds, row.Current.BoundingRectangle, target.Point)) return row;
            }
            return null;
        }

        private static AutomationElement FindVisibleNativeRow(PreviewTarget target, AutomationElement list)
        {
            if (!IsNativeList(Native.ClassName(target.ShellView))) return null;
            int view, top, perPage;
            object pattern;
            if (!ListValue(target.ShellView, ListGetView, out view) || view != ListDetailsView ||
                !list.TryGetCurrentPattern(GridPattern.Pattern, out pattern) ||
                !ListValue(target.ShellView, ListGetTopIndex, out top) || top < 0 ||
                !ListValue(target.ShellView, ListGetCountPerPage, out perPage) || perPage <= 0) return null;
            var grid = (GridPattern)pattern;
            int count = grid.Current.RowCount;
            if (grid.Current.ColumnCount == 0 || top >= count) return null;
            // Include a partially visible bottom row. Grid access jumps directly to
            // the requested native row, even when the list is scrolled far down.
            int end = (int)Math.Min(count, (long)top + perPage + 1);
            AutomationElement row = null;
            var listBounds = list.Current.BoundingRectangle;
            int found = VisibleRowAtY(top, end, target.Point.Y, index => {
                try { row = RowInList(list, grid.GetItem(index, 0), target.SearchPid); }
                catch (ArgumentOutOfRangeException) { row = null; }
                return row == null ? UiaRect.Empty : row.Current.BoundingRectangle;
            });
            return found >= 0 && row != null && AtPoint(listBounds, row.Current.BoundingRectangle, target.Point) ? row : null;
        }

        internal static int VisibleRowAtY(int first, int end, int y, Func<int, UiaRect> boundsAt)
        {
            while (first < end)
            {
                int index = first + (end - first) / 2;
                UiaRect row = boundsAt(index);
                if (row.IsEmpty || row.Height <= 0) return -1;
                if (y < row.Top) end = index;
                else if (y >= row.Bottom) first = index + 1;
                else return index;
            }
            return -1;
        }

        private static bool ListValue(IntPtr window, int message, out int value)
        {
            value = 0;
            IntPtr response;
            ClearLastError(0);
            if (ListMessage(window, message, IntPtr.Zero, IntPtr.Zero, 0x22, 80, out response) == IntPtr.Zero)
            {
                CheckAccess(Marshal.GetLastWin32Error());
                return false;
            }
            long raw = response.ToInt64();
            if (raw < 0 || raw > int.MaxValue) return false;
            value = (int)raw;
            return true;
        }

        private static bool IsOnlySelected(PreviewTarget target, AutomationElement list, AutomationElement row)
        {
            SelectionIssue ignored;
            var selected = SelectedRow(target, list, out ignored);
            return selected != null && Automation.Compare(selected, row);
        }

        private static AutomationElement SelectedRow(PreviewTarget target, AutomationElement list, out SelectionIssue issue)
        {
            issue = SelectionIssue.ViewPending;
            // Avoid materializing thousands of selected rows in a native list.
            if (IsNativeList(Native.ClassName(target.ShellView)))
            {
                int count;
                if (!ListValue(target.ShellView, 0x1032, out count)) return null;
                if (count > 1) { issue = SelectionIssue.Multiple; return null; }
            }
            object pattern;
            if (!list.TryGetCurrentPattern(SelectionPattern.Pattern, out pattern)) return null;
            var selected = ((SelectionPattern)pattern).Current.GetSelection();
            if (selected.Length != 1)
            { issue = selected.Length > 1 ? SelectionIssue.Multiple : SelectionIssue.SelectionPending; return null; }
            return selected[0];
        }

        // SendMessageTimeout can fail without setting an error. Do not reuse an earlier access error.
        [DllImport("kernel32.dll", EntryPoint = "SetLastError")]
        private static extern void ClearLastError(uint error);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr GetText(IntPtr window, int message, IntPtr size, StringBuilder text,
            uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        private static extern IntPtr ListMessage(IntPtr window, int message, IntPtr w, IntPtr l,
            uint flags, uint timeout, out IntPtr result);
    }
}
