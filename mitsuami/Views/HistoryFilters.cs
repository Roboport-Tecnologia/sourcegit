using System;
using System.Collections.Specialized;
using System.Linq;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's history filter bar, over the history while branches,
    /// tags or folders filter it: the mode's icon (filtered in, or hidden),
    /// the filters as chips that wrap (or, collapsed, how many there are),
    /// a toggle collapsing them and a button clearing them all. The bar's
    /// background and the chips' outlines are drawn; the rest is the
    /// platform's.
    /// </summary>
    public static class HistoryFilters
    {
        public static Node Create(ViewModels.Repository vm)
        {
            var bar = new Column { AlignItems = Align.Stretch };
            bar.Shrink = 0;
            var row = new Row { AlignItems = Align.Center, Padding = new Edges(Spacing.None, Spacing.Md, Spacing.None, Spacing.Sm) };
            row.Add(Background());
            var mode = new SymbolIcon { IconSize = 12, TextColor = SemanticColor.SecondaryLabel }.With(Icons.Get("Filter"));
            row.Add(mode);

            var chips = new Row { AlignItems = Align.Center, Wrap = true, Margin = new Edges(Spacing.Xs, Spacing.Sm) };
            chips.Grow = 1;
            chips.Width = 0;
            row.Add(chips);
            var summary = new TextBlock { TextColor = SemanticColor.SecondaryLabel, Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Sm) };
            summary.Grow = 1;
            row.Add(summary);

            var collapse = new Button(App.Text("Repository.FilterCommits.Collapse"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Lg),
            };
            collapse.Clicked += () => vm.IsHistoryFiltersCollapsed = !vm.IsHistoryFiltersCollapsed;
            row.Add(collapse);
            var clear = new Button(App.Text("Repository.ClearAllCommitsFilter"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Repository.ClearAllCommitsFilter"),
                Margin = new Edges(Spacing.None, Spacing.None, Spacing.None, Metrics.ButtonGap),
            }.With(Icons.Get("RemoveAll", 14, 1));
            clear.Clicked += vm.ClearHistoryFilters;
            row.Add(clear);
            bar.Add(row);
            bar.Add(new Separator());

            // A filter's chip follows it: whether its branch or tag is still
            // there is known once they've loaded.
            var followed = new System.Collections.Generic.List<Models.HistoryFilter>();
            void FilterChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) => Show();
            void Show()
            {
                var filters = vm.UIStates?.HistoryFilters;
                foreach (var f in followed)
                    f.PropertyChanged -= FilterChanged;
                followed.Clear();
                if (filters != null)
                {
                    followed.AddRange(filters);
                    foreach (var f in followed)
                        f.PropertyChanged += FilterChanged;
                }
                bar.IsHidden = filters is not { Count: > 0 };
                if (filters is not { Count: > 0 })
                    return;
                mode.IsHidden = vm.HistoryFilterMode == Models.FilterMode.None;
                mode.SetIcon(Icons.Get(vm.HistoryFilterMode == Models.FilterMode.Excluded ? "EyeClose" : "Filter"));
                var collapsed = vm.IsHistoryFiltersCollapsed;
                chips.IsHidden = collapsed;
                summary.IsHidden = !collapsed;
                summary.Text = $"{filters.Count} {App.Text("Repository.FilterCommits.Summary")}";
                var toggle = App.Text(collapsed ? "Repository.FilterCommits.Expand" : "Repository.FilterCommits.Collapse");
                collapse.Label = toggle;
                collapse.ToolTip = toggle;
                collapse.SetIcon(Icons.Get(collapsed ? "DoubleDown" : "DoubleUp", 12));
                foreach (var chip in chips.Children.ToArray())
                    chip.Destroy();
                foreach (var filter in filters)
                    chips.Add(Chip(vm, filter));
            }

            // The filters live in the repository's UI state, which opening
            // it replaces.
            Models.RepositoryUIStates watched = null;
            void Changed(object sender, NotifyCollectionChangedEventArgs e) => Show();
            void Watch()
            {
                if (watched != null)
                    watched.HistoryFilters.CollectionChanged -= Changed;
                watched = vm.UIStates;
                if (watched != null)
                    watched.HistoryFilters.CollectionChanged += Changed;
                Show();
            }
            Bind.OneWay(vm, nameof(vm.UIStates), () => vm.UIStates, _ => Watch(), owner: bar);
            Bind.OneWay(vm, nameof(vm.HistoryFilterMode), () => vm.HistoryFilterMode, _ => Show(), owner: bar);
            Bind.OneWay(vm, nameof(vm.IsHistoryFiltersCollapsed), () => vm.IsHistoryFiltersCollapsed, _ => Show(), owner: bar);
            bar.Destroyed += () =>
            {
                if (watched != null)
                    watched.HistoryFilters.CollectionChanged -= Changed;
                foreach (var f in followed)
                    f.PropertyChanged -= FilterChanged;
            };
            return bar;
        }

        /// <summary>A filter: 20 points high in a 22-point line, outlined
        /// in green (in) or red (hidden), its kind's icon (orange Error when
        /// its branch or tag is gone), the pattern without its refs prefix
        /// and a button removing it.</summary>
        private static Node Chip(ViewModels.Repository vm, Models.HistoryFilter filter)
        {
            var line = new Row { AlignItems = Align.Center, Margin = new Edges(Spacing.Xs, Spacing.Sm, Spacing.Xs, Spacing.None) };
            line.MinHeight = 20;
            var chip = new Row { AlignItems = Align.Center, Padding = new Edges(Spacing.None, Spacing.Sm) };
            chip.MinHeight = 20;
            var (r, g, b) = filter.Mode == Models.FilterMode.Excluded ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)128, (byte)0);
            chip.Add(Outline(Color.FromRgb(r, g, b)));

            var isRef = filter.Type is Models.FilterType.LocalBranch or Models.FilterType.RemoteBranch or Models.FilterType.Tag;
            var icon = !isRef ? "Folder" : !filter.IsValid ? "Error" : filter.Type == Models.FilterType.Tag ? "Tag" : "Branch";
            chip.Add(new SymbolIcon { IconSize = 12, TextColor = isRef && !filter.IsValid ? Color.FromRgb(255, 140, 0) : SemanticColor.Label }.With(Icons.Get(icon)));

            var pattern = filter.Pattern ?? "";
            if (pattern.StartsWith("refs/heads/", StringComparison.Ordinal))
                pattern = pattern[11..];
            else if (pattern.StartsWith("refs/remotes/", StringComparison.Ordinal))
                pattern = pattern[13..];
            var text = new TextBlock(pattern) { MaxLines = 1, Margin = new Edges(Spacing.None, Spacing.Sm, Spacing.None, Spacing.Xs) };
            text.MaxWidth = 480;
            text.ToolTip = filter.Pattern;
            chip.Add(text);

            var remove = new Button($"{App.Text("Repository.FilterCommits.Default")} {pattern}")
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
            }.With(Icons.Get("Close", 8));
            remove.Clicked += () => vm.RemoveHistoryFilter(filter);
            chip.Add(remove);
            line.Add(chip);
            return line;
        }

        /// <summary>Behind the bar: upstream's popup colour, the controls'
        /// background here.</summary>
        private static DrawnView Background() =>
            new(default, (canvas, size) => canvas.FillRect(new Rect(0, 0, size.Width, size.Height), SemanticColor.ControlBackground))
            {
                DebugName = "HistoryFilterBar",
                Position = Position.Absolute,
                Inset = new Edges(0),
            };

        /// <summary>A chip's outline, its ends round.</summary>
        private static DrawnView Outline(Color color) =>
            new(default, (canvas, size) =>
                canvas.StrokeRect(new Rect(0.5f, 0.5f, size.Width - 1, size.Height - 1), color, 1, (size.Height - 1) / 2))
            {
                DebugName = "HistoryFilterChip",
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
