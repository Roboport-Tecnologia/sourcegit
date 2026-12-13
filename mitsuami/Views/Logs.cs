using System;
using System.Collections.Generic;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's git command logs (<c>Views/ViewLogs.axaml</c>), a window
    /// of its own, as upstream's, so it can be made larger: the commands
    /// run, newest first, each with its start and how long it took (counting
    /// while it runs), beside the selected one's output in a read-only
    /// monospace text area that follows a running command's end; Clear All.
    /// </summary>
    public static class Logs
    {
        /// <summary>The window last opened, while it's open: for captures.</summary>
        public static Window Shown { get; private set; }

        public static void Show(ViewModels.Repository repo)
        {
            var vm = new ViewModels.ViewLogs(repo);
            var title = Popups.ButtonText("ViewLogs");
            var window = Shown = new Window(title, new Size(800, 500));

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Grow = 1;

            // Upstream's list beside the output, 300 wide.
            var split = new SplitView { Value = 300 };
            split.Grow = 1;
            split.MinHeight = 0;
            var durations = new Dictionary<ViewModels.CommandLog, TextBlock>();
            var list = new ListView<ViewModels.CommandLog>(log => Row(vm, log, durations), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 28)
            {
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
                Items = vm.Logs,
            };
            list.Grow = 1;
            list.MinHeight = 0;
            var area = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center };
            area.Add(list);
            var empty = Symbol("Empty", 48, SemanticColor.SecondaryLabel, alignSelf: Align.Center);
            area.Add(empty);
            split.Add(area);

            var output = new TextArea { IsReadOnly = true, WrapsLines = false, FollowsEnd = true, TextStyle = TextStyle.Monospace, AccessibleName = title };
            split.Add(output);
            column.Add(split);

            // A running command's output comes a line at a time.
            var receiver = new Receiver(output);
            Bind.OneWay(vm, nameof(vm.SelectedLog), () => vm.SelectedLog, log =>
            {
                receiver.Follow(log);
                if (list.SelectedItem != log)
                    list.SelectedItems = log != null ? [log] : [];
            }, owner: window);
            list.SelectionChanged += selected => vm.SelectedLog = selected.Count > 0 ? selected[0] : null;
            list.ContextMenuBuilder = () => list.SelectedItem is { } log ? Menu(vm, log) : [];

            void Remove()
            {
                if (vm.SelectedLog is { } log)
                    vm.Logs.Remove(log);
            }
            list.OnKey(new Shortcut(Key.Delete), Remove);
            list.OnKey(new Shortcut(Key.Backspace), Remove);

            var buttons = new Row { AlignItems = Align.Center };
            var clear = new Button(Popups.ButtonText("ViewLogs.Clear"));
            clear.Clicked += vm.ClearAll;
            buttons.Add(clear);
            column.Add(buttons);

            void Count()
            {
                list.IsHidden = vm.Logs.Count == 0;
                empty.IsHidden = vm.Logs.Count > 0;
                clear.IsEnabled = vm.Logs.Count > 0;
            }
            Count();
            void Changed(object _, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Count();
            vm.Logs.CollectionChanged += Changed;

            // Upstream's running times count up, ten times a second.
            var timer = new System.Threading.Timer(_ => Application.Post(() =>
            {
                foreach (var (log, duration) in durations)
                {
                    if (!log.IsComplete)
                        duration.Text = Duration(log);
                }
            }), null, 100, 100);
            window.Closed += () =>
            {
                timer.Dispose();
                receiver.Follow(null);
                vm.Logs.CollectionChanged -= Changed;
                if (Shown == window)
                    Shown = null;
            };
            window.Content = column;

            // Upstream opens on the newest.
            if (vm.Logs.Count > 0)
                vm.SelectedLog = vm.Logs[0];
        }

        /// <summary>Upstream's row: a spinner while it runs, the command,
        /// when it started and how long it took.</summary>
        private static Node Row(ViewModels.ViewLogs vm, ViewModels.CommandLog log, Dictionary<ViewModels.CommandLog, TextBlock> durations)
        {
            var row = new Mitsuamia.Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Xs, Spacing.Xs) };
            var spinner = new Spinner { IsRunning = true };
            row.Add(spinner);
            var name = new TextBlock(log.Name) { MaxLines = 1 };
            name.Grow = 1;
            name.Shrink = 1;
            name.MinWidth = 0;
            row.Add(name);
            row.Add(new TextBlock(log.StartTime.ToString("HH:mm:ss")) { TextColor = SemanticColor.SecondaryLabel });
            // Upstream's durations line up on the right, in a column of
            // their own.
            var cell = new Mitsuamia.Row { JustifyContent = Justify.End };
            cell.Width = 64;
            cell.Shrink = 0;
            var duration = new TextBlock(Duration(log)) { TextColor = SemanticColor.SecondaryLabel };
            cell.Add(duration);
            row.Add(cell);
            durations[log] = duration;
            Bind.OneWay(log, nameof(log.IsComplete), () => log.IsComplete, done =>
            {
                spinner.IsHidden = done;
                duration.Text = Duration(log);
            }, owner: row);
            return row;
        }

        /// <summary>Upstream's <c>CommandLogTime</c>: three digits of
        /// milliseconds, seconds or minutes.</summary>
        private static string Duration(ViewModels.CommandLog log)
        {
            var duration = (log.IsComplete ? log.EndTime : DateTime.Now) - log.StartTime;
            if (duration.TotalMinutes >= 1)
                return $"{duration.TotalMinutes:G3} min";
            if (duration.TotalSeconds >= 1)
                return $"{duration.TotalSeconds:G3} s";
            return $"{duration.TotalMilliseconds:G3} ms";
        }

        /// <summary>Upstream's log menu: copy it, delete it.</summary>
        private static IReadOnlyList<MenuEntry> Menu(ViewModels.ViewLogs vm, ViewModels.CommandLog log) =>
        [
            new MenuItem(App.Text("ViewLogs.CopyLog"), () => App.CopyText(log.Content)),
            new MenuItem(App.Text("ViewLogs.Delete"), () => vm.Logs.Remove(log)),
        ];

        /// <summary>Upstream's <c>CommandLogContentPresenter</c>: the log's
        /// output, and each line a running command adds.</summary>
        private sealed class Receiver(TextArea output) : Models.ICommandLogReceiver
        {
            private ViewModels.CommandLog _log;

            public void Follow(ViewModels.CommandLog log)
            {
                _log?.Unsubscribe(this);
                _log = log;
                output.Text = log?.Content ?? "";
                log?.Subscribe(this);
            }

            public void OnReceiveCommandLog(string line) => output.Text = _log.Content;
        }

        /// <summary>One of upstream's icons on its own, <paramref name="size"/>
        /// points, in <paramref name="color"/> where given.</summary>
        private static SymbolIcon Symbol(string key, double size, Color? color = null, string toolTip = null, Align alignSelf = Align.Auto)
        {
            var icon = Icons.Symbol(key);
            icon.IconSize = size;
            if (color is { } c)
                icon.TextColor = c;
            if (toolTip != null)
                icon.ToolTip = toolTip;
            icon.AlignSelf = alignSelf;
            return icon;
        }
    }
}
