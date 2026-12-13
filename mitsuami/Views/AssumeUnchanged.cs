using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's assume-unchanged manager (<c>Views/AssumeUnchangedManager.axaml</c>),
    /// a sheet on the main window where upstream has a window of its own:
    /// the files git assumes unchanged, framed, each with a button that
    /// stops assuming it; upstream's empty icon when there are none.
    /// </summary>
    public static class AssumeUnchanged
    {
        /// <summary>The sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        public static void Show(ViewModels.Repository repo)
        {
            var vm = new ViewModels.AssumeUnchangedManager(repo);
            var title = Popups.ButtonText("AssumeUnchanged");
            var sheet = Shown = new Window(title, new Size(600, 400));
            sheet.ShowModal(App.MainWindow);
            sheet.Closed += () => Shown = null;

            // Upstream's fixed size: the list fills it.
            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Grow = 1;
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });

            var area = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center, Gap = Spacing.Lg };
            area.Grow = 1;
            area.MinHeight = 0;
            var files = new ListView<string>(file => Row(vm, file), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 26)
            {
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
                Items = vm.Files,
            };
            files.Grow = 1;
            files.MinHeight = 0;
            area.Add(files);
            var empty = Icons.Symbol("Empty");
            empty.IconSize = 48;
            empty.TextColor = SemanticColor.SecondaryLabel;
            empty.AlignSelf = Align.Center;
            area.Add(empty);
            var none = new TextBlock(Popups.ButtonText("AssumeUnchanged.Empty")) { TextColor = SemanticColor.SecondaryLabel, AlignSelf = Align.Center };
            area.Add(none);
            column.Add(area);

            // The files come in after the sheet shows, and leave one by one.
            void Count()
            {
                files.IsHidden = vm.Files.Count == 0;
                empty.IsHidden = none.IsHidden = vm.Files.Count > 0;
            }
            Count();
            vm.Files.CollectionChanged += (_, _) => Count();

            var buttons = new Row { JustifyContent = Justify.End, Gap = Metrics.DialogButtonGap };
            var close = new Button(Popups.ButtonText("Close")) { Role = ButtonRole.Default };
            close.Clicked += sheet.Close;
            buttons.Add(close);
            column.Add(buttons);
            sheet.Content = column;
        }

        /// <summary>Upstream's row: the file's icon, its path, and the
        /// button that stops assuming it unchanged.</summary>
        private static Node Row(ViewModels.AssumeUnchangedManager vm, string file)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Metrics.RowGap, Padding = Metrics.ListRow(Spacing.Sm, Spacing.Xs) };
            row.Add(FileIcons.File(file));
            var path = new TextBlock(file) { MaxLines = 1 };
            path.Grow = 1;
            path.Shrink = 1;
            path.MinWidth = 0;
            row.Add(path);
            // Upstream's button has no text; "Remove" is upstream's word
            // elsewhere, for the platform's assistive technology.
            var remove = new Button(App.Text("Worktree.Remove"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
            };
            remove.SetIcon(Icons.Get("Clear", 14));
            remove.Clicked += () => _ = vm.RemoveAsync(file);
            row.Add(remove);
            return row;
        }
    }
}
