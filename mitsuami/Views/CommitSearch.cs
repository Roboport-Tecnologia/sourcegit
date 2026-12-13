using System.Collections.Generic;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>CommitSearchView</c>, in the sidebar's place while
    /// searching: its title, the platform's search field, what to search
    /// by, whether only in the current branch, then the commits found
    /// (picking one navigates to it). Upstream's suggestions (paths or
    /// authors) are the field's own.
    /// </summary>
    public static class CommitSearch
    {
        public static Node Create(ViewModels.SearchCommitContext ctx)
        {
            var panel = new Column { AlignItems = Align.Stretch, Padding = new Edges(Spacing.None, Spacing.Xs, Spacing.None, Spacing.Sm) };
            // Upstream's back button before the title, which stays centred, and
            // Escape: both leave the search, as Ctrl+Shift+F does. Escape goes to
            // the field first, which uses it to close its suggestions.
            var header = new Row { AlignItems = Align.Center, Margin = new Edges(Spacing.Xs, Spacing.None) };
            var back = new Button(App.Text("Repository.Search.Back"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Repository.Search.Back"),
            }.With(Icons.Get("ArrowLeft", 14));
            back.Clicked += ctx.StopSearch;
            // Equal sides round the title keep it in the middle of the panel.
            var start = new Row { AlignItems = Align.Center };
            start.Grow = 1;
            start.Basis = 0;
            start.Add(back);
            header.Add(start);
            header.Add(new TextBlock(App.Text("Repository.Search"))
            {
                TextColor = SemanticColor.SecondaryLabel,
                FontWeight = FontWeight.Bold,
            });
            var end = new Row();
            end.Grow = 1;
            end.Basis = 0;
            header.Add(end);
            panel.Add(header);
            panel.OnKey(new Shortcut(Key.Escape), ctx.StopSearch);

            // Upstream searches on Return: git takes a while, and a search
            // clears the suggestions.
            var field = new SearchInput { Placeholder = App.Text("Repository.Search.ToolTip"), SearchesOnReturn = true };
            Bind.OneWay(ctx, nameof(ctx.Filter), () => ctx.Filter, v => field.Text = v ?? "", owner: panel);
            field.TextChanged += text => ctx.Filter = text;
            // On Return, and when the field is cleared.
            field.Searched += text =>
            {
                ctx.Filter = text;
                if (string.IsNullOrEmpty(text))
                    ctx.ClearFilter();
                else
                    ctx.StartSearch();
            };
            // Upstream's suggestions while typing a path or an author, as
            // the platform suggests under a field: a file's name and folder,
            // or an author's name and email. Picking one searches for it, as
            // upstream's Enter or tap.
            Bind.OneWay(ctx, nameof(ctx.Suggestions), () => ctx.Suggestions, suggestions =>
            {
                field.Suggestions = (suggestions ?? []).Select(s => s switch
                {
                    Models.User user => (user.Name, (string)user.Email),
                    string path => (System.IO.Path.GetFileName(path), System.IO.Path.GetDirectoryName(path)),
                    var other => (other.ToString(), null),
                }).ToList();
            }, owner: panel);
            field.SuggestionChosen += index =>
            {
                if (ctx.Suggestions is not { } suggestions || index >= suggestions.Count)
                    return;
                ctx.Filter = suggestions[index] is Models.User user ? user.ToString().EscapeForBRE() : suggestions[index] as string;
                ctx.StartSearch();
            };
            panel.Add(field);

            // Upstream's "SEARCH BY" label beside the methods, and under
            // them the current-branch check for every method but SHA.
            var by = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Margin = new Edges(Spacing.Xs) };
            by.Add(new TextBlock(App.Text("Repository.Search.Method")) { TextColor = SemanticColor.SecondaryLabel, FontWeight = FontWeight.Bold });
            var method = new Select
            {
                Label = App.Text("Repository.Search.Method"),
                Options =
                [
                    App.Text("Repository.Search.BySHA"),
                    App.Text("Repository.Search.ByAuthor"),
                    App.Text("Repository.Search.ByMessage"),
                    App.Text("Repository.Search.ByPath"),
                    App.Text("Repository.Search.ByContent"),
                ],
            };
            method.Grow = 1;
            method.SelectionChanged += i => ctx.Method = i;
            by.Add(method);
            panel.Add(by);
            var current = new CheckBox(App.Text("Repository.Search.InCurrentBranch")) { Margin = new Edges(Spacing.None, Spacing.Xs, Spacing.Xs, Spacing.None) };
            current.Toggled += on => ctx.OnlySearchCurrentBranch = on;
            panel.Add(current);
            Bind.OneWay(ctx, nameof(ctx.Method), () => ctx.Method, i =>
            {
                method.SelectedIndex = i;
                current.IsHidden = i == 0;
            }, owner: panel);
            Bind.OneWay(ctx, nameof(ctx.OnlySearchCurrentBranch), () => ctx.OnlySearchCurrentBranch, on => current.IsChecked = on, owner: panel);

            // The commits found, over upstream's empty icon or a spinner.
            var area = new Column { AlignItems = Align.Stretch, JustifyContent = Justify.Center, Margin = new Edges(Spacing.Sm, Spacing.None) };
            area.Grow = 1;
            area.MinHeight = 0;
            // Each search brings new commits: their rows are made again, as the
            // old key (the SHA) would have too.
            var results = new ListView<Models.Commit>(Row, flags: RowsCreateFlags.NoRowAnimations, estimatedRowHeight: 28)
            {
                SelectionMode = SelectionMode.Single,
                ItemComparer = KeyComparer.By((Models.Commit c) => c.SHA),
            };
            results.Grow = 1;
            results.MinHeight = 0;
            results.SelectionChanged += selected => ctx.Selected = selected is [var commit] ? commit : null;
            area.Add(results);
            var empty = new SymbolIcon { IconSize = 48, TextColor = SemanticColor.SecondaryLabel, AlignSelf = Align.Center }.With(Icons.Get("Empty"));
            area.Add(empty);
            var spinner = new Spinner { IsRunning = true, AlignSelf = Align.Center };
            area.Add(spinner);
            panel.Add(area);

            void Show()
            {
                var found = ctx.Results ?? [];
                results.Items = found;
                results.IsHidden = found.Count == 0;
                empty.IsHidden = !(found.Count == 0 && !ctx.IsQuerying);
                spinner.IsHidden = !ctx.IsQuerying;
            }
            Bind.OneWay(ctx, nameof(ctx.Results), () => ctx.Results, _ => Show(), owner: panel);
            Bind.OneWay(ctx, nameof(ctx.IsQuerying), () => ctx.IsQuerying, _ => Show(), owner: panel);
            Bind.OneWay(ctx, nameof(ctx.Selected), () => ctx.Selected, c => results.SelectedItems = c == null ? [] : [c], owner: panel);
            return panel;
        }

        /// <summary>A commit found: its author's avatar in 24 points, a
        /// green check when it's in the current branch, the subject, and
        /// the date in the secondary colour.</summary>
        private static Node Row(Models.Commit commit)
        {
            var row = new Row { AlignItems = Align.Center, Padding = Metrics.ListRow() };
            var face = new Row { AlignItems = Align.Center, JustifyContent = Justify.Center };
            face.Width = 24;
            face.Shrink = 0;
            var avatar = new Avatar(16, menu: false) { User = commit.Author };
            face.Add(avatar.View);
            row.Add(face);
            if (commit.IsMerged)
                row.Add(new SymbolIcon { IconSize = 14, TextColor = Color.FromRgb(0, 128, 0), Margin = new Edges(Spacing.None, Spacing.Xs, Spacing.None, Spacing.None) }.With(Icons.Get("Check")));
            var subject = new TextBlock(commit.Subject) { MaxLines = 1, Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs) };
            subject.Grow = 1;
            subject.Width = 0;
            row.Add(subject);
            row.Add(new TextBlock(Models.DateTimeFormat.Format(commit.CommitterTime, true)) { TextColor = SemanticColor.SecondaryLabel, Margin = new Edges(Spacing.None, Spacing.Xs) });
            row.ToolTip = $"{commit.SHA[..10]}  {commit.Subject}";
            return row;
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
