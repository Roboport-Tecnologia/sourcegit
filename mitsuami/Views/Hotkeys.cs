using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's keyboard shortcuts reference (<c>Views/Hotkeys.axaml</c>),
    /// a window of its own: the app menus' shortcuts, each menu a section,
    /// then the local changes' own keys, written as the platform writes them
    /// (⌘⇧↑ on macOS, Ctrl+Shift+Up elsewhere). Only keys that work are
    /// listed: upstream's zoom isn't ported.
    /// </summary>
    public static class Hotkeys
    {
        private static Window s_shown;

        /// <summary>The window, if it's open: for captures.</summary>
        public static Window Shown => s_shown;

        public static void Show()
        {
            if (s_shown != null)
                return;
            var window = s_shown = new Window(App.Text("Hotkeys"), new Size(520, 600));
            window.Closed += () => s_shown = null;
            var scroll = new ScrollView();
            scroll.Grow = 1;
            scroll.MinHeight = 0;
            var column = scroll.Content;
            column.Padding = Metrics.Panel;
            column.Gap = Spacing.Sm;
            column.AlignItems = Align.Stretch;

            var sections = AppMenu.Sections()
                .Select(s => (s.Title == "SourceGit" ? Popups.ButtonText("Hotkeys.Global") : s.Title,
                    s.Commands.Where(c => c?.Key != null).Select(c => (c.Description ?? c.Title, c.Key.Value)).ToList()))
                .ToList();
            sections.Add((App.Text("WorkingCopy"),
            [
                (App.Text("Hotkeys.Repo.Commit"), new Shortcut(Key.Enter, ShortcutModifierFlags.Primary)),
                (App.Text("Hotkeys.Repo.CommitWithAutoStage"), new Shortcut(Key.Enter, ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift)),
                (App.Text("Hotkeys.Repo.CommitAndPush"), new Shortcut(Key.Enter, ShortcutModifierFlags.Primary | ShortcutModifierFlags.Alt)),
            ]));
            var first = true;
            foreach (var (title, keys) in sections)
            {
                if (keys.Count == 0)
                    continue;
                var heading = new TextBlock(title) { FontWeight = FontWeight.Bold, TextColor = SemanticColor.SecondaryLabel };
                if (!first)
                    heading.Margin = new Edges(Spacing.Lg, Spacing.None, Spacing.None, Spacing.None);
                first = false;
                column.Add(heading);
                foreach (var (name, key) in keys)
                {
                    var row = new Row { Gap = Spacing.Md, AlignItems = Align.Center };
                    var keyText = new TextBlock(Format(key)) { FontWeight = FontWeight.Semibold };
                    keyText.Width = 150;
                    keyText.Shrink = 0;
                    row.Add(keyText);
                    var text = new TextBlock(name) { MaxLines = 1 };
                    text.Shrink = 1;
                    text.MinWidth = 0;
                    row.Add(text);
                    column.Add(row);
                }
            }
            // Held to the window's height (a flex item is at least as tall
            // as its content otherwise), so the list scrolls.
            var page = new Column { AlignItems = Align.Stretch };
            page.Grow = 1;
            page.MinHeight = 0;
            page.Add(scroll);
            window.Content = page;
        }

        /// <summary>A shortcut as the platform writes it: macOS's symbols in
        /// its order (⌥⇧⌘), else "Ctrl+Alt+Shift+" and the key.</summary>
        public static string Format(Shortcut key)
        {
            var mac = OperatingSystem.IsMacOS();
            var name = key.Key switch
            {
                Key.Character => key.Character == ',' ? "," : char.ToUpperInvariant(key.Character).ToString(),
                Key.Enter => mac ? "↩" : "Enter",
                Key.Tab => mac ? "⇥" : "Tab",
                Key.Up => mac ? "↑" : "Up",
                Key.Down => mac ? "↓" : "Down",
                Key.Left => mac ? "←" : "Left",
                Key.Right => mac ? "→" : "Right",
                Key.Function => $"F{(int)key.Character}",
                var other => other.ToString(),
            };
            var primary = key.Modifiers.HasFlag(ShortcutModifierFlags.Primary);
            var alt = key.Modifiers.HasFlag(ShortcutModifierFlags.Alt);
            var shift = key.Modifiers.HasFlag(ShortcutModifierFlags.Shift);
            if (mac)
            {
                var symbols = new StringBuilder();
                if (alt) symbols.Append('⌥');
                if (shift) symbols.Append('⇧');
                if (primary) symbols.Append('⌘');
                return symbols + name;
            }
            var parts = new List<string>();
            if (primary) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(name);
            return string.Join('+', parts);
        }
    }
}
