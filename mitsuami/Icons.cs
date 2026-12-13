using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;

using Mitsuamia;

namespace SourceGit
{
    /// <summary>
    /// Upstream's own icons (<c>Resources/Icons.axaml</c>, embedded in the
    /// app): path data that mitsuami draws as each platform draws its
    /// symbolic icons. Upstream's paths fill their 16-point boxes (a
    /// <c>Path</c> stretched uniformly), so they're fitted to their bounds.
    /// </summary>
    /// <summary>One of the app's icons: its path data, and the part of its plane shown.</summary>
    public sealed record VectorIcon(string Data, Rect ViewBox);

    public static class Icons
    {
        /// <summary>An icon by upstream's key, with or without its
        /// <c>Icons.</c> prefix: <c>Icons.Get("Clone")</c>.</summary>
        public static VectorIcon Get(string key) => Get(key, ButtonIconSide);

        private static string Data(string key)
        {
            var name = key.StartsWith("Icons.", StringComparison.Ordinal) ? key : $"Icons.{key}";
            if (s_icons.TryGetValue(name, out var data))
                return data;
            throw new KeyNotFoundException($"mitsuami: no icon {name} in Icons.axaml");
        }

        /// <summary>
        /// An icon as upstream sizes it in a button: a <c>Path</c> of
        /// <paramref name="size"/> points in the button's 16-point icon,
        /// moved down <paramref name="down"/> points (half the top margin
        /// upstream gives it). Upstream balances its icons this way, so a
        /// view box padded around the path's bounds does the same. No more
        /// than the 16 points the button has: a larger one is cut off.
        /// </summary>
        public static VectorIcon Get(string key, float size, float down = 0)
        {
            size = Math.Min(size, ButtonIconSide);
            var data = Data(key);
            var bounds = PathData.Parse(data).Bounds;
            var side = Math.Max(bounds.Width, bounds.Height) * ButtonIconSide / size;
            var unit = side / ButtonIconSide;
            var x = bounds.X + bounds.Width / 2 - side / 2;
            var y = bounds.Y + bounds.Height / 2 - side / 2 - down * unit;
            return new VectorIcon(data, new Rect(x, y, side, side));
        }

        /// <summary>An icon on its own, in the platform's icon colour.</summary>
        public static SymbolIcon Symbol(VectorIcon icon)
        {
            var symbol = new SymbolIcon();
            symbol.SetVectorIcon(icon.Data, icon.ViewBox);
            return symbol;
        }

        /// <summary>An icon on its own, by upstream's key.</summary>
        public static SymbolIcon Symbol(string key) => Symbol(Get(key));

        public static void SetIcon(this Button button, VectorIcon icon) => button.SetVectorIcon(icon.Data, icon.ViewBox);

        public static void SetIcon(this ToggleButton button, VectorIcon icon) => button.SetVectorIcon(icon.Data, icon.ViewBox);

        public static void SetIcon(this MenuButton button, VectorIcon icon) => button.SetVectorIcon(icon.Data, icon.ViewBox);

        public static void SetIcon(this SplitButton button, VectorIcon icon) => button.SetVectorIcon(icon.Data, icon.ViewBox);

        public static void SetIcon(this SymbolIcon symbol, VectorIcon icon) => symbol.SetVectorIcon(icon.Data, icon.ViewBox);

        /// <summary>The side mitsuami gives a button's icon.</summary>
        private const float ButtonIconSide = 16;

        private static Dictionary<string, string> Load()
        {
            var icons = new Dictionary<string, string>(StringComparer.Ordinal);
            using var file = EmbeddedFiles.Open("Icons.axaml");
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            foreach (var element in XDocument.Load(file).Root!.Elements())
            {
                if (element.Name.LocalName == "StreamGeometry" && element.Attribute(x + "Key")?.Value is { } name)
                    icons[name] = element.Value.Trim();
            }
            return icons;
        }

        private static readonly Dictionary<string, string> s_icons = Load();
    }
}
