using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's SSH key helper (<c>Views/SSHKeyHelper.axaml</c>), a 640 ×
    /// 400 sheet as upstream's dialog: the key pairs in <c>~/.ssh</c> beside
    /// the picked one's path, fingerprint and public key; adding generates
    /// one with <c>ssh-keygen</c> (upstream's generator, a sheet over it),
    /// removing deletes both files once confirmed.
    /// </summary>
    public static class SSHKeyHelper
    {
        /// <summary>The sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        public static void Show()
        {
            if (Shown != null)
                return;
            var vm = new ViewModels.SSHKeyHelper();
            var title = App.Text("SSHKeyHelper.Title");
            var sheet = Shown = new Window(title, new Size(640, 400));
            sheet.ShowModal(App.MainWindow);
            sheet.Closed += () => Shown = null;

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Grow = 1;
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });

            var row = new Row { Gap = Spacing.Lg, AlignItems = Align.Stretch };
            row.Grow = 1;
            row.MinHeight = 0;
            var left = new Column { Gap = Spacing.Xs, AlignItems = Align.Stretch };
            left.Width = 200;
            left.Shrink = 0;
            var keys = new ListView<Models.SSHKeyPair>(k =>
            {
                var line = new Row { Gap = Metrics.RowGap, AlignItems = Align.Center, Padding = Metrics.ListRow(Spacing.Xs, Spacing.Xs) };
                var icon = Icons.Symbol("Password");
                icon.IconSize = 14;
                line.Add(icon);
                var name = new TextBlock(k.Name) { MaxLines = 1 };
                name.Shrink = 1;
                name.MinWidth = 0;
                line.Add(name);
                return line;
            }, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 26)
            {
                SelectionMode = SelectionMode.Single,
                ItemComparer = KeyComparer.By((Models.SSHKeyPair k) => k.PrivateKeyPath),
                ListStyle = ListStyle.Framed,
                Items = vm.Keys,
            };
            keys.Grow = 1;
            keys.MinHeight = 0;
            left.Add(keys);
            var buttons = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            var add = Settings.Small("Plus", App.Text("SSHKeyHelper.Generator"));
            add.IsEnabled = true;
            add.Clicked += () => Generate(sheet, vm);
            buttons.Add(add);
            var remove = Settings.Small("Minus", "Remove");
            remove.Clicked += () => _ = Delete(vm);
            buttons.Add(remove);
            left.Add(buttons);
            row.Add(left);

            var right = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center };
            right.Grow = 1;
            right.MinWidth = 0;
            row.Add(right);
            column.Add(row);

            Node shown = null;
            Bind.OneWay(vm, nameof(vm.SelectedKey), () => vm.SelectedKey, key =>
            {
                shown?.Destroy();
                if (key == null)
                {
                    var empty = Icons.Symbol("Empty");
                    empty.IconSize = 64;
                    empty.TextColor = SemanticColor.SecondaryLabel;
                    empty.AlignSelf = Align.Center;
                    shown = empty;
                }
                else
                {
                    shown = Detail(key);
                }
                right.Add(shown);
                remove.IsEnabled = key != null;
                if (keys.SelectedItem != key)
                    keys.SelectedItems = key != null ? [key] : [];
            }, owner: sheet);
            keys.SelectionChanged += selected => vm.SelectedKey = selected.Count > 0 ? selected[0] : null;

            var footer = new Row { JustifyContent = Justify.End };
            var close = new Button(Popups.ButtonText("Close")) { Role = ButtonRole.Default };
            close.Clicked += sheet.Close;
            footer.Add(close);
            column.Add(footer);
            sheet.Content = column;
        }

        /// <summary>Upstream's key form: its path and fingerprint, which can
        /// be selected, and its public key to copy.</summary>
        private static Node Detail(Models.SSHKeyPair key)
        {
            var column = new Column { Gap = Spacing.Xs, AlignItems = Align.Stretch };
            column.Grow = 1;
            void Add(string label, Node value, bool first = false)
            {
                var heading = new TextBlock(App.Text(label)) { FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel };
                if (!first)
                    heading.Margin = new Edges(Spacing.Md, Spacing.None, Spacing.None, Spacing.None);
                column.Add(heading);
                column.Add(value);
            }
            Add("SSHKeyHelper.Path", new TextBlock(key.PrivateKeyPath) { IsSelectable = true }, first: true);
            Add("SSHKeyHelper.Fingerprint", new TextBlock(key.Fingerprint) { IsSelectable = true, TextStyle = TextStyle.Monospace });
            var publicKey = new TextArea { Text = key.RawPublicKey ?? "", IsReadOnly = true, TextStyle = TextStyle.Monospace };
            publicKey.Height = 80;
            Add("SSHKeyHelper.PublicKey", publicKey);
            return column;
        }

        /// <summary>Upstream's question before deleting both files.</summary>
        private static async System.Threading.Tasks.Task Delete(ViewModels.SSHKeyHelper vm)
        {
            if (vm.SelectedKey is not { } key)
                return;
            var message = $"• {key.PrivateKeyPath}\n• {key.PublicKeyPath}";
            AlertButton[] buttons = [new(Popups.ButtonText("Yes"), IsDestructive: true), Popups.ButtonText("No")];
            if (await Dialogs.AlertAsync(App.Text("SSHKeyHelper.ConfirmDeletion"), message, AlertStyle.Warning, buttons, Shown) == 0)
                vm.DeleteSelected();
        }

        /// <summary>Upstream's generator, a sheet over the helper: the key's
        /// type, name and email, and an optional passphrase typed twice. Its
        /// checks show under the form when Generate finds them.</summary>
        private static void Generate(Window owner, ViewModels.SSHKeyHelper vm)
        {
            vm.OpenGenerator();
            var generator = vm.Generator;
            var title = App.Text("SSHKeyHelper.Generator");
            var sheet = new Window(title, new Size(500, 0), WindowSizing.FollowContentHeight);
            sheet.ShowModal(owner);
            sheet.Closed += vm.CloseGenerator;

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });
            var types = Models.SSHKeyType.Supported;
            var type = new Select
            {
                Label = App.Text("SSHKeyHelper.Generator.Type"),
                Options = types.Select(t => $"{t.Name}  ({t.Description})").ToList(),
                MinWidth = 0,
            };
            type.SelectedIndex = System.Math.Max(0, types.IndexOf(generator.Type));
            type.SelectionChanged += i => generator.Type = types[i];
            column.Add(Settings.Field(App.Text("SSHKeyHelper.Generator.Type"), type));
            var name = new TextInput { Placeholder = App.Text("SSHKeyHelper.Generator.Name.Placeholder") };
            name.Bind(TextInput.TextProperty, generator, () => generator.Name ?? "", v => generator.Name = v);
            column.Add(Settings.Field(App.Text("SSHKeyHelper.Generator.Name"), name));
            var email = new TextInput { Placeholder = App.Text("SSHKeyHelper.Generator.Email.Placeholder") };
            email.Bind(TextInput.TextProperty, generator, () => generator.Email ?? "", v => generator.Email = v);
            column.Add(Settings.Field(App.Text("SSHKeyHelper.Generator.Email"), email));
            var passphrase = new PasswordInput();
            passphrase.Bind(PasswordInput.TextProperty, generator, () => generator.Passphrase ?? "", v => generator.Passphrase = v);
            var passphraseRow = Settings.Field(App.Text("SSHKeyHelper.Generator.Passphrase"), passphrase);
            column.Add(passphraseRow);
            var confirm = new PasswordInput();
            confirm.Bind(PasswordInput.TextProperty, generator, () => generator.ConfirmedPassphrase ?? "", v => generator.ConfirmedPassphrase = v);
            var confirmRow = Settings.Field(App.Text("SSHKeyHelper.Generator.ConfirmPassphrase"), confirm);
            column.Add(confirmRow);
            var use = new CheckBox(App.Text("SSHKeyHelper.Generator.UsePassphrase"));
            use.Bind(CheckBox.IsCheckedProperty, generator, () => generator.UsePassphrase, v => generator.UsePassphrase = v);
            Bind.OneWay(generator, nameof(generator.UsePassphrase), () => generator.UsePassphrase,
                on => passphraseRow.IsHidden = confirmRow.IsHidden = !on, owner: sheet);
            column.Add(Settings.Field("", use));

            var errors = new TextBlock { TextColor = SemanticColor.Error, IsHidden = true };
            column.Add(errors);
            var buttons = new Row { JustifyContent = Justify.End, Gap = Metrics.DialogButtonGap };
            var cancel = new Button(Popups.ButtonText("Cancel"));
            cancel.Clicked += sheet.Close;
            var start = new Button(Popups.ButtonText("SSHKeyHelper.Generator.Start")) { Role = ButtonRole.Default };
            start.Clicked += () =>
            {
                vm.Generate();
                if (vm.Generator == null)
                {
                    sheet.Close();
                    return;
                }
                var messages = generator.GetErrors()
                    .Select(e => e.ErrorMessage)
                    .Append(generator.ErrorMessage)
                    .Where(m => !string.IsNullOrEmpty(m));
                errors.Text = string.Join("\n", messages);
                errors.IsHidden = false;
            };
            buttons.Add(cancel);
            buttons.Add(start);
            column.Add(buttons);
            sheet.Content = column;
        }
    }
}
