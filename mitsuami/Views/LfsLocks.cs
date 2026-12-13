using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's LFS locks (<c>Views/LFSLocks.axaml</c>), a 600 × 400 sheet
    /// as upstream's dialog: a remote's locked files with their owners, each
    /// with buttons that unlock it and force it; only the user's own, and
    /// unlocking all of them once confirmed; upstream's empty icon, or a
    /// spinner while they load.
    /// </summary>
    public static class LfsLocks
    {
        /// <summary>The sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        public static void Show(ViewModels.Repository repo, string remote)
        {
            var vm = new ViewModels.LFSLocks(repo, remote);
            var title = App.Text("GitLFS.Locks.Title");
            var sheet = Shown = new Window(title, new Size(600, 400));
            sheet.ShowModal(App.MainWindow);
            sheet.Closed += () => Shown = null;

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Grow = 1;
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });

            var area = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center, Gap = Spacing.Lg };
            area.Grow = 1;
            area.MinHeight = 0;
            var list = new ListView<Models.LFSLock>(l => Row(vm, l), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 28)
            {
                ItemComparer = KeyComparer.By((Models.LFSLock l) => l.ID),
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
            };
            list.Grow = 1;
            list.MinHeight = 0;
            area.Add(list);
            var empty = Symbol("Empty", 48, SemanticColor.SecondaryLabel, alignSelf: Align.Center);
            area.Add(empty);
            var none = new TextBlock(App.Text("GitLFS.Locks.Empty")) { TextColor = SemanticColor.SecondaryLabel, AlignSelf = Align.Center };
            area.Add(none);
            var spinner = new Spinner { IsRunning = true, AlignSelf = Align.Center };
            area.Add(spinner);
            column.Add(area);
            void Refresh()
            {
                var locks = vm.VisibleLocks ?? [];
                list.Items = locks;
                spinner.IsHidden = !vm.IsLoading;
                list.IsHidden = vm.IsLoading || locks.Count == 0;
                empty.IsHidden = none.IsHidden = vm.IsLoading || locks.Count > 0;
            }
            Bind.OneWay(vm, nameof(vm.VisibleLocks), () => vm.VisibleLocks, _ => Refresh(), owner: area);
            Bind.OneWay(vm, nameof(vm.IsLoading), () => vm.IsLoading, _ => Refresh(), owner: area);

            var buttons = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
            var mine = new CheckBox(App.Text("GitLFS.Locks.OnlyMine"));
            mine.Bind(CheckBox.IsCheckedProperty, vm, () => vm.ShowOnlyMyLocks, v => vm.ShowOnlyMyLocks = v);
            buttons.Add(mine);
            var unlockAll = new Button(App.Text("GitLFS.Locks.UnlockAllMyLocks"));
            unlockAll.Clicked += async () =>
            {
                if (await App.AskConfirmAsync(App.Text("GitLFS.Locks.UnlockAllMyLocks.Confirm")))
                    await vm.UnlockAllMyLocksAsync();
            };
            buttons.Add(unlockAll);
            void Enable() => mine.IsEnabled = unlockAll.IsEnabled = vm.HasValidUserName && !vm.IsLoading;
            Bind.OneWay(vm, nameof(vm.IsLoading), () => vm.IsLoading, _ => Enable(), owner: buttons);
            Bind.OneWay(vm, nameof(vm.HasValidUserName), () => vm.HasValidUserName, _ => Enable(), owner: buttons);
            var gap = new Row();
            gap.Grow = 1;
            buttons.Add(gap);
            var close = new Button(Popups.ButtonText("Close")) { Role = ButtonRole.Default };
            close.Clicked += sheet.Close;
            buttons.Add(close);
            column.Add(buttons);
            sheet.Content = column;
        }

        /// <summary>Upstream's row: the file, its owner, and the unlock and
        /// force-unlock buttons (the latter in the error colour).</summary>
        private static Node Row(ViewModels.LFSLocks vm, Models.LFSLock lfsLock)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Xs, Spacing.Xs) };
            row.Add(FileIcons.File(lfsLock.Path));
            var path = new TextBlock(lfsLock.Path) { MaxLines = 1 };
            path.Grow = 1;
            path.Shrink = 1;
            path.MinWidth = 0;
            row.Add(path);
            row.Add(new TextBlock(lfsLock.Owner?.Name ?? "") { TextColor = SemanticColor.SecondaryLabel, MaxLines = 1 });
            var unlock = new Button(App.Text("GitLFS.Locks.Unlock"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("GitLFS.Locks.Unlock"),
            };
            unlock.SetIcon(Icons.Get("Unlock", 14));
            unlock.Clicked += () => _ = vm.UnlockAsync(lfsLock, false);
            var force = new Button(App.Text("GitLFS.Locks.UnlockForce"))
            {
                IsIconOnly = true,
                TextColor = SemanticColor.Error,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("GitLFS.Locks.UnlockForce"),
            };
            force.SetIcon(Icons.Get("Unlock", 14));
            force.Clicked += () => _ = vm.UnlockAsync(lfsLock, true);
            var unlocks = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            unlocks.Add(unlock);
            unlocks.Add(force);
            row.Add(unlocks);
            return row;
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
