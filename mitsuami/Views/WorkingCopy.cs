using System;
using System.Collections.Generic;
using System.IO;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's local changes page (<c>Views/WorkingCopy.axaml</c>): on the
    /// left, a field filtering the changes over the unstaged and the staged
    /// ones, each list under its toolbar; on the right, the selected file's
    /// diff (<see cref="DiffView"/>) over the commit message and the
    /// commit's options and buttons.
    /// </summary>
    public static class WorkingCopy
    {
        public static Node Create(ViewModels.WorkingCopy vm)
        {
            // Upstream's left column is a preference, 300 points until the
            // user drags it, and at least 300; the right at least 470. On
            // Windows the default opens 370 wide: WinUI's buttons are wider
            // than upstream's, and at 300 the lists' headers clipped theirs.
            // A width the user dragged to is kept.
            var layout = ViewModels.Preferences.Instance.Layout;
            var leftWidth = layout.WorkingCopyLeftWidth.Value;
            var split = new SplitView { Value = OperatingSystem.IsWindows() && leftWidth == 300 ? 370 : leftWidth };
            split.Grow = 1;
            split.NumberChanged += width => layout.WorkingCopyLeftWidth = new Avalonia.Controls.GridLength(width);
            var left = Left(vm);
            left.MinWidth = 300;
            split.Add(left);
            var right = Right(vm);
            right.MinWidth = 470;
            split.Add(right);

            // Upstream's commit keys: ⌘↵ commits, ⌘⇧↵ stages everything
            // first, ⌘⌥↵ pushes after.
            var page = new Column { AlignItems = Align.Stretch };
            page.Grow = 1;
            page.Add(split);
            page.OnKey(new Shortcut(Key.Enter, ShortcutModifierFlags.Primary), () => Commit(vm, false, false));
            page.OnKey(new Shortcut(Key.Enter, ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift), () => Commit(vm, true, false));
            page.OnKey(new Shortcut(Key.Enter, ShortcutModifierFlags.Primary | ShortcutModifierFlags.Alt), () => Commit(vm, false, true));
            // ⌘⇧S stages everything shown, ⌘⇧U unstages it, as upstream's
            // buttons' hot keys.
            page.OnKey(StageAllKey, () => _ = vm.StageChangesAsync(vm.VisibleUnstaged, null));
            page.OnKey(UnstageAllKey, () => _ = vm.UnstageChangesAsync(vm.VisibleStaged, null));
            return page;
        }

        private static void Commit(ViewModels.WorkingCopy vm, bool autoStage, bool autoPush)
        {
            if (!vm.IsCommitting && !string.IsNullOrWhiteSpace(vm.CommitMessage))
                _ = vm.CommitAsync(autoStage, autoPush);
        }

        private static Container Left(ViewModels.WorkingCopy vm)
        {
            var prefs = ViewModels.Preferences.Instance;
            var column = new Column { AlignItems = Align.Stretch };

            // Upstream's filter row: the field, discarding
            // everything, and the lists' view mode.
            var top = new Row { AlignItems = Align.Center, Gap = Spacing.Xs, Padding = Metrics.Bar };
            top.Shrink = 0;
            // Upstream's sidebar toggle, here only while the sidebar is
            // collapsed: the sidebar has it otherwise, in the same place.
            var layout = prefs.Layout;
            var sidebar = SidebarToggle();
            Bind.OneWay(layout, nameof(layout.IsSidebarCollapsedInLocalChanges), () => layout.IsSidebarCollapsedInLocalChanges,
                collapsed => sidebar.IsHidden = !collapsed, owner: sidebar);
            top.Add(sidebar);
            var filter = new SearchInput { Placeholder = App.Text("WorkingCopy.FilterChanges") };
            filter.Grow = 1;
            Bind.Search(filter, vm, nameof(vm.Filter), () => vm.Filter, v => vm.Filter = v, owner: top);
            top.Add(filter);
            var topActions = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            topActions.Add(IconButton("Undo", "WorkingCopy.DiscardAll", vm.DiscardAllChanges));
            topActions.Add(ChangeCollection.ModeButton());
            top.Add(topActions);
            column.Add(top);
            column.Add(new Separator());

            var unstaged = Changes(vm, true);
            var staged = Changes(vm, false);

            // Upstream's unstaged toolbar: the count, a spinner while
            // staging, then the assume-unchanged files, untracked files
            // shown or not, the merge tool for every conflict, staging the
            // selection and staging everything.
            var unstagedBar = Bar(vm, "WorkingCopy.Unstaged", nameof(vm.UnstagedCountInfo), () => vm.UnstagedCountInfo,
                nameof(vm.IsStaging), () => vm.IsStaging, out var unstagedActions);
            unstagedActions.Add(IconButton("File.Ignore", "WorkingCopy.Unstaged.ViewAssumeUnchanged", () => AssumeUnchanged.Show(vm.Repository)));
            var untracked = new ToggleButton(App.Text("WorkingCopy.IncludeUntracked"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("WorkingCopy.IncludeUntracked"),
            };
            Bind.OneWay(vm, nameof(vm.IncludeUntracked), () => vm.IncludeUntracked, on =>
            {
                untracked.IsChecked = on;
                untracked.SetIcon(Icons.Get(on ? "Eye" : "EyeClose", 14));
            }, owner: untracked);
            untracked.Toggled += on => vm.IncludeUntracked = on;
            unstagedActions.Add(untracked);
            var conflicts = IconButton("Conflict", "WorkingCopy.Conflicts.OpenExternalMergeToolAllConflicts",
                () => _ = vm.UseExternalMergeToolAsync(null));
            Bind.OneWay(vm, nameof(vm.HasUnsolvedConflicts), () => vm.HasUnsolvedConflicts, v => conflicts.IsHidden = !v, owner: conflicts);
            unstagedActions.Add(conflicts);
            unstagedActions.Add(IconButton("Down", "WorkingCopy.Unstaged.Stage", () => Stage(vm, unstaged)));
            unstagedActions.Add(IconButton("DoubleDown", "WorkingCopy.Unstaged.StageAll", () => _ = vm.StageChangesAsync(vm.VisibleUnstaged, null), StageAllKey));

            var stagedBar = Bar(vm, "WorkingCopy.Staged", nameof(vm.StagedCountInfo), () => vm.StagedCountInfo,
                nameof(vm.IsUnstaging), () => vm.IsUnstaging, out var stagedActions);
            stagedActions.Add(IconButton("Up", "WorkingCopy.Staged.Unstage", () => Unstage(vm, staged)));
            stagedActions.Add(IconButton("DoubleUp", "WorkingCopy.Staged.UnstageAll", () => _ = vm.UnstageChangesAsync(vm.VisibleStaged, null), UnstageAllKey));

            // The two lists share the height, as upstream's rows do, with
            // the platform's divider between them.
            var lists = new SplitView { Orientation = Orientation.Vertical };
            lists.Grow = 1;
            lists.Add(Pane(unstagedBar, unstaged.View));
            lists.Add(Pane(stagedBar, staged.View));
            column.Add(lists);
            // Halfway once the page has a size, as the history's split: the
            // divider is in points, and the page is built hidden.
            var gone = false;
            var halved = false;
            lists.Destroyed += () => gone = true;
            var repo = vm.Repository;
            Bind.OneWay(repo, nameof(repo.SelectedViewIndex), () => repo.SelectedViewIndex, i =>
            {
                if (i == 1 && !halved)
                    Halve();
            }, owner: lists);
            return column;

            async void Halve()
            {
                halved = true;
                for (var tries = 0; tries < 100; tries++)
                {
                    await System.Threading.Tasks.Task.Delay(50);
                    if (gone || lists.IsDestroyed)
                        return;
                    if (lists.Frame.Height is var height and > 0)
                    {
                        lists.Value = Math.Floor(height / 2);
                        return;
                    }
                }
                halved = false;
            }

            static Container Pane(Node bar, Node list)
            {
                var pane = new Column { AlignItems = Align.Stretch };
                pane.MinHeight = 100;
                pane.Add(bar);
                pane.Add(new Separator());
                list.Grow = 1;
                list.MinHeight = 0;
                pane.Add(list);
                return pane;
            }
        }

        /// <summary>Upstream's toolbar over a list: the changes
        /// icon, the list's name and count in bold, both in the secondary
        /// colour, and a spinner while it works; its buttons go in
        /// <paramref name="actions"/>, at the end.</summary>
        private static Row Bar(ViewModels.WorkingCopy vm, string title, string countProperty, Func<string> count,
            string busyProperty, Func<bool> busy, out Row actions)
        {
            var bar = new Row { AlignItems = Align.Center, Gap = Spacing.Xs, Padding = Metrics.Bar };
            bar.Shrink = 0;
            var changesIcon = Icons.Symbol("Changes");
            changesIcon.IconSize = 14;
            changesIcon.TextColor = SemanticColor.SecondaryLabel;
            bar.Add(changesIcon);
            // One line, cut off in a narrow column so the buttons keep
            // their room.
            var text = new TextBlock { FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel, MaxLines = 1 };
            Bind.OneWay(vm, countProperty, count, c => text.Text = $"{App.Text(title)} {c}", owner: bar);
            bar.Add(text);
            var spinner = new Spinner { IsRunning = true };
            Bind.OneWay(vm, busyProperty, busy, v => spinner.IsHidden = !v, owner: spinner);
            bar.Add(spinner);
            var space = new Column();
            space.Grow = 1;
            bar.Add(space);
            actions = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            bar.Add(actions);
            return bar;
        }

        /// <summary>One of the two lists, bound both ways to its changes and
        /// selection, with upstream's keys and menus.</summary>
        private static ChangeCollection Changes(ViewModels.WorkingCopy vm, bool unstaged)
        {
            var prefs = ViewModels.Preferences.Instance;
            var list = new ChangeCollection(unstaged);
            var owner = list.View;
            Bind.OneWay(prefs, nameof(prefs.ChangeViewMode), () => prefs.ChangeViewMode, m => list.Mode = m, owner: owner);
            Bind.OneWay(prefs, nameof(prefs.EnableCompactFoldersInChangesTree), () => prefs.EnableCompactFoldersInChangesTree,
                v => list.CompactFolders = v, owner: owner);
            if (unstaged)
            {
                Bind.OneWay(vm, nameof(vm.VisibleUnstaged), () => vm.VisibleUnstaged, c => list.Changes = c, owner: owner);
                Bind.OneWay(vm, nameof(vm.SelectedUnstaged), () => vm.SelectedUnstaged, s => list.Selection = s, owner: owner);
                list.SelectionChanged += s => vm.SelectedUnstaged = s;
                list.Activated += () => Stage(vm, list);
                list.Menu = s => ChangeMenus.Unstaged(vm, s, list.NextWithoutSelection);
            }
            else
            {
                Bind.OneWay(vm, nameof(vm.VisibleStaged), () => vm.VisibleStaged, c => list.Changes = c, owner: owner);
                Bind.OneWay(vm, nameof(vm.SelectedStaged), () => vm.SelectedStaged, s => list.Selection = s, owner: owner);
                list.SelectionChanged += s => vm.SelectedStaged = s;
                list.Activated += () => Unstage(vm, list);
                list.Menu = s => ChangeMenus.Staged(vm, s, list.NextWithoutSelection);
            }

            // Upstream's keys: Space (and Return, the list's activation)
            // stages or unstages; Delete and Backspace discard unstaged
            // changes; ⌘O opens a file; ⌘C and ⌘⇧C copy paths.
            ViewModels.ChangeSelection Selected() => unstaged ? vm.SelectedUnstaged : vm.SelectedStaged;
            owner.OnKey(new Shortcut(' '), () =>
            {
                if (unstaged)
                    Stage(vm, list);
                else
                    Unstage(vm, list);
            });
            if (unstaged)
            {
                void Discard()
                {
                    if (vm.SelectedUnstaged is { Count: > 0 } selection)
                        vm.Discard(selection.Changes, list.NextWithoutSelection());
                }
                owner.OnKey(new Shortcut(Key.Delete), Discard);
                owner.OnKey(new Shortcut(Key.Backspace), Discard);
            }
            owner.OnKey(new Shortcut('o', ShortcutModifierFlags.Primary), () => ChangeMenus.OpenWithDefaultEditor(vm.Repository, Selected()));
            owner.OnKey(new Shortcut('c', ShortcutModifierFlags.Primary), () => ChangeMenus.CopyPaths(vm.Repository, Selected(), false));
            owner.OnKey(new Shortcut('c', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift), () => ChangeMenus.CopyPaths(vm.Repository, Selected(), true));
            return list;
        }

        private static void Stage(ViewModels.WorkingCopy vm, ChangeCollection list)
        {
            if (vm.SelectedUnstaged is { Count: > 0 } selection)
                _ = vm.StageChangesAsync(selection.Changes, list.NextWithoutSelection());
        }

        private static void Unstage(ViewModels.WorkingCopy vm, ChangeCollection list)
        {
            if (vm.SelectedStaged is { Count: > 0 } selection)
                _ = vm.UnstageChangesAsync(selection.Changes, list.NextWithoutSelection());
        }

        private static Container Right(ViewModels.WorkingCopy vm)
        {
            var column = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs, Padding = new Edges(Spacing.Xs, Spacing.Sm, Spacing.None, Spacing.Xs) };
            column.Add(Detail(vm));
            column.Add(MessageBox(vm));
            column.Add(Options(vm));
            return column;
        }

        /// <summary>Upstream's detail: the picked file's diff
        /// (<see cref="DiffView"/>), or its conflict.</summary>
        private static Node Detail(ViewModels.WorkingCopy vm)
        {
            var detail = new Column { AlignItems = Align.Stretch };
            detail.Grow = 1;
            detail.MinHeight = 100;
            var diff = DiffView.Create(vm, nameof(vm.DetailContext), () => vm.DetailContext as ViewModels.DiffContext, vm.Repository);
            detail.Add(diff);
            Node conflict = null;
            Bind.OneWay(vm, nameof(vm.DetailContext), () => vm.DetailContext, context =>
            {
                conflict?.Destroy();
                conflict = null;
                if (context is ViewModels.Conflict c)
                {
                    conflict = Conflict.Create(vm.Repository, c);
                    detail.Add(conflict);
                }
                diff.IsHidden = conflict != null;
            }, owner: detail);
            return detail;
        }

        /// <summary>
        /// Upstream's commit message box, 128 points high: the code view's
        /// editor, then a 24-point footer with the message's helpers
        /// (templates and recent messages, the AI assistant, conventional
        /// commits) and the subject's length against the guide, with a
        /// warning past it. Upstream's guide line in the text and its
        /// suggestions aren't ported.
        /// </summary>
        private static Node MessageBox(ViewModels.WorkingCopy vm)
        {
            var repo = vm.Repository;
            var prefs = ViewModels.Preferences.Instance;
            var box = new Column { AlignItems = Align.Stretch, Gap = Spacing.Xs };
            box.Height = 128;
            box.Shrink = 0;

            var editor = new MessageEditor(vm.CommitMessage, App.Text("CommitMessageTextBox.Placeholder"));
            Bind.OneWay(vm, nameof(vm.CommitMessage), () => vm.CommitMessage, v => editor.Text = v, owner: editor.Node);
            editor.Changed += v => vm.CommitMessage = v;
            // The editor takes every key it's given, so the page's shortcuts come from its plugin.
            editor.Action += action =>
            {
                switch (action)
                {
                    case "commit": Commit(vm, false, false); break;
                    case "commit_stage": Commit(vm, true, false); break;
                    case "commit_push": Commit(vm, false, true); break;
                    case "stage_all": _ = vm.StageChangesAsync(vm.VisibleUnstaged, null); break;
                    case "unstage_all": _ = vm.UnstageChangesAsync(vm.VisibleStaged, null); break;
                }
            };
            box.Add(editor.Node);

            var footer = new Row { AlignItems = Align.Center, Gap = Spacing.Xs };
            footer.Shrink = 0;
            var tools = new Row { AlignItems = Align.Center, Gap = Metrics.ButtonGap };
            var helper = new MenuButton(App.Text("WorkingCopy.CommitMessageHelper"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("WorkingCopy.CommitMessageHelper"),
            };
            helper.SetIcon(Icons.Get("Menu", 12));
            tools.Add(helper);
            // Upstream builds it as it opens; a menu button's menu is set
            // ahead, so it's built again whenever what's in it can change:
            // after a commit, and as the page shows.
            async void BuildHelper() => helper.Menu = await HelperMenu(vm, BuildHelper);
            BuildHelper();
            Bind.OneWay(vm, nameof(vm.IsCommitting), () => vm.IsCommitting, committing =>
            {
                if (!committing)
                    BuildHelper();
            }, owner: helper);
            Bind.OneWay(repo, nameof(repo.SelectedViewIndex), () => repo.SelectedViewIndex, i =>
            {
                if (i == 1)
                    BuildHelper();
            }, owner: helper);

            tools.Add(IconButton("AIAssist", "AIAssistant.Tip", () =>
            {
                if (vm.Staged == null || vm.Staged.Count == 0)
                    repo.SendNotification("No files added to commit!", true);
                else if (repo.GetPreferredOpenAIServices().Count == 0)
                    repo.SendNotification("Bad configuration for OpenAI", true);
                else
                    AIAssistant.Ask(repo, vm.Staged);
            }));
            tools.Add(IconButton("CommitMessageGenerator", "ConventionalCommit",
                () => ConventionalCommit.Show(repo, text => vm.CommitMessage = text)));
            // Upstream's issue links: what the repository's issue trackers find in
            // the message, each to open or copy. A menu button's menu is set ahead,
            // so it follows the message.
            var issues = new MenuButton(App.Text("WorkingCopy.IssueLinks"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("WorkingCopy.IssueLinks"),
            };
            issues.SetIcon(Icons.Get("Issue", 13));
            Bind.OneWay(vm, nameof(vm.CommitMessage), () => vm.CommitMessage,
                message => issues.Menu = IssueLinksMenu(repo, message), owner: issues);
            tools.Add(issues);
            footer.Add(tools);

            var space = new Column();
            space.Grow = 1;
            footer.Add(space);
            footer.Add(new TextBlock(App.Text("CommitMessageTextBox.SubjectCount")) { TextStyle = TextStyle.Caption, TextColor = SemanticColor.SecondaryLabel });
            var count = new TextBlock { TextStyle = TextStyle.Caption };
            footer.Add(count);
            var warning = Icons.Symbol("Error");
            warning.IconSize = 10;
            warning.TextColor = SemanticColor.Warning;
            footer.Add(warning);
            void ShowCount()
            {
                var length = SubjectLength(vm.CommitMessage);
                var guide = prefs.SubjectGuideLength;
                count.Text = $"{length}/{guide}";
                count.TextColor = length > guide ? SemanticColor.Warning : SemanticColor.Label;
                warning.IsHidden = length <= guide;
            }
            Bind.OneWay(vm, nameof(vm.CommitMessage), () => vm.CommitMessage, _ => ShowCount(), owner: footer);
            Bind.OneWay(prefs, nameof(prefs.SubjectGuideLength), () => prefs.SubjectGuideLength, _ => ShowCount(), owner: footer);
            box.Add(footer);
            return box;
        }

        /// <summary>Upstream's <c>sidebar_expander</c>: hides or shows the
        /// repository's sidebar while the local changes show.</summary>
        internal static Button SidebarToggle()
        {
            var layout = ViewModels.Preferences.Instance.Layout;
            var button = new Button(App.Text("WorkingCopy.CollapseSidebar")) { IsIconOnly = true, Style = ButtonStyle.Borderless };
            Bind.OneWay(layout, nameof(layout.IsSidebarCollapsedInLocalChanges), () => layout.IsSidebarCollapsedInLocalChanges, collapsed =>
            {
                button.SetIcon(Icons.Get(collapsed ? "Sidebar.Collapsed" : "Sidebar.Expanded", 15));
                button.ToolTip = App.Text(collapsed ? "WorkingCopy.ExpandSidebar" : "WorkingCopy.CollapseSidebar");
            }, owner: button);
            button.Clicked += () => layout.IsSidebarCollapsedInLocalChanges = !layout.IsSidebarCollapsedInLocalChanges;
            return button;
        }

        /// <summary>Upstream's <c>OnOpenIssueLinks</c>: each link the issue
        /// trackers find in <paramref name="message"/>, once, in the order
        /// they come, as what matched and where it goes, to open or copy; or a
        /// line saying there are none.</summary>
        private static IReadOnlyList<MenuEntry> IssueLinksMenu(ViewModels.Repository repo, string message)
        {
            message ??= string.Empty;
            var elems = new List<Models.InlineElement>();
            foreach (var tracker in repo.IssueTrackers)
            {
                var collector = new Models.InlineElementCollector();
                tracker.Matches(collector, message);
                for (var i = 0; i < collector.Count; i++)
                    elems.Add(collector[i]);
            }
            elems.Sort((l, r) => l.Start.CompareTo(r.Start));

            var menu = new List<MenuEntry>();
            var seen = new HashSet<string>();
            foreach (var elem in elems)
            {
                if (elem.Type != Models.InlineElementType.Link || !seen.Add(elem.Link))
                    continue;
                var link = elem.Link;
                menu.Add(new Submenu($"{message.Substring(elem.Start, elem.Length)}  →  {link}",
                [
                    new MenuItem(App.Text("IssueLinkCM.OpenInBrowser"), () => Native.OS.OpenBrowser(link)),
                    new MenuItem(App.Text("IssueLinkCM.CopyLink"), () => Clipboard.SetText(link)),
                ]));
            }
            if (menu.Count == 0)
                menu.Add(new MenuItem(App.Text("WorkingCopy.NoIssueLinksFound"), () => { }) { IsEnabled = false });
            return menu;
        }

        /// <summary>Upstream's <c>CommitMessageTextBox</c>'s subject length:
        /// the first paragraph's lines, trimmed at their ends, joined by a
        /// space each.</summary>
        private static int SubjectLength(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            var length = 0;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd();
                if (string.IsNullOrWhiteSpace(line))
                {
                    if (length > 0)
                        break;
                    continue;
                }
                length = length > 0 ? length + line.Length + 1 : line.Length;
            }
            return length;
        }

        /// <summary>Upstream's message helper: the repository's commit
        /// templates and git's <c>commit.template</c>, then the recent
        /// messages, one line each, and clearing them.</summary>
        private static async System.Threading.Tasks.Task<IReadOnlyList<MenuEntry>> HelperMenu(ViewModels.WorkingCopy vm, Action rebuild)
        {
            var repo = vm.Repository;
            var menu = new List<MenuEntry>();
            var gitTemplate = await new Commands.Config(repo.FullPath).GetAsync("commit.template");
            var templates = repo.Settings.CommitTemplates;
            if (templates.Count == 0 && string.IsNullOrEmpty(gitTemplate))
            {
                menu.Add(new MenuItem(App.Text("WorkingCopy.NoCommitTemplates"), () => { }) { IsEnabled = false });
            }
            else
            {
                foreach (var template in templates)
                    menu.Add(new MenuItem(App.Text("WorkingCopy.UseCommitTemplate", template.Name), () => vm.ApplyCommitMessageTemplate(template)));
                if (!string.IsNullOrEmpty(gitTemplate))
                {
                    if (!Path.IsPathRooted(gitTemplate))
                        gitTemplate = Native.OS.GetAbsPath(repo.FullPath, gitTemplate);
                    var friendlyName = gitTemplate;
                    if (!OperatingSystem.IsWindows())
                    {
                        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        var prefixLen = home.EndsWith('/') ? home.Length - 1 : home.Length;
                        if (gitTemplate.StartsWith(home, StringComparison.Ordinal))
                            friendlyName = $"~{gitTemplate.AsSpan(prefixLen)}";
                    }
                    var file = gitTemplate;
                    menu.Add(new MenuItem(App.Text("WorkingCopy.UseCommitTemplate", friendlyName), () =>
                    {
                        if (File.Exists(file))
                            vm.CommitMessage = File.ReadAllText(file);
                    }));
                }
            }
            menu.Add(new MenuSeparator());

            var recent = repo.UIStates.RecentCommitMessages;
            if (recent.Count == 0)
            {
                menu.Add(new MenuItem(App.Text("WorkingCopy.NoCommitHistories"), () => { }) { IsEnabled = false });
            }
            else
            {
                foreach (var item in recent)
                {
                    var text = item.Trim();
                    menu.Add(new MenuItem(text.ReplaceLineEndings(" "), () => vm.CommitMessage = text));
                }
                menu.Add(new MenuSeparator());
                menu.Add(new MenuItem(App.Text("WorkingCopy.ClearCommitHistories"), async () =>
                {
                    await vm.ClearCommitMessageHistoryAsync();
                    rebuild();
                }));
            }
            return menu;
        }

        /// <summary>
        /// Upstream's options row: sign-off, no verify,
        /// amend (and resetting the author while amending), a spinner while
        /// committing, then Continue while an operation's in progress, else
        /// Commit, and Commit &amp; Push when there are remotes and it isn't
        /// an amend. Continue and Commit are upstream's primary buttons:
        /// prominent, not the window's default (Return in a field mustn't
        /// commit).
        /// </summary>
        private static Node Options(ViewModels.WorkingCopy vm)
        {
            var row = new Row { AlignItems = Align.Center, Gap = Spacing.Md, Padding = new Edges(Spacing.Xs, Spacing.None) };
            row.Shrink = 0;
            // The checks wrap onto more lines in a narrow pane, before the
            // buttons run out of it: XAML's check boxes are at least 120
            // wide, and three of them and the buttons passed the pane at a
            // 1280-wide window.
            var checks = new Row { AlignItems = Align.Center, Gap = Spacing.Md, Wrap = true };
            checks.Shrink = 1;
            checks.Add(Check(vm, nameof(vm.EnableSignOff), "WorkingCopy.SignOff", "--signoff", () => vm.EnableSignOff, v => vm.EnableSignOff = v));
            checks.Add(Check(vm, nameof(vm.NoVerifyOnCommit), "WorkingCopy.NoVerify", "--no-verify", () => vm.NoVerifyOnCommit, v => vm.NoVerifyOnCommit = v));
            checks.Add(Check(vm, nameof(vm.UseAmend), "WorkingCopy.Amend", "--amend", () => vm.UseAmend, v => vm.UseAmend = v));
            var resetAuthor = Check(vm, nameof(vm.ResetAuthor), "WorkingCopy.ResetAuthor", "--reset-author", () => vm.ResetAuthor, v => vm.ResetAuthor = v);
            Bind.OneWay(vm, nameof(vm.UseAmend), () => vm.UseAmend, v => resetAuthor.IsHidden = !v, owner: resetAuthor);
            checks.Add(resetAuthor);
            row.Add(checks);

            var space = new Column();
            space.Grow = 1;
            row.Add(space);
            var spinner = new Spinner { IsRunning = true };
            Bind.OneWay(vm, nameof(vm.IsCommitting), () => vm.IsCommitting, v => spinner.IsHidden = !v, owner: spinner);
            spinner.AlignSelf = Align.End;
            row.Add(spinner);

            var buttons = new Row { AlignItems = Align.Center, Gap = Spacing.Sm };
            // Upstream's split button: its menu commits the message as the
            // operation stopped to let it edit.
            var proceed = new SplitButton(Popups.ButtonText("Repository.Continue")) { Style = ButtonStyle.Prominent };
            proceed.Clicked += () => _ = vm.ContinueMergeAsync();
            bool? canCommitToEdit = null;
            buttons.Add(proceed);
            var primary = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
            var commit = new Button(Popups.ButtonText("WorkingCopy.Commit"))
            {
                Style = ButtonStyle.Prominent,
                ToolTip = $"{primary}↵ {App.Text("WorkingCopy.CommitTip")}\n{primary}⇧↵ {App.Text("WorkingCopy.CommitWithAutoStage")}",
            };
            commit.Clicked += () => Commit(vm, false, false);
            buttons.Add(commit);
            var commitAndPush = new Button(Popups.ButtonText("WorkingCopy.CommitAndPush")) { ToolTip = $"{primary}⌥↵" };
            commitAndPush.Clicked += () => Commit(vm, false, true);
            buttons.Add(commitAndPush);
            // At the bottom, in the window's corner, when the checks wrap,
            // with the spinner beside them.
            buttons.AlignSelf = Align.End;
            row.Add(buttons);

            void Show()
            {
                var inProgress = vm.InProgressContext != null;
                var canCommit = !vm.IsCommitting && !string.IsNullOrWhiteSpace(vm.CommitMessage);
                proceed.IsHidden = !inProgress;
                proceed.IsEnabled = !vm.IsCommitting && !vm.HasUnsolvedConflicts;
                if (canCommitToEdit != canCommit)
                {
                    canCommitToEdit = canCommit;
                    proceed.Menu = [new MenuItem(App.Text("WorkingCopy.CommitToEdit"), () => Commit(vm, false, false)) { IsEnabled = canCommit }];
                }
                commit.IsHidden = inProgress;
                commit.IsEnabled = canCommit;
                commitAndPush.IsHidden = !(vm.HasRemotes && !vm.UseAmend && !inProgress);
                commitAndPush.IsEnabled = canCommit;
            }
            foreach (var property in new[] { nameof(vm.InProgressContext), nameof(vm.IsCommitting), nameof(vm.CommitMessage),
                nameof(vm.HasUnsolvedConflicts), nameof(vm.HasRemotes), nameof(vm.UseAmend) })
                Bind.OneWay(vm, property, () => 0, _ => Show(), owner: buttons);
            return row;
        }

        private static CheckBox Check(ViewModels.WorkingCopy vm, string property, string label, string tip, Func<bool> get, Action<bool> set)
        {
            var box = new CheckBox(App.Text(label)) { ToolTip = tip };
            box.Bind(CheckBox.IsCheckedProperty, vm, get, set, property);
            return box;
        }

        /// <summary>A toolbar's button: upstream's icon, 14 points, its
        /// tooltip the text; disabled when there's no command yet.</summary>
        private static readonly Shortcut StageAllKey = new('s', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift);
        private static readonly Shortcut UnstageAllKey = new('u', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift);

        // A key, if given, follows the name in the tip, as upstream's.
        private static Button IconButton(string icon, string text, Action command, Shortcut? key = null)
        {
            var button = new Button(App.Text(text))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = key is { } k ? $"{App.Text(text)}  {Hotkeys.Format(k)}" : App.Text(text),
                IsEnabled = command != null,
            };
            button.SetIcon(Icons.Get(icon, 14));
            if (command != null)
                button.Clicked += command;
            return button;
        }
    }
}
