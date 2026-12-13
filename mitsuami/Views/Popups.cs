using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream shows a page's popup inside the page, over its content, with
    /// OK and Cancel under the form. Here it's a sheet on the window: what
    /// each platform's own Git clients use for a dialog about the window.
    /// </summary>
    public static partial class Popups
    {
        /// <summary>The popup's sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        /// <summary>Shows the active page's popup while it has one.</summary>
        public static void Attach(Window window, ViewModels.Launcher vm)
        {
            Window sheet = null;
            ViewModels.LauncherPage shown = null;

            void Show()
            {
                var page = vm.ActivePage;
                if (page?.Popup == null || (page == shown && sheet != null))
                {
                    if (page?.Popup == null)
                        Close();
                    return;
                }

                Close();
                shown = page;
                var opened = sheet = Shown = Sheet(window, page, page.Popup);
                // Escape or the close button: what Cancel does. Closed is
                // also heard when this closes it (Close() lets go first).
                opened.Closed += () =>
                {
                    if (sheet != opened)
                        return;
                    sheet = Shown = null;
                    shown = null;
                    page.CancelPopup();
                };
            }

            void Close()
            {
                if (sheet == null)
                    return;
                var closing = sheet;
                sheet = Shown = null;
                shown = null;
                closing.Destroy();
            }

            void Watch(ViewModels.LauncherPage page) => page.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(page.Popup) && page == vm.ActivePage)
                    Show();
            };

            foreach (var page in vm.Pages)
                Watch(page);
            vm.Pages.CollectionChanged += (_, e) =>
            {
                foreach (var page in e.NewItems?.OfType<ViewModels.LauncherPage>() ?? [])
                    Watch(page);
            };
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(vm.ActivePage))
                    Show();
            };
            Show();
        }

        private static Window Sheet(Window owner, ViewModels.LauncherPage page, ViewModels.Popup popup)
        {
            var form = Form(popup, out var title, out var ported);
            // Upstream's popups are 560 points wide, as tall as the form.
            var sheet = new Window(title, new Size(560, 0), WindowSizing.FollowContentHeight);
            sheet.ShowModal(owner);

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });
            column.Add(form(sheet));

            // Upstream's progress: git's last line while the popup runs.
            var progress = new Row { Gap = Metrics.IconGap, AlignItems = Align.Center };
            var progressText = new TextBlock { TextStyle = TextStyle.Caption };
            progressText.Grow = 1;
            progress.Add(new Spinner { IsRunning = true });
            progress.Add(progressText);
            Bind.OneWay(popup, nameof(popup.InProgress), () => popup.InProgress, v => progress.IsHidden = !v, owner: sheet);
            Bind.OneWay(popup, nameof(popup.ProgressDescription), () => popup.ProgressDescription,
                v => progressText.Text = v ?? "", owner: sheet);
            column.Add(progress);

            var errors = new TextBlock { TextStyle = TextStyle.Caption, IsHidden = true };
            column.Add(errors);

            var buttons = new Row { Gap = Metrics.DialogButtonGap, JustifyContent = Justify.End };
            var cancel = new Button(ButtonText("Cancel")) { Role = ButtonRole.Cancel };
            cancel.Clicked += page.CancelPopup;
            var sure = new Button(ButtonText("Sure")) { Role = ButtonRole.Default, IsEnabled = ported };
            sure.Clicked += async () =>
            {
                await page.ProcessPopupAsync();
                // Still showing: it didn't validate, or git failed.
                if (page.Popup == popup)
                    ShowErrors(errors, popup);
            };
            // Not while a field shows an error, as native dialogs keep
            // their action until it's fixed.
            void Enable()
            {
                cancel.IsEnabled = !popup.InProgress;
                sure.IsEnabled = ported && !popup.InProgress && !popup.HasErrors;
            }
            Bind.OneWay(popup, nameof(popup.InProgress), () => popup.InProgress, _ => Enable(), owner: sheet);
            EventHandler<DataErrorsChangedEventArgs> errorsChanged = (_, _) => Enable();
            popup.ErrorsChanged += errorsChanged;
            sheet.Closed += () => popup.ErrorsChanged -= errorsChanged;
            buttons.Add(cancel);
            buttons.Add(sure);
            column.Add(buttons);

            sheet.Content = column;
            return sheet;
        }

        private static void ShowErrors(TextBlock errors, ViewModels.Popup popup)
        {
            // Those a field shows are under it.
            var shown = s_shown.TryGetValue(popup, out var properties) ? properties : [];
            var messages = popup.GetErrors(null)
                .Where(e => !e.MemberNames.Any(shown.Contains))
                .Select(e => e.ErrorMessage).Where(m => !string.IsNullOrEmpty(m)).ToArray();
            errors.Text = string.Join("\n", messages);
            errors.IsHidden = messages.Length == 0;
        }

        /// <summary>Upstream's buttons are in capitals, its theme's style;
        /// native buttons are in the platform's case. "OK" is a word in
        /// capitals, as the platforms write it.</summary>
        public static string ButtonText(string key)
        {
            var text = App.Text(key);
            if (text != text.ToUpperInvariant() || text == "OK")
                return text;
            var words = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()).Split(' ');
            // Acronyms stay in capitals: "GPG Signing", "AI".
            for (var i = 0; i < words.Length; i++)
            {
                if (s_acronyms.Contains(words[i].ToUpperInvariant()))
                    words[i] = words[i].ToUpperInvariant();
            }
            return string.Join(' ', words);
        }

        private static readonly HashSet<string> s_acronyms = ["AI", "GPG", "LFS", "SSH", "URL", "HTTP", "OK"];

        /// <summary>Each popup's form, as upstream's view for it. Those not
        /// ported yet say so, and can only be cancelled.</summary>
        private static Func<Window, Node> Form(ViewModels.Popup popup, out string title, out bool ported)
        {
            ported = true;
            switch (popup)
            {
                case ViewModels.Clone clone:
                    title = App.Text("Clone");
                    return sheet => CloneForm(sheet, clone);
                case ViewModels.CreateGroup group:
                    title = App.Text("Welcome.AddRootFolder");
                    return sheet => Fields(sheet, (App.Text("Name"), TextField(sheet, group, nameof(group.Name), () => group.Name, v => group.Name = v)));
                case ViewModels.OpenLocalRepository open:
                    title = App.Text("OpenLocalRepository");
                    return sheet => Fields(sheet,
                        (App.Text("OpenLocalRepository.Path"), FolderField(sheet, open, nameof(open.RepoPath), () => open.RepoPath, v => open.RepoPath = v)),
                        (App.Text("OpenLocalRepository.Group"), GroupSelect(sheet, open, open.Groups, () => open.SelectedGroupIndex, v => open.SelectedGroupIndex = v)),
                        (App.Text("OpenLocalRepository.Bookmark"), BookmarkField(open, nameof(open.Bookmark), () => open.Bookmark, v => open.Bookmark = v)));
                case ViewModels.EditRepositoryNode edit:
                    title = App.Text(edit.IsRepository ? "EditRepositoryNode.TitleForRepository" : "EditRepositoryNode.TitleForGroup");
                    return sheet => Fields(sheet,
                        (App.Text("EditRepositoryNode.Target"), new TextBlock(edit.Target)),
                        (App.Text("EditRepositoryNode.Name"), TextField(sheet, edit, nameof(edit.Name), () => edit.Name, v => edit.Name = v)),
                        (App.Text("EditRepositoryNode.Bookmark"), BookmarkField(edit, nameof(edit.Bookmark), () => edit.Bookmark, v => edit.Bookmark = v)));
                case ViewModels.MoveRepositoryNode move:
                    title = App.Text("MoveRepositoryNode");
                    return sheet => MoveForm(move);
                case ViewModels.DeleteRepositoryNode delete:
                    title = App.Text(delete.Node.IsRepository ? "DeleteRepositoryNode.TitleForRepository" : "DeleteRepositoryNode.TitleForGroup");
                    return sheet => DeleteForm(sheet, delete);
                case ViewModels.ScanRepositories scan:
                    title = App.Text("ScanRepositories");
                    return sheet => ScanForm(sheet, scan);
                default:
                    if (RepositoryForm(popup, out title) is { } form)
                        return form;
                    title = popup.GetType().Name;
                    ported = false;
                    return _ => new TextBlock($"The {popup.GetType().Name} popup isn't ported to mitsuami yet.");
            }
        }

        private static Node CloneForm(Window sheet, ViewModels.Clone vm)
        {
            var sshKey = Field(App.Text("SSHKey"),
                FileField(sheet, vm, nameof(vm.SSHKey), () => vm.SSHKey, v => vm.SSHKey = v, App.Text("SSHKey.Placeholder")));
            Bind.OneWay(vm, nameof(vm.UseSSH), () => vm.UseSSH, v => sshKey.IsHidden = !v, owner: sshKey);

            var submodules = new CheckBox(App.Text("Clone.RecurseSubmodules"));
            submodules.Bind(CheckBox.IsCheckedProperty, vm, () => vm.InitAndUpdateSubmodules, v => vm.InitAndUpdateSubmodules = v);

            var form = Fields(sheet,
                (App.Text("Clone.RemoteURL"), TextField(sheet, vm, nameof(vm.Remote), () => vm.Remote, v => vm.Remote = v)));
            form.Add(sshKey);
            form.Add(Field(App.Text("Clone.ParentFolder"), FolderField(sheet, vm, nameof(vm.ParentFolder), () => vm.ParentFolder, v => vm.ParentFolder = v)));
            form.Add(Field(App.Text("Clone.LocalName"), TextField(sheet, vm, nameof(vm.Local), () => vm.Local, v => vm.Local = v, App.Text("Clone.LocalName.Placeholder"))));
            form.Add(Field(App.Text("Clone.AdditionalParam"), TextField(sheet, vm, nameof(vm.ExtraArgs), () => vm.ExtraArgs, v => vm.ExtraArgs = v, App.Text("Clone.AdditionalParam.Placeholder"))));
            form.Add(Field(App.Text("Clone.Group"), GroupSelect(sheet, vm, vm.Groups, () => vm.SelectedGroupIndex, v => vm.SelectedGroupIndex = v)));
            form.Add(Field(App.Text("Clone.Bookmark"), BookmarkField(vm, nameof(vm.Bookmark), () => vm.Bookmark, v => vm.Bookmark = v)));
            form.Add(Field("", submodules));
            return form;
        }

        private static Node ScanForm(Window sheet, ViewModels.ScanRepositories vm)
        {
            var dirs = new Select
            {
                Label = App.Text("ScanRepositories.RootDir"),
                Options = vm.ScanDirs.Select(d => string.IsNullOrEmpty(d.desc) ? d.path : $"{d.path}  ({d.desc})").ToArray(),
            };
            Bind.OneWay(vm, nameof(vm.Selected), () => vm.ScanDirs.IndexOf(vm.Selected), i => dirs.SelectedIndex = Math.Max(i, 0), owner: dirs);
            dirs.SelectionChanged += i => vm.Selected = vm.ScanDirs[i];

            var useCustom = new CheckBox(App.Text("ScanRepositories.UseCustomDir"));
            useCustom.Bind(CheckBox.IsCheckedProperty, vm, () => vm.UseCustomDir, v => vm.UseCustomDir = v);

            var custom = Field("", FolderField(sheet, vm, nameof(vm.CustomDir), () => vm.CustomDir, v => vm.CustomDir = v));
            Bind.OneWay(vm, nameof(vm.UseCustomDir), () => vm.UseCustomDir, v =>
            {
                custom.IsHidden = !v;
                dirs.IsEnabled = !v;
            }, owner: custom);

            var form = Fields(sheet, (App.Text("ScanRepositories.RootDir"), dirs));
            form.Add(Field("", useCustom));
            form.Add(custom);
            return form;
        }

        /// <summary>Upstream's move: the new parent, chosen in a list of
        /// every group, each under its own (indented as the tree is), the
        /// top first.</summary>
        private static Node MoveForm(ViewModels.MoveRepositoryNode vm)
        {
            // Upstream's: the label, then the name, in a row of their own.
            var target = new Row { Gap = Metrics.FieldGap, AlignItems = Align.Center };
            target.Add(new TextBlock(App.Text("MoveRepositoryNode.Target")));
            target.Add(new TextBlock(vm.Target.Name));
            var form = new Column { Gap = Metrics.FormGap, AlignItems = Align.Stretch };
            form.Add(target);

            // Upstream's framed tree of the groups, ROOT first, each open,
            // 28 to 400 points high: as high as its rows, up to that.
            // Upstream flattens them by depth; each row's parent is the
            // nearest one above it a level up.
            var children = new Dictionary<ViewModels.RepositoryNode, List<ViewModels.RepositoryNode>>();
            var path = new List<ViewModels.RepositoryNode>();
            foreach (var row in vm.Rows)
            {
                while (path.Count > row.Depth)
                    path.RemoveAt(path.Count - 1);
                if (path.Count > 0)
                {
                    if (!children.TryGetValue(path[^1], out var siblings))
                        children[path[^1]] = siblings = [];
                    siblings.Add(row);
                }
                path.Add(row);
            }
            var groups = new TreeView<ViewModels.RepositoryNode>(GroupRow, node => children.GetValueOrDefault(node), flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 30)
            {
                ItemComparer = KeyComparer.By((ViewModels.RepositoryNode node) => node.Id),
                SelectionMode = SelectionMode.Single,
                ListStyle = ListStyle.Framed,
                Roots = vm.Rows.Where(r => r.Depth == 0).ToList(),
            };
            groups.Expand(vm.Rows);
            groups.SelectedItem = vm.Selected;
            // As tall as its rows, up to 400 points; then it scrolls.
            groups.MinHeight = 28;
            groups.MaxHeight = 400;
            groups.SelectionChanged += selected =>
            {
                if (selected.Count > 0)
                    vm.Selected = selected[0];
            };
            form.Add(groups);
            return form;

            // A group's row, after the platform's disclosure and indent: its
            // folder and its name.
            static Node GroupRow(ViewModels.RepositoryNode node)
            {
                var row = new Row { AlignItems = Align.Center, Padding = Metrics.ListRow() };
                row.Add(Slot(18, Folder()));
                row.Add(new TextBlock(node.Name));
                return row;
            }

            static SymbolIcon Folder()
            {
                var icon = Icons.Symbol("Folder");
                icon.IconSize = 14;
                return icon;
            }

            static Node Slot(float width, Node content)
            {
                var slot = new Row { AlignItems = Align.Center, JustifyContent = Justify.Center };
                slot.Width = width;
                slot.Shrink = 0;
                slot.Add(content);
                return slot;
            }
        }

        /// <summary>Upstream's confirmation: what goes, and that a
        /// repository stays on disk (a group's children go too).</summary>
        private static Node DeleteForm(Window sheet, ViewModels.DeleteRepositoryNode vm)
        {
            var node = vm.Node;
            var form = Fields(sheet, (App.Text("DeleteRepositoryNode.Target"), new TextBlock(node.Name)));
            if (node.IsRepository)
                form.Add(Field(App.Text("DeleteRepositoryNode.Path"), new TextBlock(node.Id) { TextColor = SemanticColor.SecondaryLabel }));
            var tip = App.Text(node.IsRepository ? "DeleteRepositoryNode.TipForRepository" : "DeleteRepositoryNode.TipForGroup");
            form.Add(new TextBlock(tip) { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
            return form;
        }

        /// <summary>Upstream's bookmark picker, bound both ways.</summary>
        private static BookmarkSelector BookmarkField(INotifyPropertyChanged vm, string property, Func<int> get, Action<int> set)
        {
            var selector = new BookmarkSelector();
            Bind.OneWay(vm, property, get, b => selector.Bookmark = b, owner: selector);
            selector.Changed += set;
            return selector;
        }

        // Building blocks: a label beside each control, as a form's rows.

        private const float LabelWidth = 140;

        private static Column Fields(Window sheet, params (string Label, Node Control)[] rows)
        {
            var column = new Column { Gap = Metrics.FormGap, AlignItems = Align.Stretch };
            foreach (var (label, control) in rows)
                column.Add(Field(label, control));
            return column;
        }

        /// <summary>A label beside its control. A validated field (see
        /// <see cref="Validate"/>) has its message under it.</summary>
        private static Row Field(string label, Node control)
        {
            if (!s_validated.TryGetValue(control, out var validated))
                return FieldRow(label, control);
            var (field, vm, property) = validated;
            var withError = new Mitsuamia.Extras.FieldWithError(control, field);
            // While the message shows, the label's side gets a line as
            // tall, so the row, centred, keeps the label beside the field.
            var side = new Column();
            side.Width = LabelWidth;
            side.Shrink = 0;
            side.Add(new TextBlock(label));
            var line = new TextBlock(" ") { TextStyle = TextStyle.Caption, IsHidden = true };
            side.Add(line);
            var row = new Row { Gap = Metrics.FieldGap, AlignItems = Align.Center };
            row.Add(side);
            withError.Grow = 1;
            row.Add(withError);
            void Show()
            {
                var first = vm.GetErrors(property).OfType<ValidationResult>().Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrEmpty(m));
                withError.Error = first ?? "";
                line.IsHidden = first == null;
            }
            EventHandler<DataErrorsChangedEventArgs> changed = (_, e) =>
            {
                if (e.PropertyName == property)
                    Show();
            };
            vm.ErrorsChanged += changed;
            row.Destroyed += () => vm.ErrorsChanged -= changed;
            Show();
            return row;
        }

        private static Row FieldRow(string label, Node control)
        {
            var row = new Row { Gap = Metrics.FieldGap, AlignItems = Align.Center };
            var text = new TextBlock(label);
            text.Width = LabelWidth;
            // The control gives way, a commit's subject truncating, not
            // the labels' column.
            text.Shrink = 0;
            row.Add(text);
            control.Grow = 1;
            row.Add(control);
            return row;
        }

        private static TextInput TextField(Window sheet, INotifyPropertyChanged vm, string property, Func<string> get,
            Action<string> set, string placeholder = "")
        {
            var input = new TextInput { Placeholder = placeholder, AccessibleName = property };
            // The property named, not the getter's text: it's a parameter here.
            input.Bind(TextInput.TextProperty, vm, () => get() ?? "", set, property);
            if (vm is INotifyDataErrorInfo errors)
                Validate(input, errors, property);
            return input;
        }

        // Each validated field, its view model and property, by the
        // control a form row gets (the field, or the row it's in with its
        // button); and the properties whose errors their fields show, by
        // view model.
        private static readonly ConditionalWeakTable<Node, Tuple<TextInput, INotifyDataErrorInfo, string>> s_validated = new();
        private static readonly ConditionalWeakTable<object, HashSet<string>> s_shown = new();

        /// <summary>
        /// Upstream checks a field as it's typed in and marks it. Here the
        /// form row shows it with mitsuami-extras' field with its error:
        /// the field marked the platform's way (GNOME's red entry, and what
        /// assistive technology reads), and the message under it in the
        /// error colour, as the platforms' apps show theirs.
        /// </summary>
        private static void Validate(TextInput input, INotifyDataErrorInfo vm, string property)
        {
            s_validated.AddOrUpdate(input, Tuple.Create(input, vm, property));
            s_shown.GetOrCreateValue(vm).Add(property);
        }

        /// <summary>A field put in a row with its button: the row carries
        /// its message.</summary>
        private static void MoveMessage(Node field, Node row)
        {
            if (!s_validated.TryGetValue(field, out var validated))
                return;
            s_validated.Remove(field);
            s_validated.AddOrUpdate(row, validated);
        }

        /// <summary>A path field with a button that asks the platform's
        /// folder dialog, as upstream's folder fields have.</summary>
        private static Row FolderField(Window sheet, INotifyPropertyChanged vm, string property, Func<string> get, Action<string> set) =>
            PathField(sheet, vm, property, get, set, "", folders: true);

        private static Row FileField(Window sheet, INotifyPropertyChanged vm, string property, Func<string> get,
            Action<string> set, string placeholder) =>
            PathField(sheet, vm, property, get, set, placeholder, folders: false);

        private static Row PathField(Window sheet, INotifyPropertyChanged vm, string property, Func<string> get,
            Action<string> set, string placeholder, bool folders)
        {
            var row = new Row { Gap = Metrics.ControlGap, AlignItems = Align.Center };
            var input = TextField(sheet, vm, property, get, set, placeholder);
            input.Grow = 1;
            var browse = new Button("…");
            browse.Clicked += async () =>
            {
                var current = get() ?? "";
                var start = folders ? current : System.IO.Path.GetDirectoryName(current) ?? "";
                var chosen = folders
                    ? await Dialogs.OpenFolderAsync(startFolder: start, owner: sheet)
                    : await Dialogs.OpenFileAsync(startFolder: start, owner: sheet);
                if (chosen != null)
                    set(chosen);
            };
            row.Add(input);
            row.Add(browse);
            MoveMessage(input, row);
            return row;
        }

        /// <summary>Upstream's group picker: a group's name, and its path
        /// in the tree as the option's description.</summary>
        private static Select GroupSelect(Window sheet, INotifyPropertyChanged vm, List<ViewModels.TargetGroup> groups,
            Func<int> get, Action<int> set)
        {
            var select = new Select
            {
                Label = App.Text("Clone.Group"),
                Options = groups.Select(g => string.IsNullOrEmpty(g.Description) ? g.Name : $"{g.Name}  ({g.Description})").ToArray(),
            };
            Bind.OneWay(vm, "SelectedGroupIndex", get, i => select.SelectedIndex = Math.Max(i, 0), owner: select);
            select.SelectionChanged += set;
            return select;
        }
    }
}
