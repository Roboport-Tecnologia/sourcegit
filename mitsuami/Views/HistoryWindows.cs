using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's history windows, each a window of its own, 1280 × 720 as
    /// upstream's least size: a folder's (<c>Views/DirHistories.axaml</c>),
    /// its commits beside the picked one's details; and a file's
    /// (<c>Views/FileHistories.axaml</c>), its revisions beside the picked
    /// one's change or content, or two compared. Diffs and text show in
    /// the code view (bemtvi), and images, binaries and LFS objects as themselves.
    /// </summary>
    public static class HistoryWindows
    {
        /// <summary>The window last opened, while it's open: for captures.</summary>
        public static Window Shown { get; private set; }

        /// <summary>What the last details window shows, for tests.</summary>
        internal static System.ComponentModel.INotifyPropertyChanged ShownDetails { get; private set; }

        public static void ShowFolder(ViewModels.Repository repo, string folder, string revision = null)
        {
            var vm = new ViewModels.DirHistories(repo, folder, revision);
            var window = Open(App.Text("DirHistories"));
            var column = Page(window, "Folder.Open", vm, nameof(vm.Title), () => vm.Title);

            var split = new SplitView { Value = 300 };
            split.Grow = 1;
            split.MinHeight = 0;
            var list = new ListView<Models.Commit>(
                c => Row(c.Author, c.SHA, c.AuthorTime, c.Subject, () => vm.NavigateToCommit(c), () => vm.GetCommitFullMessage(c)), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 48)
            {
                SelectionMode = SelectionMode.Single,
                ItemComparer = KeyComparer.By((Models.Commit c) => c.SHA),
                ListStyle = ListStyle.Framed,
            };
            Bind.OneWay(vm, nameof(vm.Commits), () => vm.Commits, c => list.Items = c ?? [], owner: list);
            Bind.OneWay(vm, nameof(vm.SelectedCommit), () => vm.SelectedCommit, c =>
            {
                if (list.SelectedItem != c)
                    list.SelectedItems = c != null ? [c] : [];
            }, owner: list);
            list.SelectionChanged += selected => vm.SelectedCommit = selected.Count > 0 ? selected[0] : null;
            split.Add(Loading(list, vm, nameof(vm.IsLoading), () => vm.IsLoading));
            split.Add(CommitDetail.Create(vm, nameof(vm.Detail), () => vm.Detail, () => repo.Remotes.Count == 1, tips: false));
            column.Add(split);
        }

        public static void ShowFile(ViewModels.Repository repo, string file, string commit = null) =>
            ShowFile(new ViewModels.FileHistories(repo.FullPath, file, commit));

        /// <summary>A file's history already asked for: a palette's pick.</summary>
        public static void ShowFile(ViewModels.FileHistories vm)
        {
            var window = Open(App.Text("FileHistory"));
            var column = Page(window, "File", vm, nameof(vm.Title), () => vm.Title);

            var split = new SplitView { Value = 300 };
            split.Grow = 1;
            split.MinHeight = 0;
            var list = new ListView<Models.FileVersion>(
                v => Row(v.Author, v.SHA, v.AuthorTime, v.Subject, () => vm.NavigateToCommit(v), () => vm.GetCommitFullMessage(v)), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 48)
            {
                SelectionMode = SelectionMode.Multiple,
                ItemComparer = KeyComparer.By((Models.FileVersion v) => v.SHA),
                ListStyle = ListStyle.Framed,
            };
            Bind.OneWay(vm, nameof(vm.Revisions), () => vm.Revisions, r => list.Items = r ?? [], owner: list);
            list.SelectionChanged += selected => vm.SelectedRevisions = [.. selected];
            split.Add(Loading(list, vm, nameof(vm.IsLoading), () => vm.IsLoading));

            var detail = new Column { AlignItems = Align.Stretch, Padding = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Sm) };
            detail.Grow = 1;
            detail.MinWidth = 0;
            Node shown = null;
            Bind.OneWay(vm, nameof(vm.ViewContent), () => vm.ViewContent, content =>
            {
                shown?.Destroy();
                shown = content switch
                {
                    ViewModels.FileHistoriesSingleRevision single => Single(single),
                    ViewModels.FileHistoriesCompareRevisions compare => Compared(compare),
                    _ => Empty(),
                };
                detail.Add(shown);
            }, owner: detail);
            split.Add(detail);
            column.Add(split);
        }

        /// <summary>Upstream's <c>CommitDetailStandalone</c> and
        /// <c>RevisionCompareStandalone</c>: the commit or the two compared,
        /// in a window of their own that stays on them as the history's
        /// selection moves on.</summary>
        public static async Task ShowDetails(ViewModels.Repository repo, object context)
        {
            System.ComponentModel.INotifyPropertyChanged shown;
            string title;
            switch (context)
            {
                case ViewModels.CommitDetail detail:
                    var clone = detail.Clone();
                    shown = clone;
                    KeepChanges(clone, nameof(clone.ChangeSelection), detail.ChangeSelection, () => clone.VisibleChanges, s => clone.ChangeSelection = s);
                    if (!string.IsNullOrEmpty(detail.ViewRevisionFilePath)
                        && await clone.GetRevisionFilesUnderFolderAsync(detail.ViewRevisionFilePath) is [var file])
                        await clone.ViewRevisionFileAsync(file);
                    title = "HistoriesDetailsStandalone.CommitDetail";
                    break;
                case ViewModels.RevisionCompare compare:
                    var other = compare.Clone();
                    shown = other;
                    KeepChanges(other, nameof(other.ChangeSelection), compare.ChangeSelection, () => other.VisibleChanges, s => other.ChangeSelection = s);
                    title = "HistoriesDetailsStandalone.RevisionCompare";
                    break;
                default:
                    return;
            }

            ShownDetails = shown;
            var window = Open(App.Text(title));
            var column = new Column { AlignItems = Align.Stretch, Padding = Spacing.Md };
            column.Grow = 1;
            // What shows never changes, so nothing is named to follow.
            var details = CommitDetail.Create(shown, "", () => shown, () => repo.Remotes.Count == 1, tips: false);
            details.Grow = 1;
            details.MinHeight = 0;
            column.Add(details);
            window.Content = column;
        }

        /// <summary>A copy picks its first change once its changes load, as a commit newly
        /// shown does. It takes the ones picked in the original instead.</summary>
        private static void KeepChanges(System.ComponentModel.INotifyPropertyChanged copy, string property, ViewModels.ChangeSelection picked,
            Func<List<Models.Change>> visible, Action<ViewModels.ChangeSelection> select)
        {
            if (picked.Count == 0)
                return;
            var paths = picked.Changes.Select(c => c.Path).ToHashSet();
            void Loaded(object sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName != property)
                    return;
                copy.PropertyChanged -= Loaded;
                select(new(visible().Where(c => paths.Contains(c.Path)).ToList()));
            }
            copy.PropertyChanged += Loaded;
        }

        private static Window Open(string title)
        {
            var window = Shown = new Window(title, new Size(1280, 720));
            window.Closed += () =>
            {
                if (Shown == window)
                    Shown = null;
            };
            return window;
        }

        /// <summary>Upstream's page: the folder's or file's icon and path
        /// over a line, then what's under it.</summary>
        private static Column Page(Window window, string icon, System.ComponentModel.INotifyPropertyChanged vm, string property, Func<string> title)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Sm, Padding = Spacing.Md };
            column.Grow = 1;
            var heading = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
            heading.Add(Symbol(icon, 14));
            var text = new TextBlock { FontWeight = FontWeight.Bold, IsSelectable = true };
            Bind.OneWay(vm, property, title, t => text.Text = t ?? "", owner: text);
            heading.Add(text);
            column.Add(heading);
            column.Add(new Separator());
            window.Content = column;
            return column;
        }

        /// <summary>A list, with upstream's spinner in its place while it
        /// loads.</summary>
        private static Node Loading(ListView list, System.ComponentModel.INotifyPropertyChanged vm, string property, Func<bool> loading)
        {
            var area = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center };
            area.MinWidth = 300;
            list.Grow = 1;
            list.MinHeight = 0;
            area.Add(list);
            var spinner = new Spinner { IsRunning = true, AlignSelf = Align.Center };
            area.Add(spinner);
            Bind.OneWay(vm, property, loading, busy =>
            {
                spinner.IsHidden = !busy;
                list.IsHidden = busy;
            }, owner: area);
            return area;
        }

        /// <summary>Upstream's row: the author's avatar and name, the SHA
        /// (a click goes to it in the history), the time, then the subject,
        /// its full message as the tooltip.</summary>
        private static Node Row(Models.User author, string sha, ulong time, string subject, Action navigate, Func<string> message)
        {
            var column = new Column { Gap = Spacing.Xs, Padding = Metrics.ListRow() };
            var top = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
            top.Add(new Avatar(16, menu: false) { User = author }.View);
            var name = new TextBlock(author.Name) { MaxLines = 1 };
            name.Grow = 1;
            name.Shrink = 1;
            name.MinWidth = 0;
            top.Add(name);
            var link = new Row();
            link.Add(new TextBlock(sha[..10]) { TextStyle = TextStyle.Monospace, TextColor = Color.FromRgb(255, 140, 0) });
            link.Clicked += navigate;
            link.ToolTip = sha;
            link.Shrink = 0;
            top.Add(link);
            // The author's name gives way; the time keeps its one line.
            var when = new TextBlock(Models.DateTimeFormat.Format(time)) { TextColor = SemanticColor.SecondaryLabel, MaxLines = 1 };
            when.Shrink = 0;
            top.Add(when);
            column.Add(top);
            var line = new TextBlock(subject) { MaxLines = 1 };
            column.Add(line);
            // The full message is git's to tell; asked for once the row shows.
            var gone = false;
            column.Destroyed += () => gone = true;
            _ = Task.Run(message).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                    Application.Post(() =>
                    {
                        if (!gone && !column.IsDestroyed)
                            line.ToolTip = t.Result;
                    });
            });
            return column;
        }

        /// <summary>Upstream's single revision: tabs for its change and its
        /// content (upstream's switch), and checking the file out as it was.</summary>
        private static Node Single(ViewModels.FileHistoriesSingleRevision vm)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Sm };
            column.Grow = 1;
            var tabs = new TabView();
            tabs.Grow = 1;
            tabs.MinHeight = 0;
            var change = new Column { AlignItems = Align.Stretch };
            var content = new Column { AlignItems = Align.Stretch };
            tabs.Add(change);
            tabs.Add(content);
            tabs.TabTitles = [Popups.ButtonText("FileHistory.FileChange"), Popups.ButtonText("FileHistory.FileContent")];
            tabs.SelectedIndex = vm.IsDiffMode ? 0 : 1;
            tabs.SelectionChanged += index => vm.IsDiffMode = index == 0;
            // Each tab keeps its editor from one revision to the next.
            var filePane = new CodePane();
            content.Add(filePane.Node);
            var diffPane = DiffView.Create(vm, nameof(vm.ViewContent), () => vm.ViewContent as ViewModels.DiffContext, rememberPlaces: true);
            change.Add(diffPane);
            Node shown = null;
            Bind.OneWay(vm, nameof(vm.ViewContent), () => vm.ViewContent, value =>
            {
                shown?.Destroy();
                shown = null;
                if (value is ViewModels.FileHistoriesRevisionFile file)
                {
                    shown = File(vm, file, filePane);
                    filePane.Top.Add(shown);
                }
                else
                {
                    filePane.HideCode();
                    if (value is not ViewModels.DiffContext)
                    {
                        shown = Empty();
                        filePane.Top.Add(shown);
                    }
                }
            }, owner: tabs);
            column.Add(tabs);
            var buttons = new Row { JustifyContent = Justify.End, Gap = Metrics.DialogButtonGap };
            var reset = new Button(App.Text("ChangeCM.CheckoutThisRevision"));
            // Upstream's alert once it's done.
            reset.Clicked += async () =>
            {
                await vm.ResetToSelectedRevisionAsync();
                await Dialogs.AlertAsync("Reset to selected revision successfully.", "", AlertStyle.Info, [Popups.ButtonText("Sure")], Shown);
            };
            buttons.Add(reset);
            column.Add(buttons);
            return column;
        }

        /// <summary>The file at that revision: its path with the open button
        /// over it, as the Files tab shows one.</summary>
        private static Node File(ViewModels.FileHistoriesSingleRevision vm, ViewModels.FileHistoriesRevisionFile file, CodePane pane)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            column.Grow = 1;
            var header = new Row { AlignItems = Align.Center, Gap = Spacing.Xs, Padding = new Edges(Spacing.Xs, Spacing.Xs) };
            var path = new TextBlock(file.Path) { TextStyle = TextStyle.Caption, MaxLines = 1 };
            path.Grow = 1;
            path.Shrink = 1;
            path.MinWidth = 0;
            header.Add(path);
            if (file.CanOpenWithDefaultEditor)
            {
                var open = new Button(App.Text("Open"))
                {
                    IsIconOnly = true,
                    Style = ButtonStyle.Borderless,
                    ToolTip = App.Text("Open"),
                };
                open.SetIcon(Icons.Get("OpenWith", 12));
                open.Clicked += () => _ = vm.OpenWithDefaultEditorAsync();
                header.Add(open);
            }
            column.Add(header);
            if (file.Content is Models.RevisionTextFile text)
                // The revision's text is what tells them apart: same text, same place.
                pane.Code().ShowFile(text.FileName, text.Content ?? "", $"{text.FileName}:{(text.Content ?? "").GetHashCode()}");
            else
            {
                pane.HideCode();
                column.Add(RevisionFiles.Shown(file.Content, file.Path));
            }
            return column;
        }

        /// <summary>Upstream's two revisions compared: each side, swapping
        /// them, saving the difference as a patch, and the diff.</summary>
        private static Node Compared(ViewModels.FileHistoriesCompareRevisions vm)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Sm };
            column.Grow = 1;
            var header = new Row { AlignItems = Align.Stretch, Gap = Spacing.Sm };
            header.Add(Side(vm, nameof(vm.StartPoint), () => vm.StartPoint));
            var swap = new Button(App.Text("Diff.SwapCommits"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Diff.SwapCommits"),
            };
            swap.SetIcon(Icons.Get("Compare", 16));
            swap.AlignSelf = Align.Center;
            swap.Clicked += vm.Swap;
            header.Add(swap);
            header.Add(Side(vm, nameof(vm.EndPoint), () => vm.EndPoint));
            var patch = new Button(App.Text("Diff.SaveAsPatch"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Diff.SaveAsPatch"),
            };
            patch.SetIcon(Icons.Get("Save", 16));
            patch.Clicked += async () =>
            {
                if (await Dialogs.SaveFileAsync(App.Text("FileCM.SaveAsPatch"), "changes.patch", null, null, App.MainWindow) is { } file)
                    await vm.SaveAsPatch(file);
            };
            patch.AlignSelf = Align.Center;
            header.Add(patch);
            column.Add(header);
            column.Add(DiffView.Create(vm, nameof(vm.ViewContent), () => vm.ViewContent));
            return column;
        }

        /// <summary>A side's card, both in upstream's border colour.</summary>
        private static Node Side(ViewModels.FileHistoriesCompareRevisions vm, string property, Func<Models.FileVersion> point)
        {
            var holder = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            Bind.OneWay(vm, property, point, version =>
            {
                foreach (var child in holder.Children.ToArray())
                    child.Destroy();
                if (version == null)
                    return;
                var top = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
                top.Add(new Avatar(16, menu: false) { User = version.Author }.View);
                var author = new TextBlock(version.Author.Name) { MaxLines = 1 };
                author.Shrink = 1;
                author.MinWidth = 0;
                top.Add(author);
                top.Add(new TextBlock(version.SHA[..10]) { TextStyle = TextStyle.Monospace, TextColor = Color.FromRgb(255, 140, 0) });
                top.Add(new TextBlock(Models.DateTimeFormat.Format(version.AuthorTime)) { TextColor = SemanticColor.SecondaryLabel });
                holder.Add(top);
                holder.Add(new TextBlock(version.Subject) { MaxLines = 1 });
            }, owner: holder);
            return RevisionCompare.Card(SemanticColor.Separator, holder);
        }

        /// <summary>Upstream's empty side: its history icon.</summary>
        private static Node Empty()
        {
            var column = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center };
            column.Grow = 1;
            column.Add(Symbol("Histories", 64, SemanticColor.SecondaryLabel));
            return column;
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
