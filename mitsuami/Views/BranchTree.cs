using System.Collections.Generic;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>BranchTree</c> (<c>Views/BranchTree.axaml</c>): a
    /// repository's local or remote branches as a tree, folders opening and
    /// closing. The platform's tree draws the disclosures and indents the
    /// levels, where upstream's view flattens its nodes into rows and draws
    /// its own; which folders are open is the view model's, as upstream's.
    /// The tree doesn't count its rows: <see cref="RowCount"/> does, from
    /// the nodes and the open folders, for the sidebar to size it.
    /// </summary>
    public sealed class BranchTree
    {
        private readonly ViewModels.Repository _repo;
        // A refresh brings new nodes, and the selection can still hold the
        // old ones: menus and keys act on the node now at its path.
        private readonly Dictionary<string, ViewModels.BranchTreeNode> _byPath = [];

        public BranchTree(ViewModels.Repository repo)
        {
            _repo = repo;
            // Several at once, as upstream's: merging or deleting them.
            // Rows are kept per node, and a refresh brings new nodes: their
            // rows are made again.
            View = new TreeView<ViewModels.BranchTreeNode>(Row, node => node.IsBranch ? null : node.Children, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 24)
            {
                ItemComparer = KeyComparer.By((ViewModels.BranchTreeNode node) => node.Path),
                SelectionMode = SelectionMode.Multiple,
            };
            // The user opened or closed a folder: the repository remembers
            // it, as upstream's toggle does.
            View.ExpandedChanged += (node, open) =>
            {
                if (node.IsBranch || !_byPath.TryGetValue(node.Path, out var now) || now.IsExpanded == open)
                    return;
                now.IsExpanded = open;
                _repo.UpdateBranchNodeIsExpanded(now);
                RowsChanged?.Invoke();
            };
            // A branch picked goes to its head in the history, as upstream's.
            View.SelectionChanged += selected =>
            {
                if (selected is [{ Backend: Models.Branch branch }])
                    _repo.NavigateToCommit(branch.Head);
            };
            // Upstream's double-click: a branch is checked out (unless it's
            // the current one), a folder opens or closes.
            View.ItemActivated += async node =>
            {
                if (node.Backend is Models.Branch branch)
                {
                    if (!branch.IsCurrent && _repo.Settings != null)
                        await _repo.CheckoutBranchAsync(branch);
                }
                else
                {
                    Toggle(node);
                }
            };
            // Upstream's keys: Delete (and Backspace, the Mac's) deletes the
            // branches or the remote, F2 renames a local branch, Ctrl+C (⌘C)
            // copies a branch's name.
            View.OnKey(new Shortcut(Key.Delete), Delete);
            View.OnKey(new Shortcut(Key.Backspace), Delete);
            View.OnKey(Shortcut.Function(2), () =>
            {
                if (Current(View.SelectedItems) is [{ Backend: Models.Branch { IsLocal: true } branch }] && _repo.CanCreatePopup())
                    _repo.ShowPopup(new ViewModels.RenameBranch(_repo, branch));
            });
            View.OnKey(new Shortcut('c', ShortcutModifierFlags.Primary), () =>
            {
                var branches = new List<Models.Branch>();
                foreach (var node in Current(View.SelectedItems))
                    SidebarMenus.Collect(branches, node);
                if (branches.Count == 1)
                    App.CopyText(branches[0].Name);
            });
        }

        public TreeView<ViewModels.BranchTreeNode> View { get; }

        /// <summary>The rows showing: the top nodes, and the children of
        /// each open folder.</summary>
        public int RowCount => Count(_roots);

        /// <summary>The nodes, or which folders are open, changed: so may
        /// <see cref="RowCount"/>.</summary>
        public event System.Action RowsChanged;

        private List<ViewModels.BranchTreeNode> _roots = [];

        /// <summary>The tree's top nodes, from the view model, and the
        /// folders it has open.</summary>
        public List<ViewModels.BranchTreeNode> Nodes
        {
            set
            {
                var nodes = value ?? [];
                _roots = nodes;
                _byPath.Clear();
                var open = new List<ViewModels.BranchTreeNode>();
                Collect(nodes, open);
                View.Roots = nodes;
                View.Expand(open);
                RowsChanged?.Invoke();
            }
        }

        /// <summary>Upstream's <c>ToggleNodeIsExpanded</c>: the folder opens
        /// or closes, and the repository remembers it.</summary>
        public void Toggle(ViewModels.BranchTreeNode node)
        {
            node.IsExpanded = !node.IsExpanded;
            _repo.UpdateBranchNodeIsExpanded(node);
            var open = new List<ViewModels.BranchTreeNode>();
            foreach (var n in _byPath.Values)
            {
                if (!n.IsBranch && n.IsExpanded)
                    open.Add(n);
            }
            View.Expand(open);
            RowsChanged?.Invoke();
        }

        /// <summary>The rows these nodes show: theirs, and their
        /// children's while they're open.</summary>
        private static int Count(List<ViewModels.BranchTreeNode> nodes)
        {
            var count = 0;
            foreach (var node in nodes)
            {
                count++;
                if (!node.IsBranch && node.IsExpanded)
                    count += Count(node.Children);
            }
            return count;
        }

        /// <summary>Every node by its path, and the open folders.</summary>
        private void Collect(List<ViewModels.BranchTreeNode> nodes, List<ViewModels.BranchTreeNode> open)
        {
            foreach (var node in nodes)
            {
                _byPath[node.Path] = node;
                if (node.IsBranch)
                    continue;
                if (node.IsExpanded)
                    open.Add(node);
                Collect(node.Children, open);
            }
        }

        private List<ViewModels.BranchTreeNode> Current(IEnumerable<ViewModels.BranchTreeNode> nodes)
        {
            var current = new List<ViewModels.BranchTreeNode>();
            foreach (var node in nodes)
            {
                if (_byPath.TryGetValue(node.Path, out var now))
                    current.Add(now);
            }
            return current;
        }

        /// <summary>The menu for the row right-clicked, or for the selection
        /// when the row is in it.</summary>
        private IReadOnlyList<MenuEntry> Menu(string path)
        {
            var selected = Current(View.SelectedItems);
            if (selected.Find(n => n.Path == path) == null)
                selected = _byPath.TryGetValue(path, out var clicked) ? [clicked] : [];
            return SidebarMenus.Branches(_repo, selected);
        }

        /// <summary>Upstream's <c>OnTreeKeyDown</c>: a remote's deletion, or
        /// the branches', but never the current one's.</summary>
        private void Delete()
        {
            var selected = Current(View.SelectedItems);
            if (_repo.Settings == null || selected.Count == 0)
                return;
            if (selected is [{ Backend: Models.Remote remote }])
            {
                _repo.DeleteRemote(remote);
                return;
            }
            var branches = new List<Models.Branch>();
            foreach (var node in selected)
                SidebarMenus.Collect(branches, node);
            if (branches.Count == 0 || branches.Find(x => x.IsCurrent) != null)
                return;
            if (branches.Count == 1)
                _repo.DeleteBranch(branches[0]);
            else
                _repo.DeleteMultipleBranches(branches, branches[0].IsLocal);
        }

        /// <summary>Upstream's row, after the platform's disclosure and
        /// indent, as high as its content; the node's icon in an 18-point slot (a
        /// remote, a branch, the current branch's check in green, a
        /// worktree's branch in cyan, a folder open or closed); the name,
        /// bold for the current branch, and a folder's count in the secondary
        /// colour; then a branch's gone upstream and tracking status at the
        /// end.</summary>
        private Node Row(ViewModels.BranchTreeNode node)
        {
            var row = new Row { AlignItems = Align.Center, Padding = Metrics.HoverRow() };
            var path = node.Path;
            row.ContextMenuBuilder = () => Menu(path);

            var mark = Slot(18);
            switch (node.Backend)
            {
                case Models.Remote:
                    mark.Add(new SymbolIcon { IconSize = 12 }.With(Icons.Get("Remote")));
                    break;
                case Models.Branch { IsCurrent: true }:
                    mark.Add(new SymbolIcon { IconSize = 12, TextColor = Color.FromRgb(0, 128, 0) }.With(Icons.Get("CheckCircled")));
                    break;
                case Models.Branch { IsLocal: true } branch when !string.IsNullOrEmpty(branch.WorktreePath):
                    mark.Add(new SymbolIcon { IconSize = 12, TextColor = Color.FromRgb(0, 139, 139) }.With(Icons.Get("Branch")));
                    break;
                case Models.Branch:
                    mark.Add(new SymbolIcon { IconSize = 12 }.With(Icons.Get("Branch")));
                    break;
                default:
                    // Open or closed as the folder is: a row stays as it opens.
                    var open = new SymbolIcon { IconSize = 12 }.With(Icons.Get("Folder.Open"));
                    var closed = new SymbolIcon { IconSize = 12 }.With(Icons.Get("Folder"));
                    Bind.OneWay(node, nameof(node.IsExpanded), () => node.IsExpanded, o =>
                    {
                        open.IsHidden = !o;
                        closed.IsHidden = o;
                    }, owner: row);
                    mark.Add(open);
                    mark.Add(closed);
                    break;
            }
            row.Add(mark);

            var name = new TextBlock(node.Name) { MaxLines = 1 };
            name.Shrink = 1;
            name.MinWidth = 0;
            if (node.IsCurrent)
                name.FontWeight = FontWeight.Bold;
            row.Add(name);
            if (node.Counter > 0)
            {
                var count = new TextBlock(node.BranchesCount) { TextColor = SemanticColor.SecondaryLabel };
                count.Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs);
                count.Shrink = 0;
                row.Add(count);
            }
            var gap = new Row();
            gap.Grow = 1;
            row.Add(gap);

            // Upstream's mark for a branch whose upstream is gone, and how
            // far ahead and behind it the branch is, on a pill.
            if (node.ShowUpstreamGoneTip)
            {
                var gone = new SymbolIcon { IconSize = 12, TextColor = SemanticColor.Warning }.With(Icons.Get("Error"));
                gone.Margin = new Edges(Spacing.None, Spacing.Sm);
                row.Add(gone);
            }
            if (node.Backend is Models.Branch { TrackStatusDescription: { Length: > 0 } track })
            {
                var status = new Row { AlignItems = Align.Center, Padding = new Edges(Spacing.None, Spacing.Md) };
                status.Height = 18;
                status.Shrink = 0;
                status.Margin = new Edges(Spacing.None, Spacing.Xs, Spacing.None, Spacing.Sm);
                status.Add(TrackPill());
                status.Add(new TextBlock(track) { TextStyle = TextStyle.Caption, MaxLines = 1 });
                row.Add(status);
            }
            row.Add(FilterModeSwitch.Create(row, node, () => node.FilterMode, mode => _repo.SetBranchFilterMode(node, mode, false, true)));
            return row;

            static Mitsuamia.Row Slot(float width)
            {
                var slot = new Mitsuamia.Row { AlignItems = Align.Center, JustifyContent = Justify.Center };
                slot.Width = width;
                slot.Shrink = 0;
                return slot;
            }
        }

        /// <summary>Behind the tracking status: a pill in a grey that
        /// reads in either appearance, as the stashes' branch chips.</summary>
        private static DrawnView TrackPill() =>
            new(default, (canvas, size) =>
                canvas.FillRect(new Rect(0, 0, size.Width, size.Height), Color.FromRgb(128, 128, 128, 56), size.Height / 2))
            {
                DebugName = "TrackPill",
                Position = Position.Absolute,
                Inset = new Edges(0),
            };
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
