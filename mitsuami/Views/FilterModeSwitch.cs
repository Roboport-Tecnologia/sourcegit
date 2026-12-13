using System;
using System.Collections.Generic;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>FilterModeSwitchButton</c> at a branch's or tag's row's
    /// end: a borderless pull-down whose icon says whether the history shows
    /// only it (a filter), hides it (a closed eye) or neither (an eye), with
    /// upstream's menu to change that. Shown while the pointer is over the
    /// row or a filter is set, as upstream's.
    /// It's centred on a slot with no height, so showing it never makes
    /// the row taller: content-sized rows grew by the button's height over
    /// their text's when it came (2 points on WinUI), and padding only
    /// moved the jump. The row's <see cref="Metrics.HoverRowInset"/> leaves
    /// it room above and below; no platform clips it to the slot.
    /// </summary>
    public static class FilterModeSwitch
    {
        /// <param name="source">What has the mode (a branch tree's node, a
        /// tag's item), which upstream changes in place.</param>
        public static Node Create(Container row, System.ComponentModel.INotifyPropertyChanged source, Func<Models.FilterMode> mode,
            Action<Models.FilterMode> set)
        {
            var button = new MenuButton(App.Text("Repository.FilterCommits"))
            {
                IsIconOnly = true,
                Style = ButtonStyle.Borderless,
                ToolTip = App.Text("Repository.FilterCommits"),
                MenuBuilder = () => Menu(mode(), set),
            };
            button.Shrink = 0;
            var slot = new Row { AlignItems = Align.Center };
            slot.Height = 0;
            slot.Shrink = 0;
            slot.Add(button);
            var over = false;
            void Show()
            {
                var now = mode();
                button.SetIcon(Icons.Get(now switch
                {
                    Models.FilterMode.Included => "Filter",
                    Models.FilterMode.Excluded => "EyeClose",
                    _ => "Eye",
                }, 12));
                button.IsHidden = !(over || now != Models.FilterMode.None);
            }
            row.HoverChanged += o =>
            {
                over = o;
                Show();
            };
            if (source != null)
                Bind.OneWay(source, "FilterMode", mode, _ => Show(), owner: button);
            else
                Show();
            return slot;
        }

        private static IReadOnlyList<MenuEntry> Menu(Models.FilterMode current, Action<Models.FilterMode> set)
        {
            var menu = new List<MenuEntry>();
            if (current != Models.FilterMode.None)
            {
                menu.Add(new MenuItem(App.Text("Repository.FilterCommits.Default"), () => set(Models.FilterMode.None)));
                menu.Add(new MenuSeparator());
            }
            menu.Add(new MenuItem(App.Text("Repository.FilterCommits.Include"), () => set(Models.FilterMode.Included))
            { IsEnabled = current != Models.FilterMode.Included });
            menu.Add(new MenuItem(App.Text("Repository.FilterCommits.Exclude"), () => set(Models.FilterMode.Excluded))
            { IsEnabled = current != Models.FilterMode.Excluded });
            return menu;
        }
    }
}
