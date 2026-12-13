using System.Linq;

using Mitsuamia;

using static SourceGit.Views.PaneGlyphs;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>Views/Conflict.axaml</c>, the detail of a conflicted
    /// file among the local changes, in a box with upstream's 4-point
    /// corners: the conflict icon (64 points) and "Conflicts", the file's
    /// marker in a red pill and what conflicts, a box saying which commit
    /// is mine and which theirs, then Use Theirs, Use Mine and Merge (for a
    /// text file), whose arrow offers the external merge tool. Once
    /// resolved: a green check, "Resolved" and that the file can be staged.
    /// </summary>
    public static class Conflict
    {
        public static Node Create(ViewModels.Repository repo, ViewModels.Conflict vm)
        {
            var box = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center };
            box.Grow = 1;
            box.Add(Outline(SemanticColor.Separator, 4));

            var conflicted = new Column { AlignItems = Align.Center };
            conflicted.Add(Glyph(Icons.Get("Conflict"), 64, SemanticColor.SecondaryLabel));
            conflicted.Add(new TextBlock(App.Text("WorkingCopy.Conflicts"))
            {
                TextStyle = TextStyle.Title,
                FontWeight = FontWeight.Bold,
                TextColor = SemanticColor.SecondaryLabel,
                Margin = new Edges(Spacing.Lg, Spacing.None),
            });

            var what = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Margin = new Edges(Spacing.None, Spacing.None, Spacing.Sm, Spacing.None) };
            var marker = new Row { AlignItems = Align.Center, Padding = new Edges(Spacing.None, Spacing.Sm) };
            marker.Height = 16;
            marker.Add(Pill());
            marker.Add(new TextBlock(vm.Marker) { TextStyle = TextStyle.Caption, FontWeight = FontWeight.Bold, TextColor = Color.FromRgb(255, 255, 255) });
            what.Add(marker);
            what.Add(new TextBlock(vm.Description));
            conflicted.Add(what);

            // Upstream's grid: the labels right-aligned in a column of
            // their own, each row 32 points high.
            var sides = new Row { AlignItems = Align.Stretch, Gap = Spacing.Lg, Padding = new Edges(Spacing.Sm, Spacing.Sm, Spacing.Sm, Spacing.Lg), Margin = new Edges(Spacing.None, Spacing.Lg) };
            sides.Add(Outline(SemanticColor.Separator, 4));
            var labels = new Column { AlignItems = Align.End };
            var values = new Column { AlignItems = Align.Start };
            values.Grow = 1;
            values.MinWidth = 0;
            foreach (var label in new[] { "MINE", "THEIRS" })
            {
                var text = new TextBlock(label) { FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel };
                var line = new Row { AlignItems = Align.Center };
                line.Height = 32;
                line.Add(text);
                labels.Add(line);
            }
            var mine = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };
            mine.Height = 32;
            var theirs = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };
            theirs.Height = 32;
            values.Add(mine);
            values.Add(theirs);
            sides.Add(labels);
            sides.Add(values);
            conflicted.Add(sides);

            var buttons = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Margin = new Edges(Spacing.Sm, Spacing.None, Spacing.None, Spacing.None) };
            var useTheirs = new Button(Popups.ButtonText("WorkingCopy.Conflicts.UseTheirs"));
            useTheirs.SetIcon(Icons.Get("Incoming", 12));
            useTheirs.Clicked += () => _ = vm.UseTheirsAsync();
            buttons.Add(useTheirs);
            var useMine = new Button(Popups.ButtonText("WorkingCopy.Conflicts.UseMine"));
            useMine.SetIcon(Icons.Get("Local", 12));
            useMine.Clicked += () => _ = vm.UseMineAsync();
            buttons.Add(useMine);
            var merge = new SplitButton(Popups.ButtonText("WorkingCopy.Conflicts.Merge")) { Style = ButtonStyle.Prominent };
            merge.SetIcon(Icons.Get("Conflict", 12));
            merge.Clicked += () =>
            {
                if (vm.CreateOpenMergeEditorRequest() is { } editor)
                    MergeEditor.Show(repo, editor);
            };
            merge.Menu = [new MenuItem(App.Text("WorkingCopy.Conflicts.MergeExternal"), () => _ = vm.MergeExternalAsync())];
            buttons.Add(merge);
            conflicted.Add(buttons);
            box.Add(conflicted);

            var resolved = new Column { AlignItems = Align.Center };
            resolved.Add(Glyph(Icons.Get("Check"), 64, Color.FromRgb(0, 128, 0)));
            resolved.Add(new TextBlock(App.Text("WorkingCopy.Conflicts.Resolved"))
            {
                TextStyle = TextStyle.Title,
                FontWeight = FontWeight.Bold,
                TextColor = SemanticColor.SecondaryLabel,
                Margin = new Edges(Spacing.Lg, Spacing.None, Spacing.Sm, Spacing.None),
            });
            resolved.Add(new TextBlock(App.Text("WorkingCopy.CanStageTip")) { TextColor = SemanticColor.SecondaryLabel });
            box.Add(resolved);

            Bind.OneWay(vm, nameof(vm.State), () => vm.State, state =>
            {
                conflicted.IsHidden = state == Models.ConflictFileState.Resolved;
                resolved.IsHidden = state != Models.ConflictFileState.Resolved;
                merge.IsHidden = state != Models.ConflictFileState.UnmergedText;
            }, owner: box);
            Bind.OneWay(vm, nameof(vm.Mine), () => vm.Mine, side => Side(mine, repo, side), owner: mine);
            Bind.OneWay(vm, nameof(vm.Theirs), () => vm.Theirs, side => Side(theirs, repo, side), owner: theirs);
            return box;
        }

        /// <summary>A side: a commit's refs, its short SHA (a link to it in
        /// upstream's orange) and subject; or what it is, after the changes
        /// icon ("Stash or Patch").</summary>
        internal static void Side(Row row, ViewModels.Repository repo, object side)
        {
            foreach (var child in row.Children.ToArray())
                child.Destroy();
            switch (side)
            {
                case Models.Commit commit:
                    var refs = new CommitRefs();
                    refs.Show(commit, repo.Remotes.Count == 1, useGraphColor: false);
                    row.Add(refs.View);
                    var sha = new TextBlock(commit.SHA.Length > 10 ? commit.SHA[..10] : commit.SHA)
                    {
                        TextStyle = TextStyle.Monospace,
                        TextColor = Color.FromRgb(255, 140, 0),
                        ToolTip = commit.SHA,
                    };
                    var link = new Row();
                    link.Add(sha);
                    link.Clicked += () => repo.NavigateToCommit(commit.SHA);
                    row.Add(link);
                    var subject = new TextBlock(commit.Subject) { MaxLines = 1 };
                    subject.Shrink = 1;
                    subject.MinWidth = 0;
                    row.Add(subject);
                    break;
                case string text:
                    row.Add(Glyph(Icons.Get("Changes"), 12, SemanticColor.Label));
                    row.Add(new TextBlock(text));
                    break;
            }
        }

        /// <summary>A box's outline, in its corners' radius, filling the box behind
        /// what's in it.</summary>
        private static DrawnView Outline(Color color, float radius) => Behind(new DrawnView(new Size(0, 0),
            (canvas, size) => canvas.StrokeRect(new Rect(0.5f, 0.5f, size.Width - 1, size.Height - 1), color, 1, radius))
        {
            DebugName = "ConflictBox",
        });

        /// <summary>Behind the file's marker: upstream's red pill.</summary>
        private static DrawnView Pill() => Behind(new DrawnView(new Size(0, 0),
            (canvas, size) => canvas.FillRect(new Rect(0, 0, size.Width, size.Height), Color.FromRgb(255, 0, 0), size.Height / 2))
        {
            DebugName = "ConflictMarker",
        });

        /// <summary>Placed over the whole of its parent, out of its flow.</summary>
        private static DrawnView Behind(DrawnView view)
        {
            view.Position = Position.Absolute;
            view.Inset = new Edges(0);
            return view;
        }
    }
}
