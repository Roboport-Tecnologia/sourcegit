using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// The welcome page, upstream's <c>Views/Welcome.axaml</c> and
    /// <c>WelcomeToolbar.axaml</c>: the toolbar's commands, a search field and
    /// the repositories, groups indented as upstream's tree rows are (its
    /// view model flattens the tree into rows with a depth).
    /// </summary>
    public static class Welcome
    {
        public static Node Create(ViewModels.Welcome vm)
        {
            var page = new Column { AlignItems = Align.Stretch };
            page.Grow = 1;
            page.Add(Toolbar(vm));

            // Upstream's repositories: a column half the page wide, at least
            // 600 points, with a quarter on each side.
            var body = new Row { Padding = Spacing.Sm, AlignItems = Align.Stretch };
            body.Grow = 1;
            var middle = new Column { Gap = Spacing.Sm, AlignItems = Align.Stretch };
            middle.Grow = 2;
            middle.MinWidth = 600;
            body.Add(Side());
            body.Add(middle);
            body.Add(Side());
            page.Add(body);

            // Folders dropped elsewhere in the list go at its top.
            AcceptDrops(middle);
            middle.FilesDropped += paths => _ = AddDropped(vm, paths, null);

            var search = new SearchInput { Placeholder = App.Text("Welcome.Search") };
            Bind.Search(search, vm, nameof(vm.SearchFilter), () => vm.SearchFilter, v => vm.SearchFilter = v, owner: page);
            middle.Add(search);

            // The groups and repositories, in the platform's tree: the ones
            // the search leaves, and the groups open, as upstream's rows
            // show them, read again whenever upstream makes its rows again.
            // Rows dragged onto a group go in it; between rows, in the group
            // of the row they land before (the platform's tree takes drops
            // onto folders only, so upstream's drop onto a repository is
            // this); onto the tree's empty part, at the top, as upstream's.
            // Rows just show, as upstream's do: WinUI's list slid and faded
            // them all in again on each move, expand and search.
            // Rows are kept per node: the preferences keep the same nodes.
            var list = new TreeView<ViewModels.RepositoryNode>(node => Row(vm, node),
                node => node.IsRepository ? null : node.SubNodes.Where(n => n.IsVisible).ToList(),
                RowMoveFlags.OntoRows | RowMoveFlags.BetweenRows, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 30)
            {
                SelectionMode = SelectionMode.Single,
                ItemComparer = KeyComparer.By((ViewModels.RepositoryNode node) => node.Id),
            };
            list.Grow = 1;
            void Show()
            {
                var roots = ViewModels.Preferences.Instance.RepositoryNodes.Where(n => n.IsVisible).ToList();
                list.Roots = roots;
                list.Expand(Groups(roots).Where(n => n.IsExpanded));
            }
            Show();
            NotifyCollectionChangedEventHandler rows = (_, _) => Show();
            vm.Rows.CollectionChanged += rows;
            list.Destroyed += () => vm.Rows.CollectionChanged -= rows;
            // The user opened or closed a group: upstream's toggle remembers
            // it, and makes its rows again.
            list.ExpandedChanged += (node, open) =>
            {
                if (node.IsExpanded != open)
                    vm.ToggleNodeIsExpanded(node);
            };
            // A repository opens in a tab, a group opens or closes, as
            // upstream's double-click does.
            list.ItemActivated += node =>
            {
                if (node.IsRepository)
                    node.Open();
                else
                    vm.ToggleNodeIsExpanded(node);
            };
            list.ItemsMoved += (nodes, drop, item) =>
            {
                var to = drop switch
                {
                    RowDrop.OntoRow => item,
                    RowDrop.BeforeRow => vm.FindParentGroup(item),
                    _ => null,
                };
                foreach (var node in nodes)
                {
                    if (node != to)
                        vm.MoveNode(node, to);
                }
            };
            middle.Add(list);

            return page;

            static Node Side()
            {
                var side = new Column();
                side.Grow = 1;
                return side;
            }
        }

        /// <summary>Every group, all the way down.</summary>
        private static IEnumerable<ViewModels.RepositoryNode> Groups(IEnumerable<ViewModels.RepositoryNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node.IsRepository)
                    continue;
                yield return node;
                foreach (var group in Groups(node.SubNodes))
                    yield return group;
            }
        }

        /// <summary>
        /// Upstream's toolbar band (<c>WelcomeToolbar.axaml</c>), as high as
        /// its buttons: clone, open and terminal on the left, a new group and a
        /// rescan on the right, each a borderless icon button, its icon
        /// sized as upstream's. A window's toolbar would be native,
        /// but the repository page's band has far more buttons than a
        /// toolbar holds, and both pages share the band.
        /// </summary>
        private static Node Toolbar(ViewModels.Welcome vm)
        {
            // The window's header: on macOS in the title bar, under the tabs,
            // with no line between them, as Safari's bars are. macOS draws the
            // title bar and the content in one colour; its hard edge (26.1)
            // sets the band apart, as GTK's and WinUI's shades do.
            // Spaced as the repository's toolbar band.
            var band = new Row { JustifyContent = Justify.SpaceBetween, AlignItems = Align.Center, Gap = Spacing.Sm, Padding = Metrics.Band, IsHeader = true, HeaderEdge = HeaderEdge.Hard };
            // Its height stays when the page below is taller than the
            // window (a long list in the sidebar) and shrinks to fit.
            band.Shrink = 0;
            var start = new Row { AlignItems = Align.Center };
            var end = new Row { AlignItems = Align.Center };
            band.Add(start);
            band.Add(end);

            Add(start, Icons.Get("Clone", 16, 2), "Welcome.Clone", vm.Clone);
            Add(start, Icons.Get("Folder.Open", 14, 1), "Welcome.OpenOrInit", vm.OpenLocalRepository);
            Add(start, Icons.Get("Terminal", 13), "Welcome.OpenTerminal", vm.OpenTerminal);
            // Upstream's eye: whether the page checks its repositories' status.
            var pref = ViewModels.Preferences.Instance;
            var check = Add(end, Icons.Get("Eye", 14), "Welcome.ToggleStatusCheck",
                () => pref.CheckRepositoryStatusOnWelcome = !pref.CheckRepositoryStatusOnWelcome);
            Bind.OneWay(pref, nameof(pref.CheckRepositoryStatusOnWelcome), () => pref.CheckRepositoryStatusOnWelcome,
                on => check.SetIcon(Icons.Get(on ? "Eye" : "EyeClose", 14)), owner: band);
            Add(end, Icons.Get("Folder.Add", 14, 1), "Welcome.AddRootFolder", vm.AddRootNode);
            Add(end, Icons.Get("Scan", 14), "Welcome.ScanDefaultCloneDir", vm.ScanDefaultCloneDir);
            Metrics.SpaceToolbar(start);
            Metrics.SpaceToolbar(end);
            return band;

            static Button Add(Container group, VectorIcon icon, string text, Action command)
            {
                var button = new Button(App.Text(text))
                {
                    IsIconOnly = true,
                    Style = ButtonStyle.Borderless,
                    ToolTip = App.Text(text),
                };
                button.SetIcon(icon);
                button.Clicked += command;
                group.Add(button);
                return button;
            }
        }

        /// <summary>
        /// Upstream's row template, after the platform's disclosure and
        /// indent, as high as its content; a group's folder or a repository's
        /// bookmark in an 18-point slot; the name, a repository's path in the
        /// secondary colour (an orange error icon if it's gone); then its
        /// status at the end.
        /// </summary>
        private static Node Row(ViewModels.Welcome vm, ViewModels.RepositoryNode node)
        {
            var row = new Row { AlignItems = Align.Center, Padding = Metrics.ListRow(Spacing.None, Spacing.Sm) };
            row.ContextMenu = Menu(node);
            // Folders dropped on a group go in it; on a repository, in its group.
            AcceptDrops(row);
            row.FilesDropped += paths => _ = AddDropped(vm, paths, node.IsRepository ? vm.FindParentGroup(node) : node);

            var mark = Slot(18);
            if (node.IsRepository)
            {
                var bookmark = Icons.Symbol("Bookmark");
                bookmark.IconSize = 12;
                Bind.OneWay(node, nameof(node.Bookmark), () => node.Bookmark,
                    b => bookmark.TextColor = BookmarkColor(b), owner: row);
                mark.Add(bookmark);
            }
            else
            {
                var folder = Icons.Symbol("Folder");
                folder.IconSize = 14;
                mark.Add(folder);
            }
            row.Add(mark);

            var name = new TextBlock();
            Bind.OneWay(node, nameof(node.Name), () => node.Name, v => name.Text = v ?? "", owner: row);
            row.Add(name);

            if (node.IsRepository && node.IsInvalid)
            {
                var gone = Icons.Symbol("Error");
                gone.IconSize = 12;
                gone.TextColor = Color.FromRgb(255, 165, 0);
                gone.Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs);
                row.Add(gone);
            }
            else if (node.IsRepository)
            {
                var path = new TextBlock($"({node.Id})") { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel };
                path.Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs);
                row.Add(path);
            }

            var space = new Column();
            space.Grow = 1;
            row.Add(space);

            if (node.IsRepository)
            {
                var status = new Row { Gap = Spacing.Sm, AlignItems = Align.Center };
                Bind.OneWay(node, nameof(node.Status), () => node.Status, s => ShowStatus(status, s), owner: row);
                row.Add(status);
            }
            return row;

            static Mitsuamia.Row Slot(float width)
            {
                var slot = new Mitsuamia.Row { AlignItems = Align.Center, JustifyContent = Justify.Center };
                slot.Width = width;
                slot.Shrink = 0;
                return slot;
            }
        }

        /// <summary>Upstream's menu for a row: a group's, or a repository's
        /// while its folder is there; else only Delete.</summary>
        private static MenuEntry[] Menu(ViewModels.RepositoryNode node)
        {
            var edit = new MenuItem(App.Text("Welcome.Edit"), node.Edit);
            var move = new MenuItem(App.Text("Welcome.Move"), node.Move);
            var delete = new MenuItem(App.Text("Welcome.Delete"), node.Delete);
            var refresh = new MenuItem(App.Text("Welcome.RefreshStatus"), () => _ = node.UpdateStatusAsync(true, null));
            if (!node.IsRepository)
            {
                var entries = new List<MenuEntry>();
                if (node.SubNodes.Count > 0)
                    entries.AddRange([new MenuItem(App.Text("Welcome.OpenAllInNode"), node.Open), refresh, new MenuSeparator()]);
                entries.AddRange([new MenuItem(App.Text("Welcome.AddSubFolder"), node.AddSubFolder), edit, move, new MenuSeparator(), delete]);
                return [.. entries];
            }
            if (!System.IO.Directory.Exists(node.Id))
                return [delete];
            return
            [
                new MenuItem(App.Text("Welcome.OpenOrInit"), node.Open),
                refresh,
                new MenuSeparator(),
                new MenuItem(App.Text("Repository.Explore"), node.OpenInFileManager),
                new MenuItem(App.Text("Repository.Terminal"), node.OpenTerminal),
                new MenuSeparator(),
                edit,
                move,
                new MenuSeparator(),
                delete,
            ];
        }

        /// <summary>Upstream takes dropped folders, and files' folders.</summary>
        private static void AcceptDrops(Mitsuamia.Container container) =>
            container.AcceptFiles(FileDropFlags.Folders | FileDropFlags.AnyFile);

        /// <summary>
        /// Upstream's drop: each folder's repository, added under
        /// <paramref name="parent"/> (moved there if it's listed); a folder
        /// git won't trust asks first, one at a time, as upstream does.
        /// </summary>
        private static async System.Threading.Tasks.Task AddDropped(ViewModels.Welcome vm, IReadOnlyList<string> paths, ViewModels.RepositoryNode parent)
        {
            var refresh = false;
            foreach (var path in paths)
            {
                var root = path;
                if (!System.IO.Directory.Exists(root))
                {
                    if (System.IO.File.Exists(root))
                        root = System.IO.Path.GetDirectoryName(root);
                    else
                        continue;
                }

                var rs = await vm.GetRepositoryRootAsync(root);
                if (rs.IsSuccess)
                {
                    await vm.AddRepositoryAsync(rs.StdOut.Trim(), parent, true, false);
                    refresh = true;
                }
                else if (Models.SafeDirectories.IsUntrustedRepository(rs.StdErr) &&
                         Models.SafeDirectories.TryGetSafeDirectoryValue(root, rs.StdErr, out var safeDirectory) &&
                         App.GetLauncher().ActivePage is { } page)
                {
                    page.Popup = new ViewModels.TrustRepository(page.Node.Id, root, rs.StdErr, safeDirectory, parent, false, false, 0);
                    break;
                }
            }

            if (refresh)
                vm.Refresh();
        }

        /// <summary>Upstream's mark of a repository with local changes: an
        /// 8-point grey dot.</summary>
        private static DrawnView ChangesDot() =>
            new(new Size(8, 8), (canvas, size) => canvas.FillEllipse(new Rect(0, 0, size.Width, size.Height), Color.FromRgb(128, 128, 128)))
            {
                DebugName = "WelcomeChangesDot",
            };

        /// <summary>Upstream's badges: local changes, ahead and behind, and
        /// the branch beside its icon.</summary>
        private static void ShowStatus(Container status, Models.RepositoryStatus s)
        {
            foreach (var child in status.Children.ToArray())
                child.Destroy();
            if (s == null)
                return;

            if (s.HasLocalChanges)
                status.Add(ChangesDot());
            if (s.IsTrackingStatusVisible)
                status.Add(new TextBlock(s.TrackingDescription) { TextStyle = TextStyle.Monospace });
            var branch = new Row { Gap = Spacing.Xs, AlignItems = Align.Center };
            var icon = Icons.Symbol("Branch");
            icon.IconSize = 12;
            branch.Add(icon);
            branch.Add(new TextBlock(s.CurrentBranch ?? "") { TextStyle = TextStyle.Caption });
            status.Add(branch);
        }

        /// <summary>Upstream's bookmark colours, or the text's for none.</summary>
        public static Color BookmarkColor(int bookmark) =>
            Models.Bookmarks.Get(bookmark) is Avalonia.Media.ISolidColorBrush { Color: var c } ? Color.FromRgb(c.R, c.G, c.B, c.A) : SemanticColor.Label;

        // Upstream's tree expander: a 9-point triangle, turned down when open,
        // in a button's 16-point icon.
        internal static readonly VectorIcon s_closed = new("M4 0L8 4L4 8Z", new Rect(-3.11f, -3.11f, 14.22f, 14.22f));
        internal static readonly VectorIcon s_open = new("M8 4L4 8L0 4Z", new Rect(-3.11f, -3.11f, 14.22f, 14.22f));

    }
}
