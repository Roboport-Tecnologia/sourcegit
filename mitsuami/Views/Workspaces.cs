using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's workspace switcher (<c>Launcher.axaml.cs</c>'s
    /// <c>OnOpenWorkspaceMenu</c>) and its <c>ConfigureWorkspace</c> window.
    /// Upstream's is a button before the tabs whose ⌘⌥P opens a menu; here
    /// the menu is the File menu's Workspaces submenu, and ⌘⌥P opens a
    /// palette of them, as ⌘P does the tabs (the user's choice). Configure
    /// Workspaces is a sheet, upstream's dialog, which saves the preferences
    /// as it closes.
    /// </summary>
    public static class Workspaces
    {
        /// <summary>The sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        /// <summary>The Workspaces submenu: each workspace, the active one
        /// checked, then Configure Workspaces….</summary>
        public static List<MenuEntry> Menu(ViewModels.Launcher launcher)
        {
            var menu = new List<MenuEntry>();
            foreach (var workspace in ViewModels.Preferences.Instance.Workspaces)
            {
                var name = string.IsNullOrEmpty(workspace.Name) ? "—" : workspace.Name;
                menu.Add(new MenuItem(name, () => launcher.SwitchWorkspace(workspace)) { IsChecked = workspace.IsActive, IsRadio = true });
            }
            menu.Add(new MenuSeparator());
            menu.Add(new MenuItem(App.Text("Workspace.Configure"), Configure));
            return menu;
        }

        /// <summary>A workspace's colour, from upstream's ARGB.</summary>
        public static Color ColorOf(ViewModels.Workspace workspace) =>
            Color.FromRgb((byte)(workspace.Color >> 16), (byte)(workspace.Color >> 8), (byte)workspace.Color);

        /// <summary>Upstream's workspace icon in the workspace's colour.</summary>
        public static SymbolIcon IconOf(ViewModels.Workspace workspace, float size = 14)
        {
            var icon = Icons.Symbol("Workspace");
            icon.IconSize = size;
            Bind.OneWay(workspace, nameof(workspace.Color), () => workspace.Color, _ => icon.TextColor = ColorOf(workspace), owner: icon);
            return icon;
        }

        /// <summary>
        /// Upstream's <c>ConfigureWorkspace</c>: the workspaces in a framed
        /// list 200 wide, its add, remove and move buttons under it, beside
        /// the picked one's name, default clone folder, colour (the
        /// platform's colour well) and whether its tabs come back on startup.
        /// The active one can't be removed.
        /// </summary>
        public static void Configure()
        {
            if (Shown != null)
                return;
            var vm = new ViewModels.ConfigureWorkspace();
            var title = App.Text("ConfigureWorkspace");
            var sheet = Shown = new Window(title, new Size(494, 0), WindowSizing.FollowContentHeight);
            sheet.ShowModal(App.MainWindow);

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });
            var body = new Row { Gap = Spacing.Lg, AlignItems = Align.Stretch };
            body.MinHeight = 340;

            var left = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            left.Width = 200;
            left.Shrink = 0;
            // Rows are kept per workspace object, as before.
            var list = new ListView<ViewModels.Workspace>(Row, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 26)
            {
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
                Items = vm.Workspaces.ToList(),
            };
            list.Grow = 1;
            list.MinHeight = 0;
            left.Add(list);

            var buttons = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            var add = Settings.Small("Plus", "Add");
            add.IsEnabled = true;
            add.Clicked += vm.Add;
            buttons.Add(add);
            var remove = Settings.Small("Minus", "Remove");
            remove.Clicked += vm.Delete;
            buttons.Add(remove);
            var gap = new Row();
            gap.Grow = 1;
            buttons.Add(gap);
            var up = Settings.Small("Up", "Move Up");
            up.IsEnabled = true;
            up.Clicked += vm.MoveSelectedUp;
            buttons.Add(up);
            var down = Settings.Small("Down", "Move Down");
            down.IsEnabled = true;
            down.Clicked += vm.MoveSelectedDown;
            buttons.Add(down);
            left.Add(buttons);
            body.Add(left);

            var right = new Column { AlignItems = Align.Stretch };
            right.Width = 256;
            right.Shrink = 0;
            body.Add(right);
            column.Add(body);

            var footer = new Row { JustifyContent = Justify.End };
            var close = new Button(Popups.ButtonText("Close")) { Role = ButtonRole.Default };
            footer.Add(close);
            column.Add(footer);
            sheet.Content = column;

            // The list follows the view model's, which its buttons change.
            void Changed(object _, NotifyCollectionChangedEventArgs e)
            {
                list.Items = vm.Workspaces.ToList();
                list.SelectedItems = vm.Selected != null ? [vm.Selected] : [];
                AppMenu.Refresh();
            }
            vm.Workspaces.CollectionChanged += Changed;
            list.SelectionChanged += selected => vm.Selected = selected.Count > 0 ? selected[0] : null;

            Node shown = null;
            Bind.OneWay(vm, nameof(vm.Selected), () => vm.Selected, workspace =>
            {
                shown?.Destroy();
                shown = workspace != null ? Detail(sheet, workspace) : null;
                if (shown != null)
                    right.Add(shown);
                up.IsHidden = down.IsHidden = workspace == null;
                if (workspace != null && list.SelectedItem != workspace)
                    list.SelectedItems = [workspace];
            }, owner: sheet);
            Bind.OneWay(vm, nameof(vm.CanDeleteSelected), () => vm.CanDeleteSelected, can => remove.IsEnabled = can, owner: sheet);

            // Upstream saves the preferences as its window closes: the
            // user's closing (Escape) or the Close button's, both `Closed`.
            sheet.Closed += () =>
            {
                vm.Workspaces.CollectionChanged -= Changed;
                ViewModels.Preferences.Instance.Save();
                AppMenu.Refresh();
                Shown = null;
            };
            close.Clicked += sheet.Close;
        }

        /// <summary>Upstream's row: the workspace's icon in its colour, its
        /// name, and a check on the active one.</summary>
        private static Node Row(ViewModels.Workspace workspace)
        {
            var row = new Mitsuamia.Row { Gap = Metrics.RowGap, AlignItems = Align.Center, Padding = Metrics.ListRow(Spacing.Xs, Spacing.Xs) };
            row.Add(IconOf(workspace));
            var name = new TextBlock { MaxLines = 1 };
            name.Grow = 1;
            name.Shrink = 1;
            name.MinWidth = 0;
            Bind.OneWay(workspace, nameof(workspace.Name), () => workspace.Name, v => name.Text = v ?? "", owner: name);
            row.Add(name);
            var check = Icons.Symbol("Check");
            check.IconSize = 12;
            Bind.OneWay(workspace, nameof(workspace.IsActive), () => workspace.IsActive, active => check.IsHidden = !active, owner: check);
            row.Add(check);
            return row;
        }

        /// <summary>Upstream's form for the picked workspace: labels over
        /// their fields.</summary>
        private static Node Detail(Window sheet, ViewModels.Workspace workspace)
        {
            var form = new Column { Gap = Spacing.Md, AlignItems = Align.Stretch };

            var name = new TextInput();
            name.Bind(TextInput.TextProperty, workspace, () => workspace.Name ?? "", v =>
            {
                workspace.Name = v;
                AppMenu.Refresh();
            }, nameof(workspace.Name));
            form.Add(Settings.Stacked(App.Text("ConfigureWorkspace.Name"), name));

            var folder = new Mitsuamia.Row { Gap = Metrics.ControlGap, AlignItems = Align.Center };
            var path = new TextInput();
            path.Grow = 1;
            path.MinWidth = 0;
            path.Bind(TextInput.TextProperty, workspace, () => workspace.DefaultCloneDir ?? "", v => workspace.DefaultCloneDir = v,
                nameof(workspace.DefaultCloneDir));
            folder.Add(path);
            // As the other path fields' buttons.
            var browse = new Button("…") { ToolTip = App.Text("Preferences.Git.DefaultCloneDir") };
            browse.Clicked += async () =>
            {
                if (await Dialogs.OpenFolderAsync(startFolder: workspace.DefaultCloneDir ?? "", owner: sheet) is { } picked)
                    workspace.DefaultCloneDir = picked;
            };
            folder.Add(browse);
            form.Add(Settings.Stacked(App.Text("Preferences.Git.DefaultCloneDir"), folder));

            // The platform's colour well, where upstream draws a grid of
            // Fluent's swatches.
            var color = new ColorWell { Label = App.Text("ConfigureWorkspace.Color") };
            Bind.OneWay(workspace, nameof(workspace.Color), () => workspace.Color, _ => color.Color = ColorOf(workspace), owner: color);
            color.ColorChanged += c => workspace.Color = 0xFF000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
            var colorRow = new Mitsuamia.Row { AlignItems = Align.Center };
            colorRow.Add(color);
            form.Add(Settings.Stacked(App.Text("ConfigureWorkspace.Color"), colorRow));

            var restore = new CheckBox(App.Text("ConfigureWorkspace.Restore"));
            restore.Bind(CheckBox.IsCheckedProperty, workspace, () => workspace.RestoreOnStartup, v => workspace.RestoreOnStartup = v);
            form.Add(restore);
            return form;
        }
    }

    /// <summary>
    /// The workspaces as a palette (upstream has none: its ⌘⌥P opens the
    /// menu): ⌘⌥P lists them, filtered as it's typed, and Return switches
    /// to the one picked.
    /// </summary>
    public class WorkspaceCommandPalette : ViewModels.ICommandPalette
    {
        public WorkspaceCommandPalette(ViewModels.Launcher launcher)
        {
            _launcher = launcher;
            Update();
        }

        public string Filter
        {
            get => _filter;
            set
            {
                if (SetProperty(ref _filter, value))
                    Update();
            }
        }

        public List<ViewModels.Workspace> Visible
        {
            get => _visible;
            private set => SetProperty(ref _visible, value);
        }

        public ViewModels.Workspace Selected
        {
            get => _selected;
            set => SetProperty(ref _selected, value);
        }

        public void Switch()
        {
            var picked = _selected;
            Close();
            if (picked != null)
                _launcher.SwitchWorkspace(picked);
        }

        private void Update()
        {
            var all = ViewModels.Preferences.Instance.Workspaces;
            Visible = string.IsNullOrEmpty(_filter)
                ? all.ToList()
                : all.Where(w => w.Name?.Contains(_filter, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (_selected == null || !Visible.Contains(_selected))
                Selected = Visible.FirstOrDefault(w => !w.IsActive) ?? Visible.FirstOrDefault();
        }

        private readonly ViewModels.Launcher _launcher;
        private string _filter = string.Empty;
        private List<ViewModels.Workspace> _visible = [];
        private ViewModels.Workspace _selected;
    }
}
