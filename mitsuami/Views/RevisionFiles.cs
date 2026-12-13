using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's Files tab of a commit (<c>Views/RevisionFiles.axaml</c>,
    /// <c>RevisionFileTreeView</c>, <c>RevisionFileContentViewer</c>): the
    /// commit's files as a tree whose folders load as they open, a search
    /// with the field's suggestions that shows the file found in its folders,
    /// and beside them the picked file: an image, a binary's size, an LFS
    /// object, a submodule's commit, or its text in the code view (bemtvi).
    /// </summary>
    public sealed class RevisionFiles
    {
        private readonly ViewModels.CommitDetail _vm;
        private readonly TreeView<ViewModels.RevisionFileTreeNode> _list;
        private readonly List<ViewModels.RevisionFileTreeNode> _tree = [];
        private List<ViewModels.RevisionFileTreeNode> _search = [];
        private bool _loaded;
        private int _loads;

        /// <summary>The last tree made and what's picked in it, for tests.</summary>
        internal static RevisionFiles Newest { get; private set; }
        internal string PickedPath => _list.SelectedItem?.Backend.Path;

        private RevisionFiles(ViewModels.CommitDetail vm)
        {
            Newest = this;
            _vm = vm;
            _list = new TreeView<ViewModels.RevisionFileTreeNode>(Row, n => n.IsFolder ? n.Children : null, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 24)
            {
                ItemComparer = KeyComparer.By((ViewModels.RevisionFileTreeNode n) => n.Backend.Path),
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
            };
            // The user opened or closed a folder with the platform's
            // disclosure or keys: one opened loads what's in it.
            _list.ExpandedChanged += (node, open) =>
            {
                if (node.IsExpanded != open)
                    _ = Toggle(node);
            };
            _list.SelectionChanged += selected =>
                _ = _vm.ViewRevisionFileAsync(selected is [{ IsFolder: false } node] ? node.Backend : null);
            _list.ItemActivated += node =>
            {
                if (node.IsFolder)
                    _ = Toggle(node);
            };
            // Upstream's tree keys: → opens a folder, ← closes it, where the
            // platform's tree leaves them (GTK's take Shift).
            _list.OnKey(new Shortcut(Key.Right), () =>
            {
                if (_list.SelectedItem is { IsFolder: true, IsExpanded: false } node)
                    _ = Toggle(node);
            });
            _list.OnKey(new Shortcut(Key.Left), () =>
            {
                if (_list.SelectedItem is { IsFolder: true, IsExpanded: true } node)
                    _ = Toggle(node);
            });
            _list.ContextMenuBuilder = () => _list.SelectedItem is { } node ? Menu(node.Backend) : [];
        }

        public static Node Create(ViewModels.CommitDetail vm)
        {
            var files = new RevisionFiles(vm);
            var layout = ViewModels.Preferences.Instance.Layout;
            var split = new SplitView { Value = layout.CommitDetailFilesLeftWidth.IsAbsolute ? layout.CommitDetailFilesLeftWidth.Value : 256 };
            split.Grow = 1;
            split.MinHeight = 0;
            split.NumberChanged += width => layout.CommitDetailFilesLeftWidth = new(width);

            // Room on both sides of the divider, so neither pane runs into it.
            var left = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs, Padding = new Edges(Spacing.Xs, Spacing.Sm, Spacing.Xs, Spacing.Xs) };
            left.MinWidth = 200;
            left.Add(files.SearchField());
            files._list.Grow = 1;
            files._list.MinHeight = 0;
            left.Add(files._list);
            split.Add(left);
            split.Add(Content(vm));
            // Upstream loads the tree once the tab is shown, and again for
            // another commit: now if the tab shows, else when it does.
            Bind.OneWay(vm, nameof(vm.ActiveTabIndex), () => vm.ActiveTabIndex, tab =>
            {
                if (tab == 2 && !files._loaded)
                    _ = files.Load();
            }, owner: split);
            var shown = vm.Commit?.SHA;
            Bind.OneWay(vm, nameof(vm.Commit), () => vm.Commit?.SHA, sha =>
            {
                if (sha == shown)
                    return;
                shown = sha;
                files._loaded = false;
                files._tree.Clear();
                files._search = [];
                if (vm.ActiveTabIndex == 2)
                    _ = files.Load();
                else
                    files.ShowRows(files._tree);
            }, owner: split);
            return split;
        }

        /// <summary>Upstream's search: suggestions under the field as it's
        /// typed, the platform's way; Return or a pick shows the file.</summary>
        private Node SearchField()
        {
            var field = new SearchInput { Placeholder = App.Text("CommitDetail.Files.Search"), SearchesOnReturn = true };
            Bind.OneWay(_vm, nameof(_vm.RevisionFileSearchFilter), () => _vm.RevisionFileSearchFilter, v => field.Text = v ?? "", owner: field);
            field.TextChanged += text => _vm.RevisionFileSearchFilter = text;
            field.Searched += text =>
            {
                _vm.RevisionFileSearchFilter = text;
                _vm.CancelRevisionFileSuggestions();
                _ = ShowFound(text);
            };
            Bind.OneWay(_vm, nameof(_vm.RevisionFileSearchSuggestion), () => _vm.RevisionFileSearchSuggestion, suggestions =>
                field.Suggestions = (suggestions ?? []).Select(p => (Path.GetFileName(p), (string)Path.GetDirectoryName(p))).ToList(), owner: field);
            field.SuggestionChosen += index =>
            {
                if (_vm.RevisionFileSearchSuggestion is not { } suggestions || index >= suggestions.Count)
                    return;
                var path = suggestions[index];
                _vm.RevisionFileSearchFilter = path;
                _vm.CancelRevisionFileSuggestions();
                _ = ShowFound(path);
            };
            return field;
        }

        private async Task Load()
        {
            _loaded = true;
            _tree.Clear();
            // A load for the commit before, finishing late, is dropped.
            var load = ++_loads;
            var objects = _vm.Commit != null ? await _vm.GetRevisionFilesUnderFolderAsync(null) : null;
            if (load != _loads)
                return;
            foreach (var obj in objects ?? [])
                _tree.Add(new ViewModels.RevisionFileTreeNode { Backend = obj });
            Sort(_tree);
            ShowRows(_tree);
            // A window opened on what another had picked.
            if (!string.IsNullOrEmpty(_vm.ViewRevisionFilePath))
                await Reveal(_vm.ViewRevisionFilePath, load);
        }

        /// <summary>The file picked in the whole tree, its folders opened and loaded.</summary>
        private async Task Reveal(string file, int load)
        {
            var nodes = _tree;
            ViewModels.RevisionFileTreeNode node = null;
            var routes = file.Split('/');
            var path = string.Empty;
            for (var i = 0; i < routes.Length; i++)
            {
                path += routes[i];
                var route = path;
                node = nodes.Find(n => n.Backend.Path == route);
                if (node == null)
                    return;
                if (i == routes.Length - 1)
                    break;
                node.IsExpanded = true;
                if (node.Children.Count == 0
                    && await _vm.GetRevisionFilesUnderFolderAsync(route + "/") is { Count: > 0 } objects)
                {
                    if (load != _loads)
                        return;
                    foreach (var obj in objects)
                        node.Children.Add(new ViewModels.RevisionFileTreeNode { Backend = obj });
                    Sort(node.Children);
                }
                nodes = node.Children;
                path += "/";
            }
            ShowRows(_tree);
            _list.SelectedItems = [node];
            _list.ScrollTo(node);
        }

        /// <summary>Upstream's search result: the file with its folders
        /// open above it, picked; or the whole tree again.</summary>
        private async Task ShowFound(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                _search = [];
                ShowRows(_tree);
                return;
            }
            if (await _vm.GetRevisionFilesUnderFolderAsync(file) is not [var found])
                return;
            _search = [];
            var last = _search;
            var prefix = string.Empty;
            var routes = file.Split('/');
            for (var i = 0; i < routes.Length - 1; i++)
            {
                var folder = new ViewModels.RevisionFileTreeNode
                {
                    Backend = new Models.Object { Type = Models.ObjectType.Tree, Path = prefix + routes[i] },
                    IsExpanded = true,
                };
                last.Add(folder);
                last = folder.Children;
                prefix = folder.Backend.Path + "/";
            }
            var node = new ViewModels.RevisionFileTreeNode { Backend = found };
            last.Add(node);
            ShowRows(_search);
            _list.SelectedItems = [node];
            _list.ScrollTo(node);
            await _vm.ViewRevisionFileAsync(found);
        }

        private void ShowRows(List<ViewModels.RevisionFileTreeNode> nodes)
        {
            _list.Roots = nodes;
            _list.Expand(Folders(nodes).Where(n => n.IsExpanded));
        }

        /// <summary>Every folder in the tree, loaded so far.</summary>
        private static IEnumerable<ViewModels.RevisionFileTreeNode> Folders(List<ViewModels.RevisionFileTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (!node.IsFolder)
                    continue;
                yield return node;
                foreach (var folder in Folders(node.Children))
                    yield return folder;
            }
        }

        private static void Sort(List<ViewModels.RevisionFileTreeNode> nodes) =>
            nodes.Sort((l, r) => l.IsFolder == r.IsFolder ? Models.NumericSort.Compare(l.Name, r.Name) : l.IsFolder ? -1 : 1);

        /// <summary>Opens or closes a folder, loading what's in it the first
        /// time.</summary>
        private async Task Toggle(ViewModels.RevisionFileTreeNode node)
        {
            node.IsExpanded = !node.IsExpanded;
            if (node.IsExpanded && node.Children.Count == 0
                && await _vm.GetRevisionFilesUnderFolderAsync(node.Backend.Path + "/") is { Count: > 0 } objects)
            {
                foreach (var obj in objects)
                    node.Children.Add(new ViewModels.RevisionFileTreeNode { Backend = obj });
                Sort(node.Children);
                // The tree read it empty as it opened: it reads it again.
                _list.Refresh(node);
            }
            _list.Expand(Folders(_search.Count > 0 ? _search : _tree).Where(n => n.IsExpanded));
        }

        /// <summary>Upstream's row, after the platform's disclosure and
        /// indent: its icon (the platform's for a folder and a file's type,
        /// upstream's for a submodule) and name.</summary>
        private Node Row(ViewModels.RevisionFileTreeNode node)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Xs) };
            row.ToolTip = node.Backend.Path;
            switch (node.Backend.Type)
            {
                case Models.ObjectType.Blob:
                    row.Add(FileIcons.File(node.Backend.Path));
                    break;
                case Models.ObjectType.Commit:
                    row.Add(HistoryIcons.Of(Icons.Get("Submodule"), 14));
                    break;
                default:
                    row.Add(FileIcons.Folder());
                    break;
            }
            var name = new TextBlock(node.Name) { MaxLines = 1 };
            name.Shrink = 1;
            name.MinWidth = 0;
            row.Add(name);
            return row;
        }

        /// <summary>Upstream's menus: a folder's, and a file's.</summary>
        private IReadOnlyList<MenuEntry> Menu(Models.Object obj)
        {
            if (_vm is not { Repository: { } repo, Commit: { } commit })
                return [];
            var full = Native.OS.GetAbsPath(repo.FullPath, obj.Path);
            if (obj.Type == Models.ObjectType.Tree)
            {
                return
                [
                    new MenuItem(App.Text("RevealFile"), () => Native.OS.OpenInFileManager(full)) { IsEnabled = Directory.Exists(full) },
                    new MenuItem(App.Text("DirHistories"), () => HistoryWindows.ShowFolder(repo, obj.Path, commit.SHA)),
                    new MenuSeparator(),
                    new MenuItem(App.Text("CopyPath"), () => App.CopyText(obj.Path)),
                    new MenuItem(App.Text("CopyFullPath"), () => App.CopyText(full)),
                ];
            }

            var blob = obj.Type == Models.ObjectType.Blob;
            var menu = new List<MenuEntry>();
            if (blob)
            {
                var open = new List<MenuEntry> { new MenuItem(App.Text("Open.SystemDefaultEditor"), () => _ = _vm.OpenRevisionFileAsync(obj.Path, null)) };
                if (Native.OS.ExternalTools.Count > 0)
                {
                    open.Add(new MenuSeparator());
                    foreach (var tool in Native.OS.ExternalTools)
                        open.Add(new MenuItem(tool.Name, () => _ = _vm.OpenRevisionFileAsync(obj.Path, tool)));
                }
                menu.Add(new Submenu(App.Text("Open"), open));
            }
            else
            {
                menu.Add(new MenuItem(App.Text("Open"), () => { }) { IsEnabled = false });
            }
            menu.Add(new MenuItem(App.Text("SaveAs"), async () =>
            {
                if (await Dialogs.OpenFolderAsync(owner: App.MainWindow) is { } folder)
                    await _vm.SaveRevisionFileAsync(obj, Path.Combine(folder, Path.GetFileName(obj.Path)));
            }) { IsEnabled = blob });
            menu.Add(new MenuItem(App.Text("RevealFile"), () => Native.OS.OpenInFileManager(full)) { IsEnabled = File.Exists(full) || Directory.Exists(full) });
            menu.Add(new MenuSeparator());
            menu.Add(new MenuItem(App.Text("FileHistory"), () => HistoryWindows.ShowFile(repo, obj.Path, commit.SHA)));
            menu.Add(new MenuItem(App.Text("Blame"), () => Blame.Show(new ViewModels.Blame(repo.FullPath, obj.Path, commit))) { IsEnabled = blob });
            menu.Add(new MenuSeparator());
            if (!repo.IsBare)
            {
                menu.Add(new MenuItem(App.Text("ChangeCM.CheckoutThisRevision"), () => _ = _vm.ResetToThisRevisionAsync(obj.Path)));
                menu.Add(new MenuSeparator());
                if (repo.Remotes.Count > 0 && File.Exists(full) && repo.IsLFSEnabled())
                {
                    menu.Add(new Submenu(App.Text("GitLFS"), [.. ChangeMenus.LfsLocks(repo, obj.Path)]));
                    menu.Add(new MenuSeparator());
                }
            }
            var actions = repo.GetCustomActions(Models.CustomActionScope.File);
            if (actions.Count > 0)
            {
                var target = new Models.CustomActionTargetFile(obj.Path, commit);
                menu.Add(new Submenu(App.Text("FileCM.CustomAction"),
                    actions.Select(a => (MenuEntry)new MenuItem(a.Item2.Name, () => _ = repo.ExecCustomActionAsync(a.Item1, target))).ToList()));
                menu.Add(new MenuSeparator());
            }
            menu.Add(new MenuItem(App.Text("CopyPath"), () => App.CopyText(obj.Path)));
            menu.Add(new MenuItem(App.Text("CopyFullPath"), () => App.CopyText(full)));
            return menu;
        }

        /// <summary>Upstream's content viewer: the file's path with its open
        /// button over what it is.</summary>
        private static Node Content(ViewModels.CommitDetail vm)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs, Padding = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Sm) };
            column.MinWidth = 100;
            var header = new Row { AlignItems = Align.Center, Gap = Spacing.Xs, Padding = new Edges(Spacing.None, Spacing.Xs) };
            var path = new TextBlock { TextStyle = TextStyle.Caption, MaxLines = 1 };
            path.Grow = 1;
            path.Shrink = 1;
            path.MinWidth = 0;
            header.Add(path);
            var open = new Button(App.Text("Open"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Open"),
            };
            open.SetIcon(Icons.Get("OpenWith", 12));
            open.Clicked += () =>
            {
                if (vm.CanOpenRevisionFileWithDefaultEditor)
                    _ = vm.OpenRevisionFileAsync(vm.ViewRevisionFilePath, null);
            };
            header.Add(open);
            column.Add(header);
            Bind.OneWay(vm, nameof(vm.ViewRevisionFilePath), () => vm.ViewRevisionFilePath, p =>
            {
                path.Text = p ?? "";
                header.IsHidden = string.IsNullOrEmpty(p);
            }, owner: header);
            Bind.OneWay(vm, nameof(vm.CanOpenRevisionFileWithDefaultEditor), () => vm.CanOpenRevisionFileWithDefaultEditor, can => open.IsHidden = !can, owner: open);
            header.OnKey(new Shortcut('o', ShortcutModifierFlags.Primary), () =>
            {
                if (vm.CanOpenRevisionFileWithDefaultEditor)
                    _ = vm.OpenRevisionFileAsync(vm.ViewRevisionFilePath, null);
            });

            var body = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center, Gap = Spacing.Md };
            body.Grow = 1;
            body.MinHeight = 0;
            column.Add(body);
            var pane = new CodePane();
            pane.Node.MinWidth = 100;
            column.Grow = 1;
            column.MinHeight = 0;
            pane.Top.Add(column);
            Node shown = null;
            Bind.OneWay(vm, nameof(vm.ViewRevisionFileContent), () => vm.ViewRevisionFileContent, content =>
            {
                shown?.Destroy();
                shown = null;
                if (content is Models.RevisionTextFile text)
                {
                    body.IsHidden = true;
                    pane.Code().ShowFile(text.FileName, text.Content ?? "");
                    return;
                }
                pane.HideCode();
                body.IsHidden = false;
                shown = Shown(content, vm.ViewRevisionFilePath);
                body.Add(shown);
            }, owner: body);
            return pane.Node;
        }

        /// <summary>What a revision's file holds, but text, which its pane's editor
        /// shows; <paramref name="path"/>, if given, for its type's icon.</summary>
        internal static Node Shown(object content, string path = null)
        {
            var column = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center, Gap = Spacing.Sm };
            column.Grow = 1;
            column.MinHeight = 0;
            column.AlignSelf = Align.Stretch;
            switch (content)
            {
                case Models.RevisionImageFile { Image: { } bitmap } image:
                    column.Add(Picture(bitmap));
                    var info = new Row { Gap = Spacing.Sm, AlignItems = Align.Center };
                    info.Add(new TextBlock(image.ImageType) { TextStyle = TextStyle.Caption, FontWeight = FontWeight.Bold });
                    info.Add(new TextBlock(image.ImageSize) { TextStyle = TextStyle.Caption });
                    info.Add(new TextBlock(Size(image.FileSize)) { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(info);
                    break;
                case Models.RevisionBinaryFile binary:
                    column.Add(HistoryIcons.Of(Icons.Get("Binary"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("File.Binary")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(new TextBlock(Size(binary.Size)) { TextColor = SemanticColor.SecondaryLabel });
                    break;
                case Models.RevisionLFSObject lfs:
                    column.Add(HistoryIcons.Of(Icons.Get("LFS"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("CommitDetail.Files.LFS")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(new TextBlock(lfs.Object.Oid) { IsSelectable = true, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(new TextBlock(Size(lfs.Object.Size)) { TextColor = SemanticColor.SecondaryLabel });
                    break;
                case Models.RevisionSubmodule submodule:
                    column.Add(HistoryIcons.Of(Icons.Get("Submodule"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("CommitDetail.Files.Submodule")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    if (submodule.Commit is { } commit)
                    {
                        column.Add(new TextBlock($"{commit.SHA[..10]}  {commit.Subject}") { IsSelectable = true, MaxLines = 2 });
                        column.Add(new TextBlock($"{commit.Author.Name} • {Models.DateTimeFormat.Format(commit.CommitterTime)}") { TextColor = SemanticColor.SecondaryLabel });
                    }
                    break;
                case ViewModels.RevisionLFSImage:
                    if (string.IsNullOrEmpty(path))
                        column.Add(HistoryIcons.Of(Icons.Get("File"), 64, SemanticColor.SecondaryLabel));
                    else
                        column.Add(new FileIcon(path) { FileLookup = FileLookup.FileName, IconSize = 64 });
                    column.Add(new TextBlock("Viewing an image stored in LFS isn't ported to mitsuami yet.") { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
                    break;
                default:
                    column.Add(HistoryIcons.Of(Icons.Get("Folder.Open"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("CommitDetail.Files.Tips")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    break;
            }
            return column;
        }

        /// <summary>A picture as large as its pixels on a Retina screen,
        /// shrunk to fit where it is.</summary>
        internal static Image Picture(Avalonia.Media.Imaging.Bitmap bitmap)
        {
            var (w, h) = (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            var view = new Image();
            view.SetPixels(w, h, Rgba(bitmap), 2);
            view.MaxWidth = w / 2f;
            view.MaxHeight = h / 2f;
            view.Grow = 1;
            view.MinHeight = 0;
            view.MinWidth = 0;
            return view;
        }

        /// <summary>The bitmap's pixels as straight RGBA, as decoded files
        /// are; others are swapped from BGRA.</summary>
        private static byte[] Rgba(Avalonia.Media.Imaging.Bitmap bitmap)
        {
            var pixels = (byte[])bitmap.Pixels.Clone();
            if (bitmap.Format != Avalonia.Platform.PixelFormats.Rgba8888)
            {
                for (var i = 0; i + 3 < pixels.Length; i += 4)
                    (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            }
            return pixels;
        }

        private static string Size(long bytes) =>
            bytes switch
            {
                < 1024 => $"{bytes} B",
                < 1024 * 1024 => $"{bytes / 1024.0:F2} KB",
                < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:F2} MB",
                _ => $"{bytes / 1024.0 / 1024 / 1024:F2} GB",
            };
    }
}
