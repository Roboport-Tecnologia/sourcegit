using System;
using System.Collections.Generic;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// A repository's page, upstream's <c>Views/Repository.axaml</c> and
    /// <c>RepositoryToolbar.axaml</c>: the toolbar band, then the rail that
    /// picks the page (history, local changes, stashes), the sidebar of
    /// branches, remotes, tags, submodules and worktrees, and the page,
    /// split by the platform's divider.
    /// </summary>
    public static class Repository
    {
        public static Node Create(ViewModels.Repository vm)
        {
            var page = new Column { AlignItems = Align.Stretch };
            page.Grow = 1;
            page.Add(Toolbar(vm));

            var body = new Row { AlignItems = Align.Stretch };
            body.Grow = 1;
            body.Add(Rail(vm));

            // Upstream's sidebar width is a preference, 250 points until
            // the user drags it; it's at least 200, and the page 100. On
            // Windows the default opens 320 wide: WinUI's buttons are wider
            // than upstream's, and at 250 the headers' titles were cut down
            // to make room for their buttons. A width the user dragged to
            // is kept.
            var layout = ViewModels.Preferences.Instance.Layout;
            var sidebarWidth = OperatingSystem.IsWindows() && layout.RepositorySidebarWidth == 250 ? 320 : layout.RepositorySidebarWidth;
            var split = new SplitView { Value = sidebarWidth };
            split.Grow = 1;
            split.NumberChanged += width => layout.RepositorySidebarWidth = width;
            // While searching commits, upstream's search panel takes the
            // sidebar's place.
            var left = new Column { AlignItems = Align.Stretch };
            left.MinWidth = 200;
            var sidebar = Sidebar(vm);
            sidebar.Grow = 1;
            sidebar.MinHeight = 0;
            left.Add(sidebar);
            var search = CommitSearch.Create(vm.Histories.SearchCommitContext);
            search.Grow = 1;
            search.MinHeight = 0;
            left.Add(search);
            // Upstream's sidebar shows beside the history and the local
            // changes (unless the user collapsed it there), not the
            // stashes; the split collapses it.
            void ShowLeft()
            {
                var searching = vm.Histories.IsSearchingCommits;
                var page = vm.SelectedViewIndex;
                sidebar.IsHidden = searching;
                search.IsHidden = !searching;
                left.IsHidden = !(page == 0 || (page == 1 && !layout.IsSidebarCollapsedInLocalChanges));
            }
            Bind.OneWay(vm.Histories, nameof(vm.Histories.IsSearchingCommits), () => 0, _ => ShowLeft(), owner: left);
            Bind.OneWay(vm, nameof(vm.SelectedViewIndex), () => 0, _ => ShowLeft(), owner: left);
            Bind.OneWay(layout, nameof(layout.IsSidebarCollapsedInLocalChanges), () => 0, _ => ShowLeft(), owner: left);
            split.Add(left);
            var right = Page(vm);
            right.MinWidth = 100;
            split.Add(right);
            // Upstream's in-progress bar spans the sidebar and the page.
            var main = new Column { AlignItems = Align.Stretch };
            main.Grow = 1;
            main.Add(InProgressBar(vm));
            main.Add(split);
            body.Add(main);
            page.Add(body);
            return page;
        }

        /// <summary>
        /// Upstream's toolbar band, as high as its buttons and the window's header,
        /// as the welcome page's: the external tools, logs and statistics on
        /// the left; fetch, pull, push, stash and patch, then a new branch,
        /// Git-Flow, LFS, bisect, custom actions and cleanup in the middle;
        /// the current branch and a way back to it on the right.
        /// </summary>
        private static Node Toolbar(ViewModels.Repository vm)
        {
            // Its buttons and lines are Metrics.SpaceToolbar apart, twice
            // the large step on macOS.
            var band = new Row { JustifyContent = Justify.SpaceBetween, AlignItems = Align.Center, Gap = Spacing.Sm, Padding = Metrics.Band, IsHeader = true, HeaderEdge = HeaderEdge.Hard };
            // Its height stays when the page below is taller than the
            // window (a long list in the sidebar) and shrinks to fit.
            band.Shrink = 0;

            var start = new Row { AlignItems = Align.Center };
            start.Grow = 1;
            AddMenu(start, "OpenWith", "Repository.OpenWithExternalTools", () => ToolbarMenus.OpenWith(vm));
            Add(start, "Logs", 14, "Repository.ViewLogs", () => Logs.Show(vm));
            Add(start, "Statistics", 13, "Repository.Statistics", () => Statistics.Show(vm));
            Metrics.SpaceToolbar(start);
            band.Add(start);

            var middle = new Row { AlignItems = Align.Center };
            var sync = new Row { AlignItems = Align.Center };
            Add(sync, "Fetch", 14, "Fetch", () => _ = vm.FetchAsync(false));
            if (!vm.IsBare)
                Add(sync, "Pull", 14, "Pull", () => _ = vm.PullAsync(false));
            Add(sync, "Push", 14, "Push", () => _ = vm.PushAsync(false));
            if (!vm.IsBare)
            {
                Add(sync, "Stashes.Add", 14, "Stash", () => _ = vm.StashAllAsync(false));
                Add(sync, "ApplyPatch", 14, "Apply.Title", vm.ApplyPatch);
            }
            Metrics.SpaceToolbar(sync);
            middle.Add(sync);
            // Upstream's line between syncing and the rest, 16 high.
            var line = new Separator { Orientation = Orientation.Vertical };
            line.Height = 16;
            middle.Add(line);
            var tools = new Row { AlignItems = Align.Center };
            Add(tools, "Branch.Add", 14, "CreateBranch", vm.CreateNewBranch);
            if (!vm.IsBare)
            {
                AddMenu(tools, "GitFlow", "GitFlow", () => ToolbarMenus.GitFlow(vm));
                AddMenu(tools, "LFS", "GitLFS", () => ToolbarMenus.LFS(vm));
                Add(tools, "Bisect", 14, "Bisect", () => _ = StartBisect(vm));
            }
            AddMenu(tools, "Action", "Repository.CustomActions", () => ToolbarMenus.CustomActions(vm));
            Add(tools, "Clean", 14, "Repository.Clean", () => _ = vm.CleanupAsync());
            Metrics.SpaceToolbar(tools);
            middle.Add(tools);
            Metrics.SpaceToolbar(middle);
            band.Add(middle);

            var end = new Row { AlignItems = Align.Center, JustifyContent = Justify.End, Gap = Spacing.Sm };
            end.Grow = 1;
            end.Add(new SymbolIcon { IconSize = 13 }.With(Icons.Get("Branch")));
            var branch = new TextBlock();
            Bind.OneWay(vm, nameof(vm.CurrentBranch), () => vm.CurrentBranch?.Name ?? "--", name =>
            {
                branch.Text = name;
                branch.ToolTip = name;
            }, owner: band);
            end.Add(branch);
            Add(end, "Target", 13, "Repository.NavigateToCurrentHead", () =>
            {
                if (vm.CurrentBranch is { } head)
                    vm.NavigateToCommit(head.Head);
            });
            // Upstream's: only the current branch and its upstream in the
            // history, until a branch or tag filter is set.
            var focus = new ToggleButton(App.Text("Repository.FocusOnCurrentBranch"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Repository.FocusOnCurrentBranch"),
            }.With(Icons.Get("Magic", 14));
            Bind.OneWay(vm, nameof(vm.FocusOnCurrentBranch), () => vm.FocusOnCurrentBranch, on => focus.IsChecked = on, owner: focus);
            focus.Toggled += on => vm.FocusOnCurrentBranch = on;
            end.Add(focus);
            // The history's own buttons, while it's the page showing, as
            // upstream's sit over the history.
            var history = new Row { AlignItems = Align.Center };
            var divider = new Separator { Orientation = Orientation.Vertical };
            divider.Height = 16;
            history.Add(divider);
            HistoryOptions.AddTo(history, vm.Histories);
            Bind.OneWay(vm, nameof(vm.SelectedViewIndex), () => vm.SelectedViewIndex, page => history.IsHidden = page != 0, owner: history);
            Metrics.SpaceToolbar(history);
            end.Add(history);
            band.Add(end);
            return band;

            static void Add(Container group, string icon, float size, string text, Action command)
            {
                var button = new Button(App.Text(text))
                {
                    IsIconOnly = true,
                    Style = ButtonStyle.Borderless,
                    ToolTip = App.Text(text),
                    IsEnabled = command != null,
                }.With(Icons.Get(icon, size));
                if (command != null)
                    button.Clicked += command;
                group.Add(button);
            }

            // Upstream's menus, built as they open as upstream's are.
            static void AddMenu(Container group, string icon, string text, Func<IReadOnlyList<MenuEntry>> menu)
            {
                var button = new MenuButton(App.Text(text))
                {
                    IsIconOnly = true,
                    Style = ButtonStyle.Borderless,
                    ToolTip = App.Text(text),
                    MenuBuilder = menu,
                }.With(Icons.Get(icon, 14));
                group.Add(button);
            }
        }

        /// <summary>Upstream's <c>StartBisect</c>: refused with local
        /// changes or a bisect already running.</summary>
        private static async System.Threading.Tasks.Task StartBisect(ViewModels.Repository vm)
        {
            if (vm.IsBisectCommandRunning || vm.InProgressContext != null || !vm.CanCreatePopup())
                return;
            if (vm.LocalChangesCount > 0)
                vm.SendNotification("You have un-committed local changes. Please discard or stash them first.", true);
            else if (vm.BisectState != Models.BisectState.None)
                vm.SendNotification("Bisect is running! Please abort it before starting a new one.", true);
            else
                await vm.ExecBisectCommandAsync("start");
        }

        /// <summary>Upstream's badge: a count (999+ at most) on an accent
        /// pill, 10 points; drawn, with the platform's text on it, as the
        /// ref labels are, in the platform's colour for text on its accent
        /// (upstream's white had too little contrast on Windows' light
        /// accent in the dark theme). A click on it picks its page, as one
        /// beside it does.</summary>
        private static Node Badge(ViewModels.Repository vm, string property, Func<int> count, Action pick)
        {
            var badge = new Row { AlignItems = Align.Center, Padding = new Edges(Spacing.None, Spacing.Xs), Position = Position.Absolute, Inset = new Edges(4, 4, Length.Auto, Length.Auto) };
            badge.Height = 14;
            badge.Add(Pill());
            var text = new TextBlock("") { TextStyle = TextStyle.Caption, TextColor = SemanticColor.OnAccent };
            badge.Add(text);
            badge.Clicked += pick;
            Bind.OneWay(vm, property, count, n =>
            {
                badge.IsHidden = n == 0;
                text.Text = n > 999 ? "999+" : n.ToString();
            }, owner: badge);
            return badge;
        }

        private static DrawnView Pill() =>
            new(default, (canvas, size) => canvas.FillRect(new Rect(0, 0, size.Width, size.Height), SemanticColor.Accent, size.Height / 2))
            {
                DebugName = "RailBadge",
                Position = Position.Absolute,
                Inset = new Edges(0),
            };

        /// <summary>
        /// Upstream's rail, as wide as its buttons: the history (its dashboard),
        /// the local changes and the stashes, one of them chosen. Here
        /// they're the platform's toggle buttons, the chosen one pressed.
        /// </summary>
        private static Node Rail(ViewModels.Repository vm)
        {
            // Upstream's items: 41 by 42 points, the platform's smallest
            // spacing from everything (AppKit draws a button that tall as
            // its flexible push button); their icons are the 16 points a
            // button's icon has, upstream's 18.
            // The window's navigation, which upstream sets apart from the
            // branches beside it: on Windows, on the chosen tab's layer, as
            // the toolbar band is.
            var rail = new Column { AlignItems = Align.Center, Gap = Spacing.Sm, Padding = Spacing.Xs, IsSidebarPane = true };
            var pages = new List<(string Icon, string Text)> { ("Dashboard", "Dashboard") };
            if (!vm.IsBare)
            {
                pages.Add(("Changes", "WorkingCopy"));
                pages.Add(("Stashes", "Stashes"));
            }
            var buttons = new List<ToggleButton>();
            for (var i = 0; i < pages.Count; i++)
            {
                var index = i;
                var button = new ToggleButton(App.Text(pages[i].Text))
                {
                    IsIconOnly = true,
                    ToolTip = App.Text(pages[i].Text),
                }.With(Icons.Get(pages[i].Icon, 16));
                button.MinWidth = 41;
                button.MinHeight = 42;
                // Pressing the chosen one again keeps it chosen.
                button.Toggled += _ => vm.SelectedViewIndex = index;
                buttons.Add(button);
                var item = new Container();
                item.Add(button);
                // Upstream's counts in the corner: the local changes (and
                // the orange mark while something's in progress), the stashes.
                if (index == 1)
                {
                    item.Add(Badge(vm, nameof(vm.LocalChangesCount), () => vm.LocalChangesCount, () => vm.SelectedViewIndex = index));
                    var busy = new SymbolIcon { IconSize = 12, TextColor = SemanticColor.Warning, Position = Position.Absolute, Inset = new Edges(Length.Auto, 4, 4, Length.Auto) }.With(Icons.Get("Info"));
                    Bind.OneWay(vm, nameof(vm.InProgressContext), () => vm.InProgressContext, c => busy.IsHidden = c == null, owner: busy);
                    item.Add(busy);
                }
                else if (index == 2)
                {
                    item.Add(Badge(vm, nameof(vm.StashesCount), () => vm.StashesCount, () => vm.SelectedViewIndex = index));
                }
                rail.Add(item);
            }
            Bind.OneWay(vm, nameof(vm.SelectedViewIndex), () => vm.SelectedViewIndex, chosen =>
            {
                for (var i = 0; i < buttons.Count; i++)
                    buttons[i].IsChecked = i == chosen;
            }, owner: rail);
            // Upstream's settings button at the rail's foot.
            var gap = new Column();
            gap.Grow = 1;
            rail.Add(gap);
            var settings = new Button(App.Text("Repository.Configure"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Repository.Configure"),
                Margin = new Edges(Spacing.None, Spacing.None, Spacing.Xs, Spacing.None),
            }.With(Icons.Get("Settings", 16));
            settings.Clicked += () => RepositorySettings.Show(vm);
            rail.Add(settings);
            return rail;
        }

        /// <summary>
        /// Upstream's sidebar: a field filtering branches, tags and
        /// submodules, then a group each for local branches, remotes, tags,
        /// submodules and worktrees, a header that opens and closes it over
        /// its list. Open lists are as tall as their rows, sharing the height
        /// when they don't all fit.
        /// </summary>
        private static Container Sidebar(ViewModels.Repository vm)
        {
            var sidebar = new Column { AlignItems = Align.Stretch, Padding = new Edges(Spacing.Sm, Spacing.Xs, Spacing.None, Spacing.Sm), Gap = Spacing.Xs };

            // Upstream's sidebar toggle before the filter, beside the local
            // changes, where theirs has it while the sidebar is collapsed.
            var top = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };
            var toggle = WorkingCopy.SidebarToggle();
            Bind.OneWay(vm, nameof(vm.SelectedViewIndex), () => vm.SelectedViewIndex, page => toggle.IsHidden = page != 1, owner: top);
            top.Add(toggle);
            var filter = new SearchInput { Placeholder = App.Text("Repository.Filter") };
            filter.Grow = 1;
            Bind.Search(filter, vm, nameof(vm.Filter), () => vm.Filter, v => vm.Filter = v, owner: sidebar);
            top.Add(filter);
            sidebar.Add(top);

            // The local and remote branches, as upstream shares them: as tall
            // as their rows while they fit, and when they don't, a list
            // whose rows fit in half keeps them and the other takes the
            // rest, or each takes half. A grid whose rows grow from their
            // least (a header's own height, a list's nothing) up to what's
            // in them does that, as tall as both while they fit, and gives
            // up its room after the groups below. Shrunk in proportion to
            // their rows instead, the local branches had all but vanished
            // under many remote ones. Its children space themselves
            // (Group): a hidden list's room and gap go with it.
            var branchGroups = new Container { AlignItems = Align.Stretch };
            var share = new Track(Length.Auto, Length.MaxContent);
            branchGroups.GridRows = [share, share, share, share, share, share];
            // Upstream's pinned local branches, over the others, while there are any.
            var pinned = new BranchTree(vm);
            Bind.OneWay(vm, nameof(vm.PinnedBranchTrees), () => vm.PinnedBranchTrees, trees => pinned.Nodes = trees, owner: sidebar);
            var pinnedHeader = Group(branchGroups, vm, "Pin", "Repository.PinnedBranches", nameof(vm.PinnedBranchTrees), () => $"({vm.PinnedBranchTrees?.Count ?? 0})",
                nameof(vm.IsPinnedBranchGroupExpanded), () => vm.IsPinnedBranchGroupExpanded, v => vm.IsPinnedBranchGroupExpanded = v,
                pinned.View, () => pinned.RowCount, fit => pinned.RowsChanged += fit, [], branches: true);
            var local = new BranchTree(vm);
            Bind.OneWay(vm, nameof(vm.LocalBranchTrees), () => vm.LocalBranchTrees, trees => local.Nodes = trees, owner: sidebar);
            var localHeader = Group(branchGroups, vm, "Local", "Repository.LocalBranches", nameof(vm.LocalBranchesCount), () => $"({vm.LocalBranchesCount})",
                nameof(vm.IsLocalBranchGroupExpanded), () => vm.IsLocalBranchGroupExpanded, v => vm.IsLocalBranchGroupExpanded = v,
                local.View, () => local.RowCount, fit => local.RowsChanged += fit, [SortButton(vm, nameof(vm.IsSortingLocalBranchByName), () => vm.IsSortingLocalBranchByName,
                    v => vm.IsSortingLocalBranchByName = v, "Repository.BranchSort",
                    "Repository.BranchSort.ByName", "Repository.BranchSort.ByCommitterDate")], branches: true);

            var remotes = new BranchTree(vm);
            Bind.OneWay(vm, nameof(vm.RemoteBranchTrees), () => vm.RemoteBranchTrees, trees => remotes.Nodes = trees, owner: sidebar);
            Group(branchGroups, vm, "Remotes", "Repository.Remotes", nameof(vm.Remotes), () => $"({vm.Remotes?.Count ?? 0})",
                nameof(vm.IsRemoteGroupExpanded), () => vm.IsRemoteGroupExpanded, v => vm.IsRemoteGroupExpanded = v,
                remotes.View, () => remotes.RowCount, fit => remotes.RowsChanged += fit, [SortButton(vm, nameof(vm.IsSortingRemoteBranchByName), () => vm.IsSortingRemoteBranchByName,
                    v => vm.IsSortingRemoteBranchByName = v, "Repository.BranchSort",
                    "Repository.BranchSort.ByName", "Repository.BranchSort.ByCommitterDate"),
                    HeaderButton("Remote.Add", "Repository.Remotes.Add", vm.AddRemote)], branches: true);
            sidebar.Add(branchGroups);
            // The local branches' header spaces itself from the pinned group only
            // while that shows.
            Bind.OneWay(vm, nameof(vm.HasPinnedBranches), () => vm.HasPinnedBranches, any =>
            {
                pinnedHeader.IsHidden = !any;
                localHeader.Margin = any ? new Edges(Spacing.Xs, Spacing.None, Spacing.None, Spacing.None) : new Edges(0);
            }, owner: sidebar);

            // Several at once, as upstream's: deleting them. Upstream's
            // visible tags (the filter applied), as a list or the platform's
            // tree, whose folders upstream remembers open.
            ItemTree tags = null;
            tags = new ItemTree(TagKey, item => TagRow(vm, item, () => TagsMenu(vm, tags.View, item)),
                item => item is ViewModels.TagTreeNode { IsFolder: true } n ? n.Children.Cast<object>().ToList() : null);
            tags.View.SelectionMode = SelectionMode.Multiple;
            Bind.OneWay(vm, nameof(vm.VisibleTags), () => vm.VisibleTags, visible =>
            {
                switch (visible)
                {
                    case ViewModels.TagCollectionAsTree tree:
                        tags.Show(tree.Tree, n => n.IsFolder, n => n.IsExpanded, n => n.Children);
                        break;
                    case ViewModels.TagCollectionAsList list:
                        tags.Show(list.TagItems, _ => false, _ => false, _ => []);
                        break;
                    default:
                        tags.Show<object>([], _ => false, _ => false, _ => []);
                        break;
                }
            }, owner: sidebar);
            tags.View.SelectionChanged += selected =>
            {
                if (selected is [var item] && TagOf(item) is { } tag)
                    vm.NavigateToCommit(tag.SHA);
            };
            tags.View.ItemActivated += item =>
            {
                if (item is ViewModels.TagTreeNode { IsFolder: true } folder && vm.VisibleTags is ViewModels.TagCollectionAsTree tree)
                {
                    tree.ToggleExpand(folder);
                    tags.Reopen();
                }
            };
            // Upstream's folders follow the user's opening and closing in
            // the platform's tree: toggled, as upstream's toggle does, which
            // remembers it.
            tags.View.ExpandedChanged += (item, open) =>
            {
                if (item is ViewModels.TagTreeNode { IsFolder: true } folder && folder.IsExpanded != open
                    && vm.VisibleTags is ViewModels.TagCollectionAsTree tree)
                    tree.ToggleExpand(folder);
                tags.Recount();
            };
            Group(sidebar, vm, "Tags", "Repository.Tags", nameof(vm.Tags), () => $"({vm.Tags?.Count ?? 0})",
                nameof(vm.IsTagGroupExpanded), () => vm.IsTagGroupExpanded, v => vm.IsTagGroupExpanded = v,
                tags.View, () => tags.RowCount, fit => tags.RowsChanged += fit, [TreeToggle(vm, nameof(vm.ShowTagsAsTree), () => vm.ShowTagsAsTree, v => vm.ShowTagsAsTree = v, "Repository.ShowTagsAsTree"),
                    SortButton(vm, nameof(vm.IsSortingTagsByName), () => vm.IsSortingTagsByName,
                    v => vm.IsSortingTagsByName = v, "Repository.Tags.Sort",
                    "Repository.Tags.OrderByName", "Repository.Tags.OrderByCreatorDate"),
                    HeaderButton("Tag.Add", "Repository.Tags.Add", vm.CreateNewTag)]);

            // Upstream's visible submodules, as a list or a tree.
            var submodules = new ItemTree(SubmoduleKey, item => SubmoduleRow(vm, item),
                item => item is ViewModels.SubmoduleTreeNode { IsFolder: true } n ? n.Children.Cast<object>().ToList() : null);
            submodules.View.SelectionMode = SelectionMode.Single;
            Bind.OneWay(vm, nameof(vm.VisibleSubmodules), () => vm.VisibleSubmodules, visible =>
            {
                switch (visible)
                {
                    case ViewModels.SubmoduleCollectionAsTree tree:
                        submodules.Show(tree.Tree, n => n.IsFolder, n => n.IsExpanded, n => n.Children);
                        break;
                    case ViewModels.SubmoduleCollectionAsList list:
                        submodules.Show(list.Submodules, _ => false, _ => false, _ => []);
                        break;
                    default:
                        submodules.Show<object>([], _ => false, _ => false, _ => []);
                        break;
                }
            }, owner: sidebar);
            submodules.View.ItemActivated += item =>
            {
                if (item is ViewModels.SubmoduleTreeNode { IsFolder: true } folder && vm.VisibleSubmodules is ViewModels.SubmoduleCollectionAsTree tree)
                {
                    tree.ToggleExpand(folder);
                    submodules.Reopen();
                }
            };
            submodules.View.ExpandedChanged += (item, open) =>
            {
                if (item is ViewModels.SubmoduleTreeNode { IsFolder: true } folder && folder.IsExpanded != open
                    && vm.VisibleSubmodules is ViewModels.SubmoduleCollectionAsTree tree)
                    tree.ToggleExpand(folder);
                submodules.Recount();
            };
            Group(sidebar, vm, "Submodules", "Repository.Submodules", nameof(vm.Submodules), () => $"({vm.Submodules?.Count ?? 0})",
                nameof(vm.IsSubmoduleGroupExpanded), () => vm.IsSubmoduleGroupExpanded, v => vm.IsSubmoduleGroupExpanded = v,
                submodules.View, () => submodules.RowCount, fit => submodules.RowsChanged += fit, [TreeToggle(vm, nameof(vm.ShowSubmodulesAsTree), () => vm.ShowSubmodulesAsTree, v => vm.ShowSubmodulesAsTree = v, "Repository.ShowSubmodulesAsTree"),
                    HeaderButton("Submodule.Add", "Repository.Submodules.Add", vm.AddSubmodule)],
                [HeaderButton("Loading", "Repository.Submodules.Update", vm.UpdateSubmodules)]);

            // A refresh brings new worktrees: their rows are made again.
            var worktrees = new ListView<ViewModels.Worktree>(w => WorktreeRow(vm, w), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 24)
            {
                SelectionMode = SelectionMode.Single,
                ItemComparer = KeyComparer.By((ViewModels.Worktree w) => w.FullPath),
            };
            Action worktreesChanged = null;
            Bind.OneWay(vm, nameof(vm.Worktrees), () => (IReadOnlyList<ViewModels.Worktree>)vm.Worktrees ?? [], visible =>
            {
                worktrees.Items = visible;
                worktreesChanged?.Invoke();
            }, owner: sidebar);
            Group(sidebar, vm, "Worktree", "Repository.Worktrees", nameof(vm.Worktrees), () => $"({vm.Worktrees?.Count ?? 0})",
                nameof(vm.IsWorktreeGroupExpanded), () => vm.IsWorktreeGroupExpanded, v => vm.IsWorktreeGroupExpanded = v,
                worktrees, () => worktrees.Items.Count, fit => worktreesChanged += fit, [HeaderButton("Worktree.Add", "Repository.Worktrees.Add", vm.AddWorktree)],
                [HeaderButton("Loading", "Repository.Worktrees.Prune", () => _ = vm.PruneWorktreesAsync())]);

            // One selection in the sidebar: picking in a list unselects the
            // others, as upstream's lists do.
            var clears = new List<Action>
            {
                () => local.View.SelectedItems = [],
                () => pinned.View.SelectedItems = [],
                () => remotes.View.SelectedItems = [],
                () => tags.View.SelectedItems = [],
                () => submodules.View.SelectedItems = [],
                () => worktrees.SelectedItems = [],
            };
            void Only(int index)
            {
                for (var i = 0; i < clears.Count; i++)
                {
                    if (i != index)
                        clears[i]();
                }
            }
            local.View.SelectionChanged += s => { if (s.Count > 0) Only(0); };
            remotes.View.SelectionChanged += s => { if (s.Count > 0) Only(1); };
            tags.View.SelectionChanged += s => { if (s.Count > 0) Only(2); };
            submodules.View.SelectionChanged += s => { if (s.Count > 0) Only(3); };
            worktrees.SelectionChanged += s => { if (s.Count > 0) Only(4); };
            pinned.View.SelectionChanged += s => { if (s.Count > 0) Only(5); };
            return sidebar;
        }

        /// <summary>
        /// One of the sidebar's groups: upstream's <c>group_expander</c>, 28
        /// points high, opening and closing at a click anywhere on it but its
        /// buttons: an expander, the group's icon (11 points, in the
        /// secondary colour), its name and count in bold, also secondary,
        /// and its buttons at the end (<paramref name="withRows"/>' only
        /// while it has rows, before the others); then its list, while it's
        /// open. The lists don't count their rows: <paramref name="rows"/>
        /// does, and <paramref name="watch"/> is given what to call when
        /// that may have changed.
        /// </summary>
        private static Row Group(Container sidebar, ViewModels.Repository vm, string icon, string title,
            string countProperty, Func<string> count, string expandedProperty, Func<bool> expanded, Action<bool> setExpanded,
            Node list, Func<int> rows, Action<Action> watch, Node[] buttons, Node[] withRows = null, bool branches = false)
        {
            var header = new Row { AlignItems = Align.Center, Gap = Spacing.Xs, Padding = new Edges(Spacing.Xs, Spacing.None) };
            header.Shrink = 0;
            var expander = new Button(App.Text(title)) { IsIconOnly = true, Style = ButtonStyle.Borderless };
            expander.Clicked += () => setExpanded(!expanded());
            // The whole header opens and closes it, as upstream's toggle
            // button does; the expander is the keyboard's way.
            header.Clicked += () => setExpanded(!expanded());
            header.Add(expander);
            header.Add(new SymbolIcon { IconSize = 11, TextColor = SemanticColor.SecondaryLabel }.With(Icons.Get(icon)));
            // One line, as upstream's: a narrow sidebar cuts it off, and
            // the buttons after it keep their room.
            header.Add(new TextBlock(App.Text(title)) { TextColor = SemanticColor.SecondaryLabel, FontWeight = FontWeight.Bold, MaxLines = 1 });
            var counter = new TextBlock { TextColor = SemanticColor.SecondaryLabel, FontWeight = FontWeight.Bold };
            Bind.OneWay(vm, countProperty, count, v => counter.Text = v, owner: header);
            header.Add(counter);
            var space = new Column();
            space.Grow = 1;
            header.Add(space);
            withRows ??= [];
            var actions = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            foreach (var button in withRows)
                actions.Add(button);
            foreach (var button in buttons)
                actions.Add(button);
            header.Add(actions);
            // The branches' grid has no gap: each of its own spaces itself,
            // after the first header.
            if (branches && sidebar.Any())
                header.Margin = new Edges(Spacing.Xs, Spacing.None, Spacing.None, Spacing.None);
            sidebar.Add(header);

            // As tall as its rows, as upstream's: a list mitsuami doesn't
            // size is, however high the platform makes them. When the open
            // groups don't all fit, upstream's tags, submodules and
            // worktrees give up their room first, down to 120 points each
            // (or, if fewer, their rows at 24 points each, which a row, its
            // content and Metrics.RowInset, is never under: a floor above
            // the rows would hold the list taller than them), and the
            // branches share what's left (Sidebar); each list then scrolls.
            // An open group without rows shows nothing under its header.
            void Fit()
            {
                var count = rows();
                list.MinHeight = branches ? 0 : Math.Min(120, count * 24);
                list.Shrink = branches ? 1 : 1000;
                list.IsHidden = !(expanded() && count > 0);
                foreach (var button in withRows)
                    button.IsHidden = count == 0;
            }
            Fit();
            watch(Fit);
            Bind.OneWay(vm, expandedProperty, expanded, open =>
            {
                expander.SetIcon(open ? Welcome.s_open : Welcome.s_closed);
                Fit();
            }, owner: header);
            if (branches)
                list.Margin = new Edges(Spacing.Xs, Spacing.None, Spacing.None, Spacing.None);
            sidebar.Add(list);
            return header;
        }

        /// <summary>A group header's button. As the toolbar's: upstream's
        /// 12-point icons in 14-point buttons came out too small beside the
        /// platform's text.</summary>
        private static Button HeaderButton(string icon, string text, Action command)
        {
            var button = new Button(App.Text(text))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text(text),
            }.With(Icons.Get(icon, 14));
            button.Clicked += command;
            return button;
        }

        /// <summary>Upstream's sort button: by name or by date, its icon
        /// the order chosen, a menu of the two with the chosen one checked.</summary>
        private static MenuButton SortButton(ViewModels.Repository vm, string property, Func<bool> byName, Action<bool> setByName,
            string text, string nameText, string dateText)
        {
            var button = new MenuButton(App.Text(text))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text(text),
                MenuBuilder = () =>
                [
                    new MenuItem(App.Text(nameText), () => setByName(true)) { IsChecked = byName(), IsRadio = true },
                    new MenuItem(App.Text(dateText), () => setByName(false)) { IsChecked = !byName(), IsRadio = true },
                ],
            };
            Bind.OneWay(vm, property, byName, name => button.SetIcon(Icons.Get(name ? "OrderByName" : "OrderByTime", 14)), owner: button);
            return button;
        }

        /// <summary>The tags selected, the row right-clicked among them (or
        /// alone if it isn't), as upstream's menus take them. A refresh
        /// brings new tags, submodules and worktrees, and the selection can
        /// still hold the old ones: menus act on what has their names now.</summary>
        private static IReadOnlyList<MenuEntry> TagsMenu(ViewModels.Repository vm, TreeView<object> list, object item)
        {
            if (TagOf(item) is not { } clicked)
                return [];
            var all = vm.Tags ?? [];
            var selected = new List<Models.Tag>();
            foreach (var tag in list.SelectedItems.Select(TagOf).Where(t => t != null))
            {
                if (all.Find(t => t.Name == tag.Name) is { } now)
                    selected.Add(now);
            }
            if (selected.Find(t => t.Name == clicked.Name) == null)
                selected = all.FindAll(t => t.Name == clicked.Name);
            return SidebarMenus.Tags(vm, selected);
        }

        private static Models.Tag TagOf(object item) => item switch
        {
            ViewModels.TagListItem i => i.Tag,
            ViewModels.TagTreeNode n => n.Tag,
            Models.Tag t => t,
            _ => null,
        };

        /// <summary>Upstream's toggle in a group's header: its items as a
        /// tree of their folders, or a list.</summary>
        private static Node TreeToggle(ViewModels.Repository vm, string property, Func<bool> get, Action<bool> set, string tip)
        {
            var toggle = new ToggleButton(App.Text(tip))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text(tip),
            }.With(Icons.Get("Tree", 12));
            Bind.OneWay(vm, property, get, on => toggle.IsChecked = on, owner: toggle);
            toggle.Toggled += set;
            return toggle;
        }

        private static string TagKey(object item) => item switch
        {
            ViewModels.TagTreeNode { IsFolder: true } n => $"folder {n.FullPath}",
            _ when TagOf(item) is { } tag => $"tag {tag.Name}",
            _ => item.GetHashCode().ToString(),
        };

        private static string SubmoduleKey(object item) => item switch
        {
            ViewModels.SubmoduleTreeNode n => $"{(n.IsFolder ? "folder" : "module")} {n.FullPath}",
            Models.Submodule m => $"module {m.Path}",
            _ => item.GetHashCode().ToString(),
        };

        /// <summary>
        /// A sidebar group's tree (the tags, the submodules): upstream's
        /// nodes in the platform's tree, the folders open as upstream has
        /// them. The tree doesn't count its rows: this does, from the nodes
        /// and the open folders, for the sidebar to size the group.
        /// </summary>
        private sealed class ItemTree(Func<object, string> key, Func<object, Node> row, Func<object, IEnumerable<object>> children)
        {
            private Func<List<object>> _open = () => [];
            private Func<int> _count = () => 0;

            // Kept by upstream's name or path, as a refresh makes new nodes: a
            // row and its selection stay with them.
            public TreeView<object> View { get; } = new(row, children, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 24) { ItemComparer = KeyComparer.By(key) };

            /// <summary>The rows showing: the top nodes, and the children of
            /// each open folder.</summary>
            public int RowCount => _count();

            public event Action RowsChanged;

            /// <summary>Shows upstream's nodes: the top ones, their
            /// children, and the folders open.</summary>
            public void Show<T>(IReadOnlyList<T> roots, Func<T, bool> isFolder, Func<T, bool> isOpen, Func<T, IEnumerable<T>> children)
            {
                List<object> Open()
                {
                    var open = new List<object>();
                    void Collect(IEnumerable<T> nodes)
                    {
                        foreach (var node in nodes)
                        {
                            if (!isFolder(node))
                                continue;
                            if (isOpen(node))
                                open.Add(node);
                            Collect(children(node));
                        }
                    }
                    Collect(roots);
                    return open;
                }
                int Count(IEnumerable<T> nodes)
                {
                    var count = 0;
                    foreach (var node in nodes)
                    {
                        count++;
                        if (isFolder(node) && isOpen(node))
                            count += Count(children(node));
                    }
                    return count;
                }
                _open = Open;
                _count = () => Count(roots);
                View.Roots = roots.Cast<object>().ToList();
                View.Expand(Open());
                RowsChanged?.Invoke();
            }

            /// <summary>Upstream opened or closed a folder: the tree does.</summary>
            public void Reopen()
            {
                View.Expand(_open());
                RowsChanged?.Invoke();
            }

            /// <summary>The user opened or closed a folder in the tree.</summary>
            public void Recount() => RowsChanged?.Invoke();
        }

        /// <summary>A tag's row, or a folder of tags with its count, after
        /// the platform's disclosure and indent.</summary>
        private static Node TagRow(ViewModels.Repository vm, object item, Func<IReadOnlyList<MenuEntry>> menu)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.HoverRow(Spacing.Lg, Spacing.Xs) };
            row.ContextMenuBuilder = menu;
            if (item is ViewModels.TagTreeNode { IsFolder: true } node)
            {
                Folder(row, node, () => node.IsExpanded, node.FullPath.Split('/')[^1], node.TagsCount);
                return row;
            }
            var tag = TagOf(item);
            row.Add(new SymbolIcon { IconSize = 12 }.With(Icons.Get("Tag")));
            var name = new TextBlock(item is ViewModels.TagTreeNode n ? n.FullPath.Split('/')[^1] : tag.Name) { MaxLines = 1 };
            name.Grow = 1;
            name.Shrink = 1;
            name.MinWidth = 0;
            row.Add(name);
            row.ToolTip = tag.Message ?? tag.Name;
            Func<Models.FilterMode> mode = item switch
            {
                ViewModels.TagListItem i => () => i.FilterMode,
                ViewModels.TagTreeNode t => () => t.FilterMode,
                _ => () => Models.FilterMode.None,
            };
            row.Add(FilterModeSwitch.Create(row, item as System.ComponentModel.INotifyPropertyChanged, mode, m => vm.SetTagFilterMode(tag, m)));
            return row;
        }

        /// <summary>A folder of a sidebar tree: its icon, open or closed as
        /// it is, its name and count.</summary>
        private static void Folder(Container row, System.ComponentModel.INotifyPropertyChanged node, Func<bool> open, string name, string count)
        {
            var icon = new SymbolIcon { IconSize = 12 }.With(Icons.Get("Folder"));
            row.Add(icon);
            // The row stays as the folder opens and closes.
            Bind.OneWay(node, "IsExpanded", open, now => icon.SetIcon(Icons.Get(now ? "Folder.Open" : "Folder")), owner: row);
            var text = new TextBlock(name) { MaxLines = 1 };
            text.Shrink = 1;
            text.MinWidth = 0;
            row.Add(text);
            if (!string.IsNullOrEmpty(count))
                row.Add(new TextBlock(count) { TextColor = SemanticColor.SecondaryLabel });
        }

        /// <summary>A submodule's row, or a folder of them.</summary>
        private static Node SubmoduleRow(ViewModels.Repository vm, object item)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Lg) };
            if (item is ViewModels.SubmoduleTreeNode { IsFolder: true } node)
            {
                Folder(row, node, () => node.IsExpanded, node.FullPath.Split('/')[^1], node.ChildCounter);
                return row;
            }
            var submodule = item switch
            {
                ViewModels.SubmoduleTreeNode t => t.Module,
                Models.Submodule m => m,
                _ => null,
            };
            if (submodule == null)
                return row;
            row.Add(new SymbolIcon { IconSize = 12 }.With(Icons.Get("Submodule")));
            row.Add(new TextBlock(item is ViewModels.SubmoduleTreeNode ? submodule.Path.Split('/')[^1] : submodule.Path) { MaxLines = 1 });
            row.ToolTip = submodule.Path;
            var path = submodule.Path;
            row.ContextMenuBuilder = () => vm.Submodules?.Find(s => s.Path == path) is { } now ? SidebarMenus.Submodule(vm, now) : [];
            return row;
        }

        private static Node WorktreeRow(ViewModels.Repository vm, ViewModels.Worktree worktree)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Lg) };
            row.Add(new SymbolIcon { IconSize = 12 }.With(Icons.Get("Worktree")));
            row.Add(new TextBlock(worktree.Name));
            row.ToolTip = worktree.FullPath;
            var path = worktree.FullPath;
            row.ContextMenuBuilder = () => vm.Worktrees?.Find(w => w.FullPath == path) is { } now ? SidebarMenus.Worktree(vm, now) : [];
            return row;
        }

        /// <summary>
        /// Upstream's bar over the history while bisecting:
        /// what to do next, in bold, a spinner while a command runs, and
        /// Bad, Good, Skip (while waiting for a mark) and Abort. Upstream's
        /// colour is a pale yellow in its light theme and a dark amber in
        /// its dark one: a translucent amber over the window gives each.
        /// </summary>
        private static Node BisectBar(ViewModels.Repository vm)
        {
            var bar = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Padding = Metrics.Bar };
            bar.Shrink = 0;
            bar.Add(Tint());
            var text = new TextBlock { FontWeight = FontWeight.Bold, MaxLines = 1 };
            text.Grow = 1;
            text.Width = 0;
            bar.Add(text);
            var spinner = new Spinner { IsRunning = true };
            bar.Add(spinner);
            Button Command(string title, string subcmd)
            {
                var button = new Button(App.Text(title));
                button.Clicked += async () =>
                {
                    if (!vm.IsBisectCommandRunning && vm.CanCreatePopup())
                        await vm.ExecBisectCommandAsync(subcmd);
                };
                bar.Add(button);
                return button;
            }
            var bad = Command("Bisect.Bad", "bad");
            var good = Command("Bisect.Good", "good");
            var skip = Command("Bisect.Skip", "skip");
            var abort = Command("Bisect.Abort", "reset");

            void Show()
            {
                var state = vm.BisectState;
                var running = vm.IsBisectCommandRunning;
                bar.IsHidden = state == Models.BisectState.None;
                var message = state switch
                {
                    Models.BisectState.WaitingForFirstBad => App.Text("Bisect.WaitingForFirstBad"),
                    Models.BisectState.WaitingForCheckoutAnother => App.Text("Bisect.WaitingForCheckoutAnother"),
                    Models.BisectState.WaitingForFirstGood => App.Text("Bisect.WaitingForFirstGood"),
                    Models.BisectState.WaitingForMark => App.Text("Bisect.WaitingForMark"),
                    _ => "",
                };
                text.Text = message;
                text.ToolTip = message;
                spinner.IsHidden = !running;
                bad.IsEnabled = !running && state != Models.BisectState.WaitingForCheckoutAnother;
                good.IsEnabled = !running && state is not (Models.BisectState.WaitingForFirstBad or Models.BisectState.WaitingForCheckoutAnother);
                skip.IsHidden = state != Models.BisectState.WaitingForMark;
                skip.IsEnabled = !running;
                abort.IsEnabled = !running;
            }
            Bind.OneWay(vm, nameof(vm.BisectState), () => vm.BisectState, _ => Show(), owner: bar);
            Bind.OneWay(vm, nameof(vm.IsBisectCommandRunning), () => vm.IsBisectCommandRunning, _ => Show(), owner: bar);
            return bar;
        }

        /// <summary>
        /// Upstream's bar while a cherry-pick, rebase, revert or merge is in
        /// progress, over the sidebar and the page: what's going on and the
        /// commit it's at (its short SHA in upstream's orange, the commit as
        /// its tooltip), a spinner while skipping or aborting, then Skip
        /// (for a cherry-pick, a revert, or a rebase stopped at a commit),
        /// Resolve (which shows the local changes, unless they show) and
        /// Abort. The bisect bar's colour, as upstream's.
        /// </summary>
        private static Node InProgressBar(ViewModels.Repository vm)
        {
            var bar = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Padding = Metrics.Bar };
            bar.Shrink = 0;
            bar.Add(Tint());
            var what = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };
            what.Grow = 1;
            what.Width = 0;
            var text = new TextBlock { FontWeight = FontWeight.Bold, MaxLines = 1 };
            text.Shrink = 1;
            text.MinWidth = 0;
            what.Add(text);
            var head = new TextBlock { FontWeight = FontWeight.Bold, MaxLines = 1, TextColor = Color.FromRgb(255, 140, 0) };
            head.Shrink = 0;
            what.Add(head);
            // A merge's: the source, an arrow, the current branch.
            var arrow = new TextBlock("→") { FontWeight = FontWeight.Bold };
            what.Add(arrow);
            var current = new TextBlock { FontWeight = FontWeight.Bold, MaxLines = 1, TextColor = Color.FromRgb(255, 140, 0) };
            what.Add(current);
            bar.Add(what);
            var spinner = new Spinner { IsRunning = true };
            bar.Add(spinner);
            var skip = new Button(Popups.ButtonText("Repository.Skip"));
            skip.Clicked += () => _ = vm.SkipMergeAsync();
            bar.Add(skip);
            var resolve = new Button(Popups.ButtonText("Repository.Resolve"));
            resolve.Clicked += () => vm.SelectedViewIndex = 1;
            bar.Add(resolve);
            var abort = new Button(Popups.ButtonText("Repository.Abort"));
            abort.Clicked += () => _ = vm.AbortMergeAsync();
            bar.Add(abort);

            static string Tip(Models.Commit commit) =>
                string.IsNullOrEmpty(commit.Subject) ? commit.SHA : $"{commit.Author.Name}  ·  {Models.DateTimeFormat.Format(commit.CommitterTime)}\n\n{commit.Subject}";
            void Show()
            {
                var context = vm.InProgressContext;
                bar.IsHidden = context == null;
                var (message, commit, name) = context switch
                {
                    ViewModels.CherryPickInProgress c => ($"{App.Text("InProgress.CherryPick")} {App.Text("InProgress.CherryPick.Head")}", c.Head, null),
                    ViewModels.RebaseInProgress r when r.StoppedAt != null => ($"{App.Text("InProgress.Rebase")} {App.Text("InProgress.Rebase.StoppedAt")}", r.StoppedAt, null),
                    ViewModels.RebaseInProgress => (App.Text("InProgress.Rebase"), null, null),
                    ViewModels.RevertInProgress r => ($"{App.Text("InProgress.Revert")} {App.Text("InProgress.Revert.Head")}", r.Head, null),
                    ViewModels.MergeInProgress m => ($"{App.Text("InProgress.Merge")} {App.Text("InProgress.Merge.Operating")}", m.Source, m.SourceName),
                    ViewModels.AmInProgress a => ($"{App.Text("InProgress.Am")} {a.Progress}", null, null),
                    _ => ("", (Models.Commit)null, (string)null),
                };
                text.Text = message;
                head.IsHidden = commit == null;
                if (commit != null)
                {
                    head.Text = name ?? (commit.SHA.Length > 10 ? commit.SHA[..10] : commit.SHA);
                    head.TextStyle = name == null ? TextStyle.Monospace : TextStyle.Body;
                    head.ToolTip = Tip(commit);
                }
                arrow.IsHidden = current.IsHidden = context is not ViewModels.MergeInProgress;
                if (context is ViewModels.MergeInProgress merge)
                    current.Text = merge.Current;
                skip.IsHidden = !(context is ViewModels.CherryPickInProgress or ViewModels.RevertInProgress
                    || context is ViewModels.RebaseInProgress { StoppedAt: not null } or ViewModels.AmInProgress { CanSkip: true });
                resolve.IsHidden = vm.IsWorkingCopyVisible;
                var busy = vm.IsSkippingOrAbortingMerge;
                spinner.IsHidden = !busy;
                skip.IsEnabled = !busy;
                abort.IsEnabled = !busy;
            }
            foreach (var property in new[] { nameof(vm.InProgressContext), nameof(vm.IsWorkingCopyVisible), nameof(vm.IsSkippingOrAbortingMerge) })
                Bind.OneWay(vm, property, () => 0, _ => Show(), owner: bar);
            return bar;
        }

        /// <summary>Behind the bisect and in-progress bars, upstream's
        /// conflict colour (a pale yellow in its light theme, a dark amber
        /// in its dark one): amber at a quarter over the window.</summary>
        private static DrawnView Tint() =>
            new(default, (canvas, size) => canvas.FillRect(new Rect(0, 0, size.Width, size.Height), Color.FromRgb(255, 196, 0, 64)))
            {
                DebugName = "BisectBar",
                Position = Position.Absolute,
                Inset = new Edges(0),
            };

        /// <summary>The page the rail picks: the history, the local changes
        /// or the stashes.</summary>
        private static Container Page(ViewModels.Repository vm)
        {
            var page = new Column { AlignItems = Align.Stretch };
            // Upstream's dashboard: the bisect and filter bars over the
            // history.
            var history = new Column { AlignItems = Align.Stretch };
            history.Grow = 1;
            history.Add(BisectBar(vm));
            history.Add(HistoryFilters.Create(vm));
            history.Add(Histories.Create(vm, vm.Histories));
            page.Add(history);

            var changes = WorkingCopy.Create(vm.WorkingCopy);
            page.Add(changes);

            var stashes = Stashes.Create(vm);
            page.Add(stashes);

            Bind.OneWay(vm, nameof(vm.SelectedViewIndex), () => vm.SelectedViewIndex, i =>
            {
                history.IsHidden = i != 0;
                changes.IsHidden = i != 1;
                stashes.IsHidden = i != 2;
            }, owner: page);
            return page;
        }
    }

    /// <summary>An icon set where an initializer's <c>Icon =</c> was: the
    /// vector icons are set by a call now.</summary>
    file static class IconInit
    {
        public static T With<T>(this T node, VectorIcon icon) where T : Node
        {
            switch (node)
            {
                case Button b: b.SetIcon(icon); break;
                case ToggleButton t: t.SetIcon(icon); break;
                case MenuButton m: m.SetIcon(icon); break;
                case SymbolIcon s: s.SetIcon(icon); break;
            }
            return node;
        }
    }
}
