using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using UiaRect = System.Windows.Rect;

namespace TrackpadForceClick
{
    internal static partial class LocalPreviewChecks
    {
        internal static int RunSearchLists()
        {
            int total = 0;
            Action<bool,string> test = (ok, reason) => { Check(ok,reason); total++; };
            test(SearchResultSelection.Identify(@"C:\Tools\Everything.exe","EVERYTHING") == SearchSource.Everything, "standard Everything");
            test(SearchResultSelection.Identify("Everything.exe","EVERYTHING_(1.5a)") == SearchSource.Everything, "named instance");
            test(SearchResultSelection.Identify("Everything.exe","#32770") == SearchSource.None, "ordinary dialog");
            test(SearchResultSelection.Identify("OtherSearch.exe","EVERYTHING") == SearchSource.None, "same window class from another process");
            test(!SearchResultSelection.IsList("CUSTOM_LISTVIEW"), "reject unrelated list controls");
            test(SearchResultSelection.Identify("OtherEverything.exe","EVERYTHING") == SearchSource.None, "unrelated list");
            test(SearchResultSelection.IsList("EVERYTHING_LISTVIEW") && SearchResultSelection.IsList("SysListView32") &&
                !SearchResultSelection.IsList("SysHeader32") && !SearchResultSelection.IsList("Edit"), "only the list is a target");
            var mappedColumns = new[] { "名称", "路径", "类型", "大小", "修改时间" };
            var mappedRow = new[] { "sample.txt", @"X:\Demo\One", ".txt", "1 KB", "2025-01-01 12:00" };
            test(SearchResultSelection.FromColumns("sample.txt", mappedColumns, mappedRow) == @"X:\Demo\One\sample.txt", "mapped drive");
            mappedRow[1] = @"X:\Demo\Two";
            test(SearchResultSelection.FromColumns("sample.txt", mappedColumns, mappedRow) == @"X:\Demo\Two\sample.txt", "duplicate name in another folder");
            mappedRow[1] = @"X:\Demo\…";
            test(SearchResultSelection.FromColumns("sample.txt", mappedColumns, mappedRow) == null, "truncated path");
            string[] columns = { "名称", "大小", "路径" };
            string[] cells = { "同名 1.txt", "4 KB", @"D:\测试 文件" };
            test(SearchResultSelection.FromColumns(cells[0],columns,cells) == @"D:\测试 文件\同名 1.txt", "reordered Chinese columns");
            test(SearchResultSelection.FromColumns("old.txt",columns,cells) == null, "stale row name");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","Path"},new[] {"x.doc",@"C:\"}) == @"C:\x.doc", "root folder");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","Path"},new[] {"x.doc",@"\\server\share"}) == @"\\server\share\x.doc", "share path");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","Size"},new[] {"x.doc","1 KB"}) == null, "hidden path");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","完整路径"},new[] {"x.doc",@"D:\docs\x.doc"}) == @"D:\docs\x.doc", "explicit full path");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","Path","Full Path"},new[] {"x.doc",@"C:\A",@"C:\B\x.doc"}) == null, "conflicting columns");
            test(SearchResultSelection.FromColumns("x.doc",new[] {"Name","Path","Path"},new[] {"x.doc",@"C:\A",@"C:\B"}) == null, "ambiguous path columns");
            foreach (string bad in new[] { "file.txt", @"C:relative", @"\rooted", @"C:\a\..\file.txt", @"\\?\C:\file.txt",
                @"\\.\pipe\file.txt", @"C:\file.txt:ads", @"C:\a\file*.txt", @"C:\a\NUL.txt", @"C:\a\file.txt.", @"C:\…\file.txt" })
                test(SearchResultSelection.CheckedFullPath(bad,bad) == null,"unsafe or ambiguous path " + bad);
            test(SearchResultSelection.CheckedFullPath(@"C:\same.txt","other.txt")==null,"status filename mismatch");
            bool conflict;
            test(SearchResultSelection.FromColumns("a.txt", new[] {"Name","Pfad","Target"},
                new[] {"a.txt",@"C:\Docs",@"C:\link.txt"}, out conflict) == null && !conflict,
                "unknown path and shortcut target permit a separately verified status path");
            test(SearchResultSelection.FromColumns("a.txt", new[] {"Name","Path","Full Path"},
                new[] {"a.txt",@"C:\Docs",@"D:\Docs\a.txt"}, out conflict) == null && conflict,
                "conflicting recognized paths suppress fallback");
            test(SearchResultSelection.FromColumns("a.txt", new[] {"Name","Path","Path"},
                new[] {"a.txt",@"C:\Docs",@"C:\Docs"}, out conflict) == null && conflict, "duplicate path column");
            test(SearchResultSelection.FromColumns("a.txt", new[] {"Name","Location"},
                new[] {"b.txt",@"C:\Docs"}, out conflict) == null && conflict, "conflicting row name");
            foreach (string label in new[] { "完整路径和名称", "完整路径和文件名", "Full Path and File Name" })
                test(SearchResultSelection.FromColumns("a.txt", new[] {label}, new[] {@"C:\Docs\a.txt"}) == @"C:\Docs\a.txt", label);
            foreach (string label in new[] { "Folder", "Location" })
                test(SearchResultSelection.FromColumns("a.txt", new[] {label}, new[] {@"C:\Docs"}) == @"C:\Docs\a.txt", label);
            test(SearchResultSelection.CheckedFullPath(@"C:\A…B\稿…件.txt", "稿…件.txt") != null, "embedded ellipsis");
            test(SearchResultSelection.CheckedFullPath(@"C:\A…\file.txt", "file.txt") == null, "truncated parent");
            System.Windows.Rect ignored;
            test(SearchResultSelection.Children(null, out ignored) == null && SearchResultSelection.StatusText(null,"a") == null,
                "missing UI Automation elements are harmless");
            bool denied = false;
            SearchResultSelection.CheckAccess(0);
            try { SearchResultSelection.CheckAccess(5); } catch (UnauthorizedAccessException) { denied = true; }
            test(denied && SelectionWakeRetry.Delay(SelectionIssue.SearchAccessDenied,1,0)==0 &&
                SelectionWakeRetry.Describe(SelectionIssue.SearchAccessDenied).Contains("权限"), "permission failure is not retried");
            var list = new UiaRect(50,50,300,200);
            var item = new UiaRect(50,74,500,24);
            test(SearchResultSelection.AtPoint(list,item,new Point(68,80)), "visible part of a row");
            test(!SearchResultSelection.AtPoint(list,item,new Point(68,98)) &&
                !SearchResultSelection.AtPoint(list,item,new Point(400,80)), "next row and clipped columns");
            test(SelectionWakeRetry.Delay(SelectionIssue.SearchRowChanged,1,1) == 0, "do not follow changing results");
            int probes = 0;
            int nativeRow = SearchResultSelection.VisibleRowAtY(700000, 700046, 238, index => {
                probes++;
                return new UiaRect(10, (index - 700000) * 20, 300, 20);
            });
            test(nativeRow == 700011 && probes <= 6, "a scrolled virtual list is searched within its visible rows");
            test(SearchResultSelection.VisibleRowAtY(700000, 700046, 238, _ => UiaRect.Empty) == -1,
                "a missing native row rectangle is not guessed");
            return total;
        }

        // The caller supplies an isolated portable EXE and a test mode.
        // Only a named instance and generated EFU records are used.
        internal static void SearchSmoke(string executable, string mode)
        {
            string id = "MppTest" + Guid.NewGuid().ToString("N").Substring(0,10);
            string folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable)),id);
            Directory.CreateDirectory(folder);
            string ini = Path.Combine(folder,"test.ini"), efu = Path.Combine(folder,"test.efu");
            bool status = mode == "status" || mode == "status-unselected";
            bool large = mode == "covered-large";
            File.WriteAllLines(ini,new[] { "[Everything]", "app_data=0", "language=2052", "run_as_admin=0",
                "run_in_background=0", "show_tray_icon=0", "check_for_updates_on_startup=0",
                "auto_include_fixed_volumes=0","auto_include_fixed_refs_volumes=0","auto_include_removable_volumes=0",
                "auto_include_removable_refs_volumes=0","show_install_service_prompt=0","hide_on_close=0",
                "window_wide=1350","window_high=780","name_column_width=320","size_column_width=120",
                "path_column_width=310","path_column_pos=2","size_column_pos=1","view=0","full_row_select=0",
                "path_column_visible="+(status?"0":"1"),
                "statusbar_selected_item_format="+(status?"$f":""),
                "show_selected_item_in_statusbar="+(status?"1":"0") }, Encoding.ASCII);
            var data = new StringBuilder("Filename,Size,Date Modified,Date Created,Attributes\r\n");
            var expected = new Dictionary<string,string>();
            foreach (var relative in new[] { @"A\same.txt",@"B\same.txt",@"B\预览 03.txt" })
            {
                string path = Path.Combine(folder,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string contents = "Verified search row " + relative;
                File.WriteAllText(path,contents,new UTF8Encoding(true));
                expected.Add(path,contents);
                data.AppendLine("\""+path+"\",42,,,32");
            }
            const int virtualRows = 120000;
            if (large)
                for (int row = 0; row < virtualRows; row++)
                    data.Append('"').Append(folder).Append("\\Virtual\\sample-").Append(row.ToString("D6")).AppendLine(".txt\",42,,,32");
            File.WriteAllText(efu,data.ToString(),new UTF8Encoding(true));
            var start = new ProcessStartInfo(Path.GetFullPath(executable),"-instance "+id+" -config \""+ini+
                "\" -no-db \""+efu+"\" -search \"file:\"") { UseShellExecute=false,
                WorkingDirectory=folder, WindowStyle=ProcessWindowStyle.Hidden };
            using (var process = Process.Start(start))
            {
                try
                {
                    IntPtr root = IntPtr.Zero;
                    AutomationElement list = null;
                    PumpUntil(delegate {
                        process.Refresh();
                        root = process.MainWindowHandle;
                        if (root==IntPtr.Zero) return false;
                        list = AutomationElement.FromHandle(root).FindFirst(TreeScope.Descendants,
                            new OrCondition(new PropertyCondition(AutomationElement.ClassNameProperty,"SysListView32"),
                                new PropertyCondition(AutomationElement.ClassNameProperty,"EVERYTHING_LISTVIEW")));
                        return list!=null;
                    },large ? 12000 : 5000,"isolated search list");
                    if (large)
                    {
                        CheckLargeCoveredSearch(root, list, virtualRows + expected.Count);
                        return;
                    }
                    var items = new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty,true);
                    AutomationElementCollection rows = null;
                    PumpUntil(delegate {
                        rows = list.FindAll(TreeScope.Children,items);
                        return rows.Count == expected.Count;
                    },3500,"fixture rows");
                    IntPtr handle = new IntPtr(list.Current.NativeWindowHandle);
                    Console.WriteLine("Testing {0} {1} {2} {3}", Path.GetFileName(executable),
                        FileVersionInfo.GetVersionInfo(executable).FileVersion, Native.ClassName(handle), mode);
                    PositionSearchFixture(root);
                    bool foreground = Native.GetForegroundWindow() == root;
                    if (!foreground) Console.WriteLine("Testing the live result list with a fixed pen point while preserving the existing foreground.");
                    string pinned = null;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var row = rows[i];
                        var select = (SelectionItemPattern)row.GetCurrentPattern(SelectionItemPattern.Pattern);
                        var other = (SelectionItemPattern)rows[(i + 1) % rows.Count].GetCurrentPattern(SelectionItemPattern.Pattern);
                        if (mode == "status") select.Select();
                        else other.Select();
                        PumpUntil(() => select.Current.IsSelected == (mode == "status"), 1200, "only the intended fixture row is selected");
                        var r = row.Current.BoundingRectangle;
                        var point = new Point((int)r.Left + 16, (int)(r.Top + r.Height / 2));
                        var hit = Native.WindowFromPhysicalPoint(point);
                        var target = SearchResultSelection.Surface(point, hit, root, root);
                        if (mode == "reject")
                        {
                            Check(target == null && Preview.OpenHover(point, () => point, null, null) == null,
                                "public build declines the renamed search program");
                            continue;
                        }
                        Check(target != null && target.ShellView == handle, "identify the search list at the pen point");
                        target.HoverPosition = () => point;
                        SelectionIssue issue;
                        string file = SearchResultSelection.Read(target, out issue);
                        if (mode == "covered" && file != null) CheckCoveredSearchResult(target, list, file);
                        if (mode == "status-unselected")
                        {
                            Check(file == null && issue == SelectionIssue.SearchPathUnavailable,
                                "the selected row's status path cannot be used for an unselected namesake");
                            continue;
                        }
                        Check(file != null && expected.ContainsKey(file), "read the distinct hovered file path: " + issue);
                        if (pinned != null)
                        {
                            var changed = target.Snapshot();
                            changed.SearchPath = pinned;
                            Check(SearchResultSelection.Read(changed, out issue) == null &&
                                issue == SelectionIssue.SearchRowChanged, "reject row replacement with the same name");
                        }
                        pinned = file;
                        string marker = expected[file];
                        expected.Remove(file);
                        IntPtr initialForeground = Native.GetForegroundWindow();
                        PreviewSession session;
                        if (foreground)
                            session = Preview.OpenHover(point, () => point, Console.WriteLine, null);
                        else
                        {
                            Check(Preview.OpenHover(point, () => point, null, null) == null,
                                "the production hover entry point ignores a background search window");
                            // Exercise the actual result list and renderer without activating another application.
                            var preparation = new PreviewPreparation(target, false, ShellSelection.Read, current =>
                                Native.WindowFromPhysicalPoint(point) == current.ShellView &&
                                Native.OwnedBy(current.ShellView, process.Id));
                            session = PreviewSession.Resolve(target, preparation, null, Console.WriteLine, null, null);
                        }
                        Check(session != null, "open a search result through the hover entry point");
                        try
                        {
                            var window = WaitForLocalWindow(session);
                            PumpUntil(() => Find<System.Windows.Controls.TextBox>(Root(window),
                                box => box.Text.Contains(marker)) != null, 4000, "preview the correct file body");
                            Check(Native.GetForegroundWindow() == initialForeground &&
                                select.Current.IsSelected == (mode == "status") && other.Current.IsSelected == (mode != "status"),
                                "hover preserves foreground and selection");
                            Check(session.TryKeepAfterHover(null), "retain a search hover preview");
                            Console.WriteLine(marker);
                        }
                        finally { session.Close(); }
                        PumpFocusEvents(260);
                    }
                    if (mode != "reject" && mode != "status-unselected") Check(expected.Count == 0, "all search rows previewed");
                    var header = list.FindFirst(TreeScope.Children,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Header));
                    if (header != null)
                    {
                        var box = header.Current.BoundingRectangle;
                        var point = new Point((int)box.Left + 18, (int)box.Top + 6);
                        Check(Preview.OpenHover(point, () => point, null, null) == null, "ignore the column headers");
                    }
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.CloseMainWindow();
                        if (!process.WaitForExit(900))
                        {
                            start.Arguments="-instance "+id+" -exit";
                            using (var exit = Process.Start(start)) exit.WaitForExit(2000);
                            process.WaitForExit(2000);
                        }
                    }
                }
            }
        }

        private static void CheckLargeCoveredSearch(IntPtr window, AutomationElement list, int expectedRows)
        {
            PositionSearchFixture(window);
            PumpUntil(delegate {
                object pattern;
                return list.TryGetCurrentPattern(GridPattern.Pattern, out pattern) &&
                       ((GridPattern)pattern).Current.RowCount == expectedRows;
            }, 7500, "large Everything file list loaded");
            var listHandle = new IntPtr(list.Current.NativeWindowHandle);
            IntPtr first;
            Check(SearchListMessage(listHandle, 0x1013, new IntPtr(expectedRows * 9 / 10), IntPtr.Zero, 2, 1500, out first) != IntPtr.Zero &&
                first != IntPtr.Zero, "scroll the isolated native list to a deep row"); // LVM_ENSUREVISIBLE
            Check(SearchListMessage(listHandle, 0x1027, IntPtr.Zero, IntPtr.Zero, 2, 1500, out first) != IntPtr.Zero &&
                first.ToInt64() > 100000, "deep result is visible"); // LVM_GETTOPINDEX
            PumpFocusEvents(150);
            var bounds = list.Current.BoundingRectangle;
            var point = new Point((int)bounds.Left + 20, (int)bounds.Top + 120);
            var target = SearchResultSelection.Surface(point, Native.WindowFromPhysicalPoint(point), window, window);
            Check(target != null, "hit the scrolled search list");
            target.HoverPosition = () => point;
            SelectionIssue issue;
            string path = SearchResultSelection.Read(target, out issue);
            Check(path != null && Path.GetFileName(path).StartsWith("sample-", StringComparison.Ordinal),
                "resolve a file name far down the large list: " + issue);
            CheckCoveredSearchResult(target, list, path);
            Console.WriteLine("Verified against {0} entries with first visible index {1}.", expectedRows, first);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
        private static extern IntPtr SearchListMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);

        private static void CheckCoveredSearchResult(PreviewTarget target, AutomationElement list, string expected)
        {
            var bounds = list.Current.BoundingRectangle;
            var rectangle = Rectangle.FromLTRB((int)bounds.Left - 2, target.Point.Y - 6,
                (int)Math.Ceiling(bounds.Right) + 2, target.Point.Y + 6);
            using (var overlay = new SearchCover { Bounds = rectangle })
            {
                overlay.Show();
                PumpUntil(() => Native.WindowFromPhysicalPoint(target.Point) == overlay.Handle, 1000, "test overlay covers the search row");
                var covered = target.Snapshot();
                covered.CoveringRetainedWindow = overlay.Handle;
                SelectionIssue issue;
                var elapsed = Stopwatch.StartNew();
                Check(SearchResultSelection.Read(covered, out issue) == expected,
                    "read the covered row inside the native list: " + issue);
                Console.WriteLine("Verified covered Everything row at Y={0} in {1} ms.", target.Point.Y, elapsed.ElapsedMilliseconds);
            }
        }

        private sealed class SearchCover : System.Windows.Forms.Form
        {
            internal SearchCover()
            {
                FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private static void PositionSearchFixture(IntPtr root)
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            const uint noActivate = 0x0010;
            Check(Native.SetWindowPos(root, new IntPtr(-1), area.Left + 20, area.Top + 30,
                Math.Min(1280, area.Width - 40), Math.Min(720, area.Height - 60), noActivate | 0x0040), "place the disposable search window on screen");
            PumpFocusEvents(100);
        }
    }
}
