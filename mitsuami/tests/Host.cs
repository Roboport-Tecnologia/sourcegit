using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;

using Mitsuamia;

namespace SourceGit.Tests
{
    /// <summary>What the user does, done to the port's own nodes: the tests run in the app
    /// itself, on a private Broadway display (<c>codeview/test.sh</c>), so nothing opens on the
    /// desktop. Events are raised as the platform's would raise them.</summary>
    public static class Host
    {
        /// <summary>A button in <paramref name="window"/> by its label or accessible name,
        /// pressed.</summary>
        public static void Press(Window window, string name)
        {
            var node = Find(window, name) ?? throw new InvalidOperationException($"Nothing named '{name}'");
            switch (node)
            {
                case Button { IsEnabled: false } or ToggleButton { IsEnabled: false }:
                    throw new InvalidOperationException($"'{name}' can't be pressed");
                case ToggleButton toggle:
                    toggle.IsChecked = !toggle.IsChecked;
                    Raise(toggle, "_toggled", toggle.IsChecked);
                    Raise(toggle, "_clicked");
                    break;
                default:
                    Raise(node, "_clicked");
                    break;
            }
        }

        /// <summary>Clicks a window's close button, as the user would: its <c>Closing</c>
        /// handlers may keep it.</summary>
        public static void Close(Window window)
        {
            var args = new CancelEventArgs();
            Raise(window, nameof(Window.Closing), args);
            if (!args.Cancel)
                window.Close();
        }

        /// <summary>An ex command in an editor, as <c>:</c> runs it.</summary>
        public static void Command(Interop.Editor editor, string command) => editor.RunCommand(command);

        private static Node Find(Node node, string name)
        {
            var label = node switch
            {
                Button b => b.Label,
                ToggleButton t => t.Label,
                SplitButton s => s.Label,
                _ => null,
            };
            if (label == name || (node.AccessibleName.Length > 0 && node.AccessibleName == name))
                return node;
            foreach (var child in node.Children)
            {
                if (Find(child, name) is { } found)
                    return found;
            }
            return null;
        }

        /// <summary>Calls an event's handlers, as the node's dispatch does when the platform
        /// reports it: the generated classes keep them in a private field.</summary>
        private static void Raise(object node, string field, params object[] args)
        {
            for (var type = node.GetType(); type != null; type = type.BaseType)
            {
                var info = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (info != null)
                {
                    (info.GetValue(node) as Delegate)?.DynamicInvoke(args);
                    return;
                }
            }
            throw new InvalidOperationException($"{node.GetType().Name} has no {field}");
        }
    }

    public static class Check
    {
        /// <summary>Waits for <paramref name="ready"/>, the UI turning meanwhile.</summary>
        public static async Task Until(string what, Func<bool> ready, int seconds = 20)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (!ready())
            {
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException($"Timed out waiting for {what}");
                await Task.Delay(2);
            }
        }

        public static void That(bool holds, string what)
        {
            if (!holds)
                throw new InvalidOperationException(what);
        }

        public static void Equal<T>(T want, T got, string what = "value")
        {
            if (!Equals(want, got))
                throw new InvalidOperationException($"{what}: wanted '{want}', got '{got}'");
        }

        public static void Has(string text, string part)
        {
            if (!text.Contains(part, StringComparison.Ordinal))
                throw new InvalidOperationException($"No '{part}' in:\n{text}");
        }

        public static void HasNot(string text, string part)
        {
            if (text.Contains(part, StringComparison.Ordinal))
                throw new InvalidOperationException($"'{part}' shouldn't be in:\n{text}");
        }
    }
}
