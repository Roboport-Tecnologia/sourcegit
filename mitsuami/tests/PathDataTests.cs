using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Xml.Linq;

using Mitsuamia;

namespace SourceGit.Tests
{
    /// <summary><c>PathData</c>, which reads the path data upstream's icons and the port's
    /// drawings are written in: mitsuami's canvas and icons take only moves, lines and cubic
    /// curves, and the icons' view boxes come from these bounds.</summary>
    public static class PathDataTests
    {
        public static IEnumerable<(string, Func<Task>)> All() =>
        [
            ("path data: lines bound what they reach", Lines),
            ("path data: relative pairs follow the last point, and a move's extra pairs are lines", Relative),
            ("path data: a circle of two arcs bounds its circle", Circle),
            ("path data: an arc's flags may touch what follows", PackedFlags),
            ("path data: a curve's bulge is in its bounds", Bulge),
            ("path data: every icon upstream has parses", EveryIcon),
        ];

        private static void Near(Rect want, Rect got, string what)
        {
            if (Math.Abs(want.X - got.X) > 0.01 || Math.Abs(want.Y - got.Y) > 0.01
                || Math.Abs(want.Width - got.Width) > 0.01 || Math.Abs(want.Height - got.Height) > 0.01)
                throw new InvalidOperationException($"{what}: wanted {want}, got {got}");
        }

        private static Task Lines()
        {
            Near(new Rect(0, 0, 10, 5), PathData.Parse("M0 0L10 0L10 5Z").Bounds, "a triangle");
            Near(new Rect(2, 3, 4, 5), PathData.Parse("M2,3H6V8").Bounds, "H and V");
            return Task.CompletedTask;
        }

        private static Task Relative()
        {
            Near(new Rect(1, 1, 2, 2), PathData.Parse("m1 1 2 0 0 2z").Bounds, "m with pairs after it");
            Near(new Rect(-1, -2, 1, 2), PathData.Parse("M0 0h-1v-2").Bounds, "h and v");
            return Task.CompletedTask;
        }

        private static Task Circle()
        {
            Near(new Rect(0, 0, 10, 10), PathData.Parse("M0 5A5 5 0 1 0 10 5A5 5 0 1 0 0 5Z").Bounds, "a circle");
            return Task.CompletedTask;
        }

        private static Task PackedFlags()
        {
            Near(new Rect(0, 0, 10, 5), PathData.Parse("M0 5a5 5 0 0110 0").Bounds, "a half circle up");
            return Task.CompletedTask;
        }

        private static Task Bulge()
        {
            // Its control points are at y=10; the curve reaches three quarters of that.
            Near(new Rect(0, 0, 10, 7.5f), PathData.Parse("M0 0C0 10 10 10 10 0").Bounds, "a cubic");
            Near(new Rect(0, 0, 10, 5), PathData.Parse("M0 0Q5 10 10 0").Bounds, "a quadratic");
            return Task.CompletedTask;
        }

        private static Task EveryIcon()
        {
            using var file = EmbeddedFiles.Open("Icons.axaml");
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var count = 0;
            foreach (var element in XDocument.Load(file).Root!.Elements())
            {
                if (element.Name.LocalName != "StreamGeometry" || element.Attribute(x + "Key")?.Value is not { } name)
                    continue;
                var bounds = Icons.Get(name).ViewBox;
                Check.That(bounds.Width > 0 && bounds.Height > 0, $"{name} has a view box");
                count++;
            }
            Check.That(count > 100, $"the icons were read ({count})");
            return Task.CompletedTask;
        }
    }
}
