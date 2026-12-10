using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace SurfacePenPeek
{
    internal sealed class CompatibilityWindow : Form
    {
        private readonly PenInput pen;
        private readonly string startupStatus;
        private readonly Timer live = new Timer { Interval = 180 };
        private readonly Label penStatus = new Label(), penDetail = new Label();
        private readonly Label tar = new Label(), sevenZip = new Label(), peek = new Label();
        private readonly Button refresh = new Button { Text = "刷新组件", AutoSize = true };
        private readonly ToolTip tooltips = new ToolTip();
        private CancellationTokenSource probe;
        private bool disposed;

        internal CompatibilityWindow(PenInput pen, string startupStatus)
        {
            this.pen = pen;
            this.startupStatus = startupStatus;
            Text = "兼容性检查";
            Icon = AppIcon.Window;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(564, 505);
            MinimumSize = new Size(450, 350);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            BuildLayout();

            live.Tick += delegate { UpdatePen(); };
            Shown += delegate
            {
                if (pen != null) pen.ResetCompatibilityObservation();
                UpdatePen();
                live.Start();
                RefreshComponents();
            };
            refresh.Click += delegate { RefreshComponents(); };
        }

        private void BuildLayout()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1,
                Padding = new Padding(20, 16, 20, 12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            var instruction = MakeLabel("切到资源管理器，用笔尖离屏悬停并移动一下，再返回查看结果。");
            AddRow(layout, instruction, 0, 14);

            TableLayoutPanel penItems;
            var penGroup = MakeGroup("笔悬停", 1, out penItems);
            ConfigureLabel(penStatus);
            ConfigureLabel(penDetail);
            AddRow(penItems, penStatus, 0, 5);
            AddRow(penItems, penDetail, 0, 6);
            AddRow(layout, penGroup, 0, 12);

            TableLayoutPanel components;
            var componentGroup = MakeGroup("可选组件", 2, out components);
            AddComponent(components, "系统 tar", tar);
            AddComponent(components, "7-Zip", sevenZip);
            AddComponent(components, "PowerToys Peek", peek);
            AddRow(layout, componentGroup, 0, 9);

            var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
            close.Click += delegate { Close(); };
            CancelButton = close;
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Top };
            buttons.Controls.AddRange(new Control[] { close, refresh });
            AddRow(layout, buttons, 0, 0);

            layout.SizeChanged += delegate
            {
                instruction.MaximumSize = new Size(Math.Max(240, layout.ClientSize.Width - layout.Padding.Horizontal - 6), 0);
            };
            penItems.SizeChanged += delegate
            {
                penDetail.MaximumSize = new Size(Math.Max(220, penItems.ClientSize.Width - 6), 0);
            };
            SetChecking();
            UpdatePen();
        }

        private static GroupBox MakeGroup(string title, int columns, out TableLayoutPanel items)
        {
            var group = new GroupBox { Text = title, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 7) };
            items = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = columns };
            if (columns == 2) items.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            items.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            group.Controls.Add(items);
            return group;
        }

        private static Label MakeLabel(string text)
        {
            var label = new Label { Text = text };
            ConfigureLabel(label);
            return label;
        }

        private static void ConfigureLabel(Label label)
        {
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.UseCompatibleTextRendering = true;
        }

        private static void AddRow(TableLayoutPanel layout, Control control, int top, int bottom)
        {
            control.Margin = new Padding(0, top, 0, bottom);
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control, 0, row);
        }

        private static void AddComponent(TableLayoutPanel group, string name, Label state)
        {
            AddRow(group, MakeLabel(name), 1, 7);
            ConfigureLabel(state);
            state.Margin = new Padding(16, 1, 0, 7);
            group.Controls.Add(state, 1, group.RowCount - 1);
        }

        private void UpdatePen()
        {
            if (pen == null)
            {
                penStatus.Text = "未开始接收笔输入";
                penDetail.Text = startupStatus;
                return;
            }
            var status = pen.Compatibility;
            string detail;
            penStatus.Text = DescribePen(status, out detail);
            penDetail.Text = detail;
        }

        internal static string DescribePen(PenCompatibilitySnapshot status, out string detail)
        {
            if (status.BackgroundHoverSeen)
            {
                detail = "本次检查已收到带屏幕坐标的后台悬停报告。";
                return "已验证后台笔悬停";
            }
            if (status.HoverSeen || status.HoverActive)
            {
                detail = "已收到有效坐标。请切到资源管理器后再悬停一次。";
                return "已收到悬停，待验证后台";
            }
            if (status.RawPacketsSeen)
            {
                detail = string.IsNullOrEmpty(status.Diagnostic) ? "让笔尖离开屏幕表面，保持在感应范围内。" : status.Diagnostic;
                return "已收到笔报告，暂未确认悬停";
            }

            detail = "本次检查暂未收到笔报告。";
            switch (status.Digitizer)
            {
                case PenDigitizerAvailability.Present: return "已识别内置笔，等待报告";
                case PenDigitizerAvailability.Absent: return "Windows 暂未检测到内置笔";
                case PenDigitizerAvailability.ExternalOnly: return "Windows 仅检测到外置数字化仪";
                default: return "暂无法读取 Windows 笔设备列表";
            }
        }

        private void SetChecking()
        {
            foreach (Label value in new[] { tar, sevenZip, peek })
            {
                value.Text = "正在检查…";
                tooltips.SetToolTip(value, null);
            }
        }

        private async void RefreshComponents()
        {
            if (probe != null || disposed) return;
            var cancellation = new CancellationTokenSource();
            probe = cancellation;
            refresh.Enabled = false;
            SetChecking();
            try
            {
                var report = await Task.Run(() => CompatibilityChecks.Run(cancellation.Token), cancellation.Token);
                if (disposed) return;
                ShowComponent(tar, report.SystemTar);
                ShowComponent(sevenZip, report.SevenZip);
                ShowComponent(peek, report.Peek);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (disposed) return;
                foreach (Label value in new[] { tar, sevenZip, peek })
                {
                    value.Text = "暂无法检查，请刷新";
                    tooltips.SetToolTip(value, "错误码 0x" + error.HResult.ToString("X8"));
                }
            }
            finally
            {
                probe = null;
                cancellation.Dispose();
                if (!disposed) refresh.Enabled = true;
            }
        }

        private void ShowComponent(Label value, ComponentCheck component)
        {
            switch (component.State)
            {
                case ComponentState.Verified: value.Text = "可用（启动测试通过）"; break;
                case ComponentState.Found: value.Text = "已找到（打开时验证）"; break;
                case ComponentState.Restricted: value.Text = "管理员模式下停用"; break;
                case ComponentState.Failed: value.Text = string.IsNullOrEmpty(component.Path) ? "检查失败" : "已找到，启动测试失败"; break;
                default: value.Text = "未找到"; break;
            }
            string tip = string.IsNullOrEmpty(component.Path) ? component.Detail :
                component.Path + (string.IsNullOrEmpty(component.Detail) ? string.Empty : "\n" + component.Detail);
            tooltips.SetToolTip(value, tip);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                if (probe != null) probe.Cancel();
                live.Dispose();
                tooltips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
