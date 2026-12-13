using System;
using System.Threading.Tasks;

using Mitsuamia;
using Mitsuamia.Interop;

using static SourceGit.Tests.Interop.MimiRopTesting;

namespace SourceGit.Tests
{
    /// <summary>What the user does, through mitsuami's testing extension
    /// (<c>MIMI_ROP_testing</c>, bindings in <c>Interop/</c>): a control found by the name
    /// assistive technology reads and pressed through the platform's accessibility, and a
    /// window's close asked as its close button asks it. The tests run in the app itself,
    /// on a private Broadway display (<c>codeview/test.sh</c>).</summary>
    public static unsafe class Host
    {
        /// <summary>A control in <paramref name="window"/> by its accessible name, pressed.</summary>
        public static void Press(Window window, string name)
        {
            MimiNode node;
            fixed (byte* label = Utf8.Bytes(name))
                MitsuamiException.ThrowIfFailed(mimiFindNodeByA11yLabelROP(window.Handle, label, &node), nameof(mimiFindNodeByA11yLabelROP));
            if (node.IsNull)
                throw new InvalidOperationException($"Nothing named '{name}'");
            var result = mimiPerformA11yActionROP(node, Interop.MimiA11yActionROP.MIMI_A11Y_ACTION_ACTIVATE_ROP, 0, null);
            if (result < 0)
                throw new InvalidOperationException($"'{name}' can't be pressed ({result})");
        }

        /// <summary>Clicks a window's close button, as the user would: its <c>Closing</c>
        /// handlers may keep it.</summary>
        public static void Close(Window window) =>
            MitsuamiException.ThrowIfFailed(mimiRequestWindowCloseROP(window.Handle), nameof(mimiRequestWindowCloseROP));

        /// <summary>An ex command in an editor, as <c>:</c> runs it.</summary>
        public static void Command(SourceGit.Interop.Editor editor, string command) => editor.RunCommand(command);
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
