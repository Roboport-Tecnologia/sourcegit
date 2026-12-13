using System;
using System.Collections.Generic;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>Views/Histories.axaml</c>, first stage: the commits as
    /// the platform's table, the graph and subject, then the author, the
    /// SHA and the times, as the repository's settings show them. Rows are
    /// at least 26 points high, upstream's, and the platform's where its
    /// rows are higher; the graph's column fills its rows, so the graph
    /// joins from row to row.
    /// </summary>
    public static class Histories
    {
        public static Node Create(ViewModels.Repository repo, ViewModels.Histories vm)
        {
            var page = new Column { AlignItems = Align.Stretch };
            page.Grow = 1;

            var rows = new CommitGraphRows(vm.Graph);
            var index = new Dictionary<string, int>();
            // A refresh brings new commits under the same SHAs: each SHA
            // keeps its row object, so the table, which keys its rows by
            // their items, keeps their rows, and their cells show the new
            // commits.
            var bySha = new Dictionary<string, CommitRow>();
            CommitRow RowOf(Models.Commit commit) =>
                commit != null && bySha.TryGetValue(commit.SHA, out var row) ? row : null;
            // Every cell of a row has upstream's menu, built as it opens for
            // the row's commit: the platform's tables show the menu of the
            // cell under the pointer.
            var live = new LiveCells(commit => CommitMenu.For(repo, vm, commit));

            // mitsuami's tables can't hide columns: showing or hiding one
            // makes the table again, which keeps its commits and selection.
            TableView<CommitRow> Table()
            {
                var columns = new List<TableColumn<CommitRow>>
                {
                    new(App.Text("Histories.Header.GraphAndSubject"), r => SubjectCell(vm, r, () => rows, index, live))
                    {
                        Flags = TableColumnFlags.Expand | TableColumnFlags.FillsRow,
                    },
                };
                if (vm.IsAuthorColumnVisible)
                    columns.Add(new(App.Text("Histories.Header.Author"), r => AuthorCell(r, live)) { Width = (float)Math.Max(80, vm.AuthorColumnWidth) });
                if (vm.IsSHAColumnVisible)
                    columns.Add(new(App.Text("Histories.Header.SHA"), r => ShaCell(r, live)) { Width = 100 });
                if (vm.IsAuthorTimeColumnVisible)
                    columns.Add(new(App.Text("Histories.Header.AuthorTime"), r => TimeCell(r, live, commit => commit.AuthorTime)) { Width = 160 });
                if (vm.IsCommitTimeColumnVisible)
                    columns.Add(new(App.Text("Histories.Header.CommitTime"), r => TimeCell(r, live, commit => commit.CommitterTime)) { Width = 160 });

                var table = new TableView<CommitRow>(columns, RowsCreateFlags.NoRowAnimations, CommitGraphRows.RowHeight) { SelectionMode = SelectionMode.Multiple };
                table.Grow = 1;

                // A refresh brings new commits under the same SHAs, whose rows
                // the table keeps: their cells show the new ones.
                Bind.OneWay(vm, nameof(vm.Commits), () => vm.Commits ?? [], commits =>
                {
                    rows = new CommitGraphRows(vm.Graph);
                    index.Clear();
                    var kept = new Dictionary<string, CommitRow>(commits.Count);
                    var items = new List<CommitRow>(commits.Count);
                    for (var i = 0; i < commits.Count; i++)
                    {
                        var commit = commits[i];
                        index[commit.SHA] = i;
                        if (!kept.ContainsKey(commit.SHA))
                        {
                            var row = RowOf(commit) ?? new CommitRow();
                            row.Commit = commit;
                            kept[commit.SHA] = row;
                            items.Add(row);
                        }
                    }
                    bySha = kept;
                    table.Items = items;
                    live.Show();
                }, owner: table);
                // A commit navigated to (a parent, a branch, a tag) is
                // scrolled to, as upstream's; one the user picked is in view
                // already.
                Bind.OneWay(vm, nameof(vm.SelectedCommits), () => vm.SelectedCommits ?? [], selected =>
                {
                    var picked = selected.Select(RowOf).Where(r => r != null).ToList();
                    table.SelectedItems = picked;
                    if (picked is [var row])
                        table.ScrollTo(row);
                }, owner: table);
                table.SelectionChanged += selected => vm.SelectedCommits = selected.Select(r => r.Commit).ToList();
                table.ItemActivated += row =>
                {
                    var commit = row.Commit;
                    if (vm.Bisect != null)
                        vm.CheckoutCommitDetached(commit);
                    else
                        _ = vm.CheckoutBranchByCommitAsync(commit);
                };
                return table;
            }

            // The graph changes alone when the highlighted commits do.
            Bind.OneWay(vm, nameof(vm.Graph), () => vm.Graph, graph =>
            {
                rows = new CommitGraphRows(graph);
                live.Show();
            }, owner: page);
            // The dots and bisect marks follow the branch's tracking and
            // the bisect.
            Bind.OneWay(vm, nameof(vm.CurrentBranch), () => vm.CurrentBranch, _ => live.Show(), owner: page);
            Bind.OneWay(vm, nameof(vm.Bisect), () => vm.Bisect, _ => live.Show(), owner: page);

            // The commits over their details, split by the platform's
            // divider; upstream's least heights are 100 and 28.
            var split = new SplitView { Orientation = Orientation.Vertical };
            split.Grow = 1;
            split.MinHeight = 0;
            var top = new Column { AlignItems = Align.Stretch };
            top.MinHeight = 100;
            var table = Table();
            top.Add(table);
            split.Add(top);
            var shown = (vm.IsAuthorColumnVisible, vm.IsSHAColumnVisible, vm.IsAuthorTimeColumnVisible, vm.IsCommitTimeColumnVisible);
            void ColumnsChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                var now = (vm.IsAuthorColumnVisible, vm.IsSHAColumnVisible, vm.IsAuthorTimeColumnVisible, vm.IsCommitTimeColumnVisible);
                if (now == shown)
                    return;
                shown = now;
                table.Destroy();
                table = Table();
                top.Add(table);
            }
            vm.PropertyChanged += ColumnsChanged;
            page.Destroyed += () => vm.PropertyChanged -= ColumnsChanged;
            // The tab view stands off the divider and the window's edges
            // by the platform's spacing.
            var details = new Column { AlignItems = Align.Stretch, Padding = Spacing.Md };
            details.MinHeight = 28;
            var tabs = CommitDetail.Create(vm);
            tabs.Grow = 1;
            details.Add(tabs);
            split.Add(details);
            // Upstream shares the room half and half; a split's divider is
            // in points, so it's put halfway once the page has a size (the
            // page may be built hidden, before its tab is chosen). It stops
            // if the page goes first (a workspace's repository taking the
            // tab). Upstream's two-column layout puts the details beside
            // the commits, halfway across.
            var gone = false;
            split.Destroyed += () => gone = true;
            var halving = 0;
            async void Halve()
            {
                var mine = ++halving;
                var across = ViewModels.Preferences.Instance.UseTwoColumnsLayoutInHistories;
                for (var tries = 0; tries < 100; tries++)
                {
                    await System.Threading.Tasks.Task.Delay(50);
                    if (gone || split.IsDestroyed || mine != halving)
                        return;
                    var frame = split.Frame;
                    if ((across ? frame.Width : frame.Height) is var length and > 0)
                    {
                        split.Value = Math.Floor(length / 2);
                        return;
                    }
                }
            }
            Bind.OneWay(ViewModels.Preferences.Instance, nameof(ViewModels.Preferences.UseTwoColumnsLayoutInHistories),
                () => ViewModels.Preferences.Instance.UseTwoColumnsLayoutInHistories, across =>
                {
                    split.Orientation = across ? Orientation.Horizontal : Orientation.Vertical;
                    Halve();
                }, owner: split);
            page.Add(split);
            page.Add(DetailsBar(repo, vm, details));
            return page;
        }

        /// <summary>Upstream's two buttons for the details: in a window of
        /// their own, and collapsed (not in two columns, where upstream's
        /// view model refuses it). Upstream lays them over its tab strip and
        /// keeps the strip when collapsed; a platform's tabs have no room to
        /// spare and no least height of a strip, so they're on a line of
        /// their own that stays, and the details' pane collapses as a split's
        /// does, keeping the divider's place.</summary>
        private static Node DetailsBar(ViewModels.Repository repo, ViewModels.Histories vm, Node details)
        {
            var bar = new Row { AlignItems = Align.Center, JustifyContent = Justify.End, Gap = Spacing.Xs };
            bar.Padding = new Edges(Spacing.None, Spacing.Sm, Spacing.Xs, Spacing.Sm);

            var open = new Button(App.Text("HistoriesDetailsStandalone"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("HistoriesDetailsStandalone"),
            };
            open.SetIcon(Icons.Get("OpenAsStandalone", 12));
            open.Clicked += async () => await HistoryWindows.ShowDetails(repo, vm.DetailContext);
            bar.Add(open);

            var collapse = new ToggleButton(App.Text("CommitDetail.CollapseToBottom"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("CommitDetail.CollapseToBottom"),
            };
            collapse.SetIcon(Icons.Get("CollapseToBottom", 12));
            collapse.Toggled += on => vm.IsCollapseDetails = on;
            bar.Add(collapse);

            var pref = ViewModels.Preferences.Instance;
            void Show()
            {
                var across = pref.UseTwoColumnsLayoutInHistories;
                open.IsHidden = !vm.IsOpenAsStandaloneVisible;
                collapse.IsHidden = across;
                collapse.IsChecked = vm.IsCollapseDetails;
                details.IsHidden = !(across || !vm.IsCollapseDetails);
                bar.IsHidden = !(!across || vm.IsOpenAsStandaloneVisible);
            }
            Bind.OneWay(vm, nameof(vm.IsCollapseDetails), () => vm.IsCollapseDetails, _ => Show(), owner: bar);
            Bind.OneWay(vm, nameof(vm.IsOpenAsStandaloneVisible), () => vm.IsOpenAsStandaloneVisible, _ => Show(), owner: bar);
            Bind.OneWay(pref, nameof(pref.UseTwoColumnsLayoutInHistories), () => pref.UseTwoColumnsLayoutInHistories, _ => Show(), owner: bar);
            return bar;
        }

        /// <summary>The graph's part in the row, the commit's branches and
        /// tags, then the subject on one line: bold for the commit checked
        /// out, and in the secondary colour if it isn't in the current
        /// branch (upstream fades it).</summary>
        private static Node SubjectCell(ViewModels.Histories vm, CommitRow row, Func<CommitGraphRows> rows, Dictionary<string, int> index, LiveCells live)
        {
            var cell = new Row { AlignItems = Align.Center };
            var graph = new CommitGraphCell(rows);
            graph.View.AlignSelf = Align.Stretch;
            cell.Add(graph.View);
            // Upstream's ahead/behind dot and bisect mark, 2 in.
            var status = new CommitStatusDot();
            status.View.Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs);
            cell.Add(status.View);
            var bisect = new BisectMark();
            cell.Add(bisect.View);
            // Upstream's 2 before the labels and 4 after them.
            var refs = new CommitRefs();
            refs.View.Margin = new Edges(Spacing.None, Spacing.Xs, Spacing.None, Spacing.Xs);
            cell.Add(refs.View);
            var subject = new TextBlock { MaxLines = 1 };
            subject.Grow = 1;
            cell.Add(subject);
            live.Add(cell, row, c =>
            {
                graph.Show(index.GetValueOrDefault(c.SHA), c.LeftMargin);
                status.Show(c, vm.CurrentBranch);
                bisect.Show(c, vm.Bisect);
                refs.Show(c, vm.HasSingleRemote);
                subject.Text = c.Subject;
                Emphasis(subject, c);
            });
            return cell;
        }

        /// <summary>Upstream's: the author's 16-point avatar 4 in, then
        /// their name 8 after it.</summary>
        private static Node AuthorCell(CommitRow row, LiveCells live)
        {
            var cell = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Padding = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs) };
            var avatar = new Avatar(16, menu: false);
            cell.Add(avatar.View);
            var name = new TextBlock { MaxLines = 1 };
            name.Grow = 1;
            name.Width = 0;
            cell.Add(name);
            live.Add(cell, row, c =>
            {
                avatar.User = c.Author;
                name.Text = c.Author.Name;
                Emphasis(name, c);
            });
            return cell;
        }

        private static Node ShaCell(CommitRow row, LiveCells live)
        {
            var sha = new TextBlock { TextStyle = TextStyle.Monospace, MaxLines = 1 };
            live.Add(sha, row, c =>
            {
                sha.Text = c.SHA.Length > 10 ? c.SHA[..10] : c.SHA;
                Emphasis(sha, c);
            });
            return sha;
        }

        private static Node TimeCell(CommitRow row, LiveCells live, Func<Models.Commit, ulong> time)
        {
            var text = new TextBlock { MaxLines = 1 };
            live.Add(text, row, c =>
            {
                text.Text = TimeText(time(c));
                Emphasis(text, c);
            });
            return text;
        }

        private static void Emphasis(TextBlock text, Models.Commit commit)
        {
            text.FontWeight = commit.IsCurrentHead ? FontWeight.Bold : FontWeight.Regular;
            text.TextColor = commit.IsMerged ? SemanticColor.Label : SemanticColor.SecondaryLabel;
        }

        /// <summary>Upstream's <c>CommitTimeTextBlock</c>: a date and time,
        /// or how long ago, as the preferences say.</summary>
        private static string TimeText(ulong timestamp)
        {
            if (!ViewModels.Preferences.Instance.DisplayTimeAsPeriodInHistories)
                return Models.DateTimeFormat.Format(timestamp);

            var now = DateTime.Now;
            var localTime = DateTime.UnixEpoch.AddSeconds(timestamp).ToLocalTime();
            var span = now - localTime;
            if (span.TotalMinutes < 1)
                return App.Text("Period.JustNow");
            if (span.TotalHours < 1)
                return App.Text("Period.MinutesAgo", (int)span.TotalMinutes);
            if (span.TotalDays < 1)
            {
                var hours = (int)span.TotalHours;
                return hours == 1 ? App.Text("Period.HourAgo") : App.Text("Period.HoursAgo", hours);
            }

            var lastDay = now.AddDays(-1).Date;
            if (localTime >= lastDay)
                return App.Text("Period.Yesterday");
            if ((localTime.Year == now.Year && localTime.Month == now.Month) || span.TotalDays < 28)
                return App.Text("Period.DaysAgo", (int)(now.Date - localTime.Date).TotalDays);

            var lastMonth = now.AddMonths(-1).Date;
            if (localTime.Year == lastMonth.Year && localTime.Month == lastMonth.Month)
                return App.Text("Period.LastMonth");
            if (localTime.Year == now.Year || localTime > now.AddMonths(-11))
                return App.Text("Period.MonthsAgo", (12 + now.Month - localTime.Month) % 12);

            var diffYear = now.Year - localTime.Year;
            return diffYear == 1 ? App.Text("Period.LastYear") : App.Text("Period.YearsAgo", diffYear);
        }

        /// <summary>A commit's row in the table: one per SHA, which a
        /// refresh points at the new commit.</summary>
        private sealed class CommitRow
        {
            public Models.Commit Commit { get; set; }
        }

        /// <summary>The cells the table shows, each with how it shows its
        /// row's commit, so they follow the commits a refresh brings.</summary>
        private sealed class LiveCells(Func<Models.Commit, IReadOnlyList<MenuEntry>> menu)
        {
            private readonly Dictionary<Node, (CommitRow Row, Action<Models.Commit> Show)> _cells = [];

            public void Add(Node cell, CommitRow row, Action<Models.Commit> show)
            {
                show(row.Commit);
                _cells[cell] = (row, show);
                cell.ContextMenuBuilder = () => menu(row.Commit);
                cell.Destroyed += () => _cells.Remove(cell);
            }

            /// <summary>Shows every cell's commit again: a refresh's, or the
            /// same one with the graph, branch or bisect changed.</summary>
            public void Show()
            {
                foreach (var (row, show) in _cells.Values.ToArray())
                    show(row.Commit);
            }
        }
    }
}
