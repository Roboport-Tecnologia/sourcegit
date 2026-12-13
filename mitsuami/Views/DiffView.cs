using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

using Mitsuamia;

using static SourceGit.Views.PaneGlyphs;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's diff view (<c>Views/DiffView.axaml</c>, <c>ImageDiffView</c>):
    /// the file's title, then its diff. Images show side by side, old and
    /// new with their sizes; binaries and LFS objects their old and new
    /// sizes; submodules their old and new commits; no change says so.
    /// Text shows in the code view (bemtvi). Upstream's swipe,
    /// blend and difference modes for images wait for it, as they composite pixels.
    /// Until a file is picked, upstream's welcome.
    /// </summary>
    public static class DiffView
    {
        /// <summary>The diff of what <paramref name="property"/> gives (a
        /// <see cref="ViewModels.DiffContext"/>, or nothing for the welcome).</summary>
        /// <param name="repo">The repository, where a local change's lines can be staged and
        /// discarded: the editor's menu offers that only with one.</param>
        /// <param name="rememberPlaces">For what's picked from a list of revisions: each diff comes
        /// back where it was left, and starts at the top of the file.</param>
        public static Node Create(INotifyPropertyChanged source, string property, Func<object> diff, ViewModels.Repository repo = null, bool rememberPlaces = false)
        {
            var pane = new CodePane();
            pane.Node.MinWidth = 100;
            Node shown = null;
            Bind.OneWay(source, property, diff, value =>
            {
                shown?.Destroy();
                if (value is ViewModels.DiffContext context)
                {
                    shown = Diff(context, pane, repo, rememberPlaces);
                }
                else
                {
                    pane.HideCode();
                    shown = Welcome();
                }
                pane.Top.Add(shown);
            }, owner: pane.Node);
            return pane.Node;
        }

        private static Node Welcome()
        {
            var column = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center, Gap = Spacing.Lg };
            column.Grow = 1;
            column.Add(Glyph(Icons.Get("Diff"), 64, SemanticColor.SecondaryLabel));
            column.Add(new TextBlock(App.Text("Diff.Welcome")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
            return column;
        }

        private static Node Diff(ViewModels.DiffContext context, CodePane pane, ViewModels.Repository repo, bool rememberPlaces)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            column.Grow = 1;
            column.MinHeight = 0;
            var header = new Row { AlignItems = Align.Center, Gap = Spacing.Sm, Padding = new Edges(Spacing.Xs, Spacing.Xs) };
            // The file it's now: a rename's title is its old path, an
            // arrow, then its new one.
            header.Add(FileIcons.File(context.Title.Split(" → ")[^1]));
            var title = new TextBlock(context.Title) { TextStyle = TextStyle.Caption, MaxLines = 1, ToolTip = context.Title };
            title.Grow = 1;
            title.Shrink = 1;
            title.MinWidth = 0;
            header.Add(title);
            if (context.OldMode != context.NewMode && context.OldMode != 0 && context.NewMode != 0)
                header.Add(new TextBlock($"{Convert.ToString(context.OldMode, 8)} → {Convert.ToString(context.NewMode, 8)}") { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
            var merger = new Button(App.Text("Diff.UseMerger"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Diff.UseMerger"),
            };
            merger.SetIcon(Icons.Get("OpenWith", 12));
            merger.Clicked += context.OpenExternalMergeTool;
            if (repo != null)
                ApplyWhatThePluginAsks(context, pane, repo, header);
            var layout = Toolbar(pane);
            Bind.OneWay(context, nameof(context.IsTextDiff), () => context.IsTextDiff, text => layout.IsHidden = !text, owner: layout);
            header.Add(layout);
            header.Add(IgnoreWhitespace(context));
            header.Add(merger);
            column.Add(header);

            var body = new Column { AlignItems = Align.Stretch };
            body.Grow = 1;
            body.MinHeight = 0;
            column.Add(body);
            Node shown = null;
            Bind.OneWay(context, nameof(context.Content), () => context.Content, content =>
            {
                // Upstream's model wraps text by its unified or side by side preference.
                // The plugin lays out the same lines either way (the toolbar).
                if (content is ViewModels.TextDiffContext text)
                {
                    shown?.Destroy();
                    shown = null;
                    body.IsHidden = true;
                    var actions = repo == null ? [] : LineActions(text.Option);
                    pane.Code().ShowDiff(context.Title.Split(" → ")[^1], text.Data, actions, rememberPlaces ? text.Option.ToString() : null);
                    return;
                }
                // Loading: what's showing stays until the next is here, with no flash.
                if (content == null && pane.ShowsCode)
                    return;
                pane.HideCode();
                body.IsHidden = false;
                shown?.Destroy();
                shown = Content(content);
                body.Add(shown);
            }, owner: body);
            return column;
        }

        /// <summary>Upstream's floating buttons for a local change, as the editor's own
        /// right-click menu: staging or discarding, or unstaging if it's staged. Labelled
        /// here, where the translations are.</summary>
        private static (string, string)[] LineActions(Models.DiffOption option)
        {
            if (!option.IsLocalChange)
                return [];
            return option.IsUnstaged
                ? [("stage", App.Text("Hunk.Stage")), ("discard", App.Text("Hunk.Discard"))]
                : [("unstage", App.Text("Hunk.Unstage"))];
        }

        /// <summary>What the plugin's menu and keys ask for, while <paramref name="owner"/>,
        /// this diff's header, is there.</summary>
        private static void ApplyWhatThePluginAsks(ViewModels.DiffContext context, CodePane pane, ViewModels.Repository repo, Node owner)
        {
            void Heard(string name, string json)
            {
                if (name != "chunk" || JsonNode.Parse(json) is not { } chunk)
                    return;
                if (context.Content is not ViewModels.TextDiffContext { Data: { } diff, Option: { } option })
                    return;
                _ = ApplyToRepository(repo, option, diff,
                    chunk["action"]?.GetValue<string>(),
                    chunk["first"]?.GetValue<int>() ?? 0,
                    chunk["last"]?.GetValue<int>() ?? 0,
                    chunk["combined"]?.GetValue<bool>() ?? true,
                    chunk["is_old"]?.GetValue<bool>() ?? false);
            }
            pane.PluginEvent += Heard;
            owner.Destroyed += () => pane.PluginEvent -= Heard;
        }

        private static async Task ApplyToRepository(ViewModels.Repository repo, Models.DiffOption option, Models.TextDiff diff,
            string action, int first, int last, bool combined, bool isOld)
        {
            using var lockWatcher = repo.LockWatcher();
            if (await ApplyChunk(repo.FullPath, option, diff, action, first, last, combined, isOld))
                repo.MarkWorkingCopyDirtyManually();
        }

        /// <summary>Upstream's stage, unstage and discard of a chunk
        /// (<c>TextDiffView.axaml.cs</c>): a patch of those lines, which git applies. Whether it
        /// did something; what doesn't fit the change, like staging what's staged, does
        /// nothing.</summary>
        internal static async Task<bool> ApplyChunk(string repo, Models.DiffOption option, Models.TextDiff diff,
            string action, int first, int last, bool combined, bool isOld)
        {
            if (!option.IsLocalChange)
                return false;
            var (revert, args) = (action, option.IsUnstaged) switch
            {
                ("stage", true) => (false, "--cache --index"),
                ("unstage", false) => (true, "--cache --index --reverse"),
                ("discard", true) => (true, "--reverse"),
                _ => (false, null),
            };
            if (args == null)
                return false;
            var patch = new Models.PatchGenerator(option, diff, first, last, combined, isOld);
            if (!patch.IsValid)
                return false;
            var file = Path.GetTempFileName();
            try
            {
                patch.Generate(file, revert);
                return await new Commands.Apply(repo, file, true, "nowarn", args).ExecAsync();
            }
            finally
            {
                File.Delete(file);
            }
        }

        /// <summary>Upstream's toolbar for a text diff, none of which asks git again:
        /// going through its changes, with where the cursor is among them, more or fewer lines
        /// around them or all of them, syntax, word wrap with one pane, hidden symbols, side
        /// by side.</summary>
        private static Row Toolbar(CodePane pane)
        {
            var port = PortSettings.Instance;
            var pref = ViewModels.Preferences.Instance;
            var row = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };

            Button Go(string text, string icon, string where)
            {
                var button = IconButton(text, icon);
                button.Clicked += () => pane.Showing?.GoToChange(where);
                return button;
            }
            var position = new TextBlock("-/-") { TextStyle = TextStyle.Caption, MaxLines = 1 };
            void Heard(string name, string json)
            {
                if (name != "change_position" || JsonNode.Parse(json) is not { } at)
                    return;
                var index = at["at"]?.GetValue<int>() ?? 0;
                position.Text = $"{(index == 0 ? "-" : index.ToString())}/{at["total"]?.GetValue<int>() ?? 0}";
            }
            pane.PluginEvent += Heard;
            row.Destroyed += () => pane.PluginEvent -= Heard;
            row.Add(Go("Diff.First", "Top", "first"));
            row.Add(Go("Diff.Prev", "Up", "prev"));
            row.Add(position);
            row.Add(Go("Diff.Next", "Down", "next"));
            row.Add(Go("Diff.Last", "Bottom", "last"));

            var more = IconButton("Diff.VisualLines.Incr", "Lines.Incr");
            var fewer = IconButton("Diff.VisualLines.Decr", "Lines.Decr");
            void Enable()
            {
                more.IsEnabled = !port.EditorDiffAllLines;
                fewer.IsEnabled = !port.EditorDiffAllLines && port.EditorDiffContext > PortSettings.MinDiffContext;
            }
            more.Clicked += () =>
            {
                port.EditorDiffContext++;
                Enable();
                CodeView.SettingsChanged();
            };
            fewer.Clicked += () =>
            {
                port.EditorDiffContext = Math.Max(PortSettings.MinDiffContext, port.EditorDiffContext - 1);
                Enable();
                CodeView.SettingsChanged();
            };
            var all = IconToggle("Diff.VisualLines.All", "Lines.All", port.EditorDiffAllLines);
            all.Toggled += on =>
            {
                port.EditorDiffAllLines = on;
                Enable();
                CodeView.SettingsChanged();
            };
            Enable();
            row.Add(more);
            row.Add(fewer);
            row.Add(all);

            ToggleButton Pref(string text, string icon, bool on, Action<bool> set)
            {
                var toggle = IconToggle(text, icon, on);
                toggle.Toggled += value =>
                {
                    set(value);
                    CodeView.SettingsChanged();
                };
                return toggle;
            }
            row.Add(Pref("Diff.SyntaxHighlight", "SyntaxHighlight", pref.UseSyntaxHighlighting, v => pref.UseSyntaxHighlighting = v));
            var wrap = Pref("Diff.ToggleWordWrap", "WordWrap", pref.EnableDiffViewWordWrap, v => pref.EnableDiffViewWordWrap = v);
            wrap.IsHidden = pref.UseSideBySideDiff;
            row.Add(wrap);
            row.Add(Pref("Diff.ShowHiddenSymbols", "HiddenSymbol", pref.ShowHiddenSymbolsInDiffView, v => pref.ShowHiddenSymbolsInDiffView = v));
            row.Add(Pref("Diff.SideBySide", "Layout", pref.UseSideBySideDiff, v =>
            {
                pref.UseSideBySideDiff = v;
                wrap.IsHidden = v;
            }));
            return row;
        }

        /// <summary>Upstream's: it changes what git sends, so the diff is read again. It
        /// shows where whitespace can matter, as upstream's model says.</summary>
        private static ToggleButton IgnoreWhitespace(ViewModels.DiffContext context)
        {
            var pref = ViewModels.Preferences.Instance;
            var toggle = IconToggle("Diff.IgnoreWhitespace", "Whitespace", pref.IgnoreWhitespaceChangesInDiff);
            toggle.Toggled += on =>
            {
                pref.IgnoreWhitespaceChangesInDiff = on;
                context.CheckSettings();
            };
            Bind.OneWay(context, nameof(context.IsIgnoreWhitespaceVisible), () => context.IsIgnoreWhitespaceVisible,
                visible => toggle.IsHidden = !visible, owner: toggle);
            return toggle;
        }

        private static Button IconButton(string text, string icon)
        {
            var button = new Button(App.Text(text))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text(text),
            };
            button.SetIcon(Icons.Get(icon, 12));
            return button;
        }

        private static ToggleButton IconToggle(string text, string icon, bool on)
        {
            var button = new ToggleButton(App.Text(text))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text(text),
                IsChecked = on,
            };
            button.SetIcon(Icons.Get(icon, 12));
            return button;
        }

        private static Node Content(object content)
        {
            var column = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center, Gap = Spacing.Md };
            column.Grow = 1;
            column.MinHeight = 0;
            switch (content)
            {
                case Models.ImageDiff image:
                    return Images(image);
                case Models.BinaryDiff binary:
                    column.Add(new TextBlock(App.Text("Diff.Binary")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(Glyph(Icons.Get("Binary"), 64, SemanticColor.SecondaryLabel));
                    column.Add(Sizes(binary.OldSize, binary.NewSize));
                    break;
                case Models.LFSDiff lfs:
                    column.Add(new TextBlock(App.Text("Diff.LFS")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(Glyph(Icons.Get("LFS"), 64, SemanticColor.SecondaryLabel));
                    column.Add(Sizes(lfs.Old.Size, lfs.New.Size));
                    break;
                case Models.SubmoduleDiff submodule:
                    column.JustifyContent = Justify.Start;
                    column.AlignItems = Align.Stretch;
                    column.Padding = Spacing.Md;
                    column.Add(new TextBlock(App.Text("Diff.Submodule")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    if (submodule.New == null)
                        column.Add(new TextBlock(App.Text("Diff.Submodule.Deleted")) { FontWeight = FontWeight.Bold, TextColor = SemanticColor.Error });
                    if (submodule.Old != null)
                        column.Add(Commit(App.Text("Diff.Old"), submodule.Old));
                    if (submodule.New != null)
                        column.Add(Commit(App.Text("Diff.New"), submodule.New));
                    break;
                case Models.NoOrEOLChange:
                    column.Add(Glyph(Icons.Get("Check"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("Diff.NoChange")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    break;
                case null:
                    column.Add(new Spinner { IsRunning = true });
                    break;
                case Models.EmptyFile:
                    column.Add(Glyph(Icons.Get("File.Empty"), 64, SemanticColor.SecondaryLabel));
                    column.Add(new TextBlock(App.Text("Diff.EmptyFile")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    break;
                // Its sizes; upstream's tab with the images waits.
                case ViewModels.LFSImageDiff lfsImage:
                    column.Add(new TextBlock(App.Text("Diff.LFS")) { TextStyle = TextStyle.Title, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
                    column.Add(Glyph(Icons.Get("LFS"), 64, SemanticColor.SecondaryLabel));
                    column.Add(Sizes(lfsImage.LFS.Old.Size, lfsImage.LFS.New.Size));
                    break;
                default:
                    // On screen: thrown, it left the pane empty.
                    column.Add(new TextBlock($"No view for a diff's {content.GetType().Name}") { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
                    break;
            }
            return column;
        }

        /// <summary>Upstream's side by side: each image as large as its
        /// pixels, shrunk to fit, under its old or new mark and sizes.</summary>
        private static Node Images(Models.ImageDiff diff)
        {
            var row = new Row { AlignItems = Align.Stretch, Gap = Spacing.Lg, Padding = Spacing.Sm };
            row.Grow = 1;
            row.MinHeight = 0;
            row.Add(Side(App.Text("Diff.Old"), diff.Old, diff.OldImageSize, diff.OldFileSize));
            row.Add(Side(App.Text("Diff.New"), diff.New, diff.NewImageSize, diff.NewFileSize));
            return row;

            static Node Side(string label, Avalonia.Media.Imaging.Bitmap bitmap, string size, long fileSize)
            {
                var column = new Column { AlignItems = Align.Center, Gap = Spacing.Sm };
                column.Grow = 1;
                column.MinWidth = 0;
                var info = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
                info.Add(new TextBlock(label) { TextStyle = TextStyle.Caption, FontWeight = FontWeight.Bold });
                info.Add(new TextBlock(size) { TextStyle = TextStyle.Caption });
                info.Add(new TextBlock(Bytes(fileSize)) { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
                column.Add(info);
                var area = new Column { AlignItems = Align.Center, JustifyContent = Justify.Center };
                area.Grow = 1;
                area.MinHeight = 0;
                area.AlignSelf = Align.Stretch;
                if (bitmap != null)
                    area.Add(RevisionFiles.Picture(bitmap));
                column.Add(area);
                return column;
            }
        }

        private static Node Sizes(long old, long now)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            foreach (var (label, size) in new[] { (App.Text("Diff.Old"), old), (App.Text("Diff.New"), now) })
            {
                var row = new Row { AlignItems = Align.Center, Gap = Spacing.Lg, JustifyContent = Justify.SpaceBetween };
                row.Add(new TextBlock(label) { TextStyle = TextStyle.Caption, FontWeight = FontWeight.Bold });
                row.Add(new TextBlock(Bytes(size)) { TextStyle = TextStyle.Title, TextColor = SemanticColor.SecondaryLabel });
                column.Add(row);
            }
            return column;
        }

        private static Node Commit(string label, Models.RevisionSubmodule revision)
        {
            var column = new Column { Gap = Spacing.Xs };
            column.Add(new TextBlock(label) { TextStyle = TextStyle.Caption, FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel });
            if (revision.Commit is { } commit)
            {
                var top = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
                top.Add(new Avatar(16, menu: false) { User = commit.Author }.View);
                top.Add(new TextBlock(commit.Author.Name));
                top.Add(new TextBlock(commit.SHA[..10]) { TextStyle = TextStyle.Monospace, TextColor = Color.FromRgb(255, 140, 0), IsSelectable = true });
                top.Add(new TextBlock(Models.DateTimeFormat.Format(commit.CommitterTime)) { TextColor = SemanticColor.SecondaryLabel });
                column.Add(top);
                column.Add(new TextBlock(revision.FullMessage?.Message ?? commit.Subject) { IsSelectable = true });
            }
            return column;
        }

        private static string Bytes(long bytes) =>
            bytes switch
            {
                < 1024 => $"{bytes} B",
                < 1024 * 1024 => $"{bytes / 1024.0:F2} KB",
                < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:F2} MB",
                _ => $"{bytes / 1024.0 / 1024 / 1024:F2} GB",
            };
    }
}
