using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

using Mitsuamia;

namespace SourceGit
{
    /// <summary>
    /// A key's action on a node that takes keys (<c>Keys</c> and <c>KeyPressed</c>, which
    /// containers, fields and lists have): <c>row.OnKey("Primary+F", Find)</c>. Another
    /// action for the same key replaces the first.
    /// </summary>
    public static class KeyBindings
    {
        private sealed class Actions
        {
            public readonly Dictionary<Shortcut, Action> ByKey = [];
        }

        private static readonly ConditionalWeakTable<Node, Actions> s_actions = [];

        public static void OnKey(this Container node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this Group node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this TextInput node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this SearchInput node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this ListView node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this TableView node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        public static void OnKey(this TreeView node, Shortcut key, Action action) =>
            Add(node, key, action, keys => node.Keys = keys, handler => node.KeyPressed += handler);

        private static void Add(Node node, Shortcut key, Action action, Action<IReadOnlyList<Shortcut>> setKeys, Action<Action<Shortcut>> listen)
        {
            if (!s_actions.TryGetValue(node, out var actions))
            {
                actions = new Actions();
                s_actions.Add(node, actions);
                listen(pressed =>
                {
                    if (actions.ByKey.TryGetValue(pressed, out var run))
                        run();
                });
            }
            actions.ByKey[key] = action;
            setKeys(actions.ByKey.Keys.ToList());
        }
    }
}
