using System;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's conventional commit message builder
    /// (<c>Views/ConventionalCommitMessageBuilder.axaml</c>), a 600-point
    /// sheet as upstream's window: the type (the repository's own list, if
    /// it has one), scope, short description, detail, breaking changes and
    /// closed issue; Sure puts the message in the commit message box, once
    /// the required fields are filled.
    /// </summary>
    public static class ConventionalCommit
    {
        /// <summary>The sheet showing, if any: for captures.</summary>
        public static Window Shown { get; private set; }

        public static void Show(ViewModels.Repository repo, Action<string> apply)
        {
            var vm = new ViewModels.ConventionalCommitMessageBuilder(repo.Settings.ConventionalTypesOverride, apply);
            var title = App.Text("ConventionalCommit");
            var sheet = Shown = new Window(title, new Size(600, 0), WindowSizing.FollowContentHeight);
            sheet.Closed += () => Shown = null;
            sheet.ShowModal(App.MainWindow);

            var column = new Column { Padding = Metrics.Panel, Gap = Metrics.PanelGap, AlignItems = Align.Stretch };
            column.Add(new TextBlock(title) { TextStyle = TextStyle.Headline });
            var types = vm.Types;
            var type = new Select
            {
                Label = App.Text("ConventionalCommit.Type"),
                Options = types.Select(t => $"{t.Name} ({t.Type})  {t.Description}").ToList(),
                MinWidth = 0,
            };
            type.SelectedIndex = Math.Max(0, types.IndexOf(vm.SelectedType));
            type.SelectionChanged += i => vm.SelectedType = types[i];
            column.Add(Settings.Field(App.Text("ConventionalCommit.Type"), type));
            column.Add(Settings.Field(App.Text("ConventionalCommit.Scope"),
                Field(vm, nameof(vm.Scope), () => vm.Scope, v => vm.Scope = v, App.Text("Optional"))));
            column.Add(Settings.Field(App.Text("ConventionalCommit.ShortDescription"),
                Field(vm, nameof(vm.Description), () => vm.Description, v => vm.Description = v, "")));
            column.Add(Settings.Field(App.Text("ConventionalCommit.Detail"),
                Area(vm, nameof(vm.Detail), () => vm.Detail, v => vm.Detail = v), top: true));
            column.Add(Settings.Field(App.Text("ConventionalCommit.BreakingChanges"),
                Area(vm, nameof(vm.BreakingChanges), () => vm.BreakingChanges, v => vm.BreakingChanges = v), top: true));
            column.Add(Settings.Field(App.Text("ConventionalCommit.ClosedIssue"),
                Field(vm, nameof(vm.ClosedIssue), () => vm.ClosedIssue, v => vm.ClosedIssue = v, App.Text("Optional"))));

            var errors = new TextBlock { TextColor = SemanticColor.Error, IsHidden = true };
            column.Add(errors);
            var buttons = new Row { JustifyContent = Justify.End, Gap = Metrics.DialogButtonGap };
            var cancel = new Button(Popups.ButtonText("Cancel"));
            cancel.Clicked += sheet.Close;
            buttons.Add(cancel);
            var sure = new Button(Popups.ButtonText("Sure")) { Role = ButtonRole.Default };
            sure.Clicked += () =>
            {
                if (vm.Apply())
                {
                    sheet.Close();
                    return;
                }
                errors.Text = string.Join("\n", vm.GetErrors().Select(e => e.ErrorMessage).Where(m => !string.IsNullOrEmpty(m)));
                errors.IsHidden = false;
            };
            buttons.Add(sure);
            column.Add(buttons);
            sheet.Content = column;
        }

        private static TextInput Field(System.ComponentModel.INotifyPropertyChanged vm, string property, Func<string> get, Action<string> set, string placeholder)
        {
            var input = new TextInput { Placeholder = placeholder };
            input.Bind(TextInput.TextProperty, vm, () => get() ?? "", set, property);
            return input;
        }

        /// <summary>Upstream's 96-point boxes for the longer texts.</summary>
        private static TextArea Area(System.ComponentModel.INotifyPropertyChanged vm, string property, Func<string> get, Action<string> set)
        {
            var area = new TextArea { Placeholder = App.Text("Optional") };
            area.Height = 96;
            area.Bind(TextArea.TextProperty, vm, () => get() ?? "", set, property);
            return area;
        }
    }
}
