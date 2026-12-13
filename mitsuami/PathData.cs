using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;

using Mitsuamia;

namespace SourceGit
{
    /// <summary>
    /// SVG path data (<c>M0 0L10 10Z</c>), as upstream's icons and the port's drawings
    /// write their shapes: parsed once into absolute moves, lines and cubic curves,
    /// which mitsuami's canvas and its icons take. Arcs and quadratic curves become
    /// cubic ones.
    /// </summary>
    public sealed class PathData
    {
        private enum Verb { Move, Line, Cubic, Close }

        private readonly record struct Segment(Verb Verb, Point A, Point B, Point C);

        private readonly List<Segment> _segments = [];

        /// <summary>The smallest rectangle around the shape, its curves' bulges included.</summary>
        public Rect Bounds { get; }

        private PathData(string data)
        {
            new Parser(data, _segments).Run();
            Bounds = Measure(_segments);
        }

        /// <summary>The parsed path, kept: the same data is drawn every frame.</summary>
        public static PathData Parse(string data) => s_cache.GetOrAdd(data, d => new PathData(d));

        private static readonly ConcurrentDictionary<string, PathData> s_cache = new(StringComparer.Ordinal);

        /// <summary>Its shape for a canvas, each point scaled by <paramref name="scale"/>
        /// then moved by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
        public VectorPath ToPath(float scale = 1, float dx = 0, float dy = 0)
        {
            var path = new VectorPath();
            Point P(Point p) => new(p.X * scale + dx, p.Y * scale + dy);
            foreach (var s in _segments)
            {
                switch (s.Verb)
                {
                    case Verb.Move:
                        var m = P(s.A);
                        path.MoveTo(m.X, m.Y);
                        break;
                    case Verb.Line:
                        var l = P(s.A);
                        path.LineTo(l.X, l.Y);
                        break;
                    case Verb.Cubic:
                        path.CubicTo(P(s.A), P(s.B), P(s.C));
                        break;
                    case Verb.Close:
                        path.Close();
                        break;
                }
            }
            return path;
        }

        private static Rect Measure(List<Segment> segments)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            void Add(float x, float y)
            {
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
            var current = new Point(0, 0);
            foreach (var s in segments)
            {
                switch (s.Verb)
                {
                    case Verb.Move:
                    case Verb.Line:
                        Add(s.A.X, s.A.Y);
                        current = s.A;
                        break;
                    case Verb.Cubic:
                        Add(s.C.X, s.C.Y);
                        foreach (var t in Extrema(current.X, s.A.X, s.B.X, s.C.X))
                            Add(Cubic(current.X, s.A.X, s.B.X, s.C.X, t), Cubic(current.Y, s.A.Y, s.B.Y, s.C.Y, t));
                        foreach (var t in Extrema(current.Y, s.A.Y, s.B.Y, s.C.Y))
                            Add(Cubic(current.X, s.A.X, s.B.X, s.C.X, t), Cubic(current.Y, s.A.Y, s.B.Y, s.C.Y, t));
                        current = s.C;
                        break;
                }
            }
            return minX > maxX ? default : new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        private static float Cubic(float p0, float p1, float p2, float p3, float t)
        {
            var u = 1 - t;
            return u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
        }

        /// <summary>Where a cubic's derivative is zero, inside the curve.</summary>
        private static IEnumerable<float> Extrema(float p0, float p1, float p2, float p3)
        {
            // B'(t) / 3 = a t² + b t + c
            var a = -p0 + 3 * p1 - 3 * p2 + p3;
            var b = 2 * (p0 - 2 * p1 + p2);
            var c = p1 - p0;
            if (Math.Abs(a) < 1e-6f)
            {
                if (Math.Abs(b) > 1e-6f && -c / b is var t and > 0 and < 1)
                    yield return t;
                yield break;
            }
            var d = b * b - 4 * a * c;
            if (d < 0)
                yield break;
            var root = MathF.Sqrt(d);
            foreach (var t in new[] { (-b + root) / (2 * a), (-b - root) / (2 * a) })
            {
                if (t > 0 && t < 1)
                    yield return t;
            }
        }

        private sealed class Parser(string data, List<Segment> output)
        {
            private int _at;
            private Point _current;
            private Point _start;
            private Point? _lastCubic;
            private Point? _lastQuad;

            public void Run()
            {
                var command = '\0';
                while (true)
                {
                    SkipSeparators();
                    if (_at >= data.Length)
                        return;
                    if (char.IsLetter(data[_at]))
                        command = data[_at++];
                    else if (command == '\0')
                        throw new FormatException($"Path data starts without a command: {data}");
                    Step(command);
                    // After a move, its other pairs are lines.
                    if (command == 'M')
                        command = 'L';
                    else if (command == 'm')
                        command = 'l';
                }
            }

            private void Step(char command)
            {
                var relative = char.IsLower(command);
                var origin = relative ? _current : new Point(0, 0);
                Point Pair() => new(origin.X + Number(), origin.Y + Number());
                switch (char.ToUpperInvariant(command))
                {
                    case 'M':
                        _current = _start = Pair();
                        Emit(Verb.Move, _current);
                        break;
                    case 'L':
                        _current = Pair();
                        Emit(Verb.Line, _current);
                        break;
                    case 'H':
                        _current = new Point(origin.X + Number(), _current.Y);
                        Emit(Verb.Line, _current);
                        break;
                    case 'V':
                        _current = new Point(_current.X, (relative ? _current.Y : 0) + Number());
                        Emit(Verb.Line, _current);
                        break;
                    case 'C':
                    {
                        var c1 = Pair();
                        var c2 = Pair();
                        var end = Pair();
                        CubicTo(c1, c2, end);
                        break;
                    }
                    case 'S':
                    {
                        var c1 = _lastCubic is { } last ? Mirror(last) : _current;
                        var c2 = Pair();
                        var end = Pair();
                        CubicTo(c1, c2, end);
                        break;
                    }
                    case 'Q':
                    {
                        var control = Pair();
                        var end = Pair();
                        QuadTo(control, end);
                        break;
                    }
                    case 'T':
                    {
                        var control = _lastQuad is { } last ? Mirror(last) : _current;
                        QuadTo(control, Pair());
                        break;
                    }
                    case 'A':
                    {
                        var rx = Number();
                        var ry = Number();
                        var rotation = Number();
                        var large = Flag();
                        var sweep = Flag();
                        ArcTo(rx, ry, rotation, large, sweep, Pair());
                        break;
                    }
                    case 'Z':
                        output.Add(new Segment(Verb.Close, default, default, default));
                        _current = _start;
                        _lastCubic = _lastQuad = null;
                        break;
                    default:
                        throw new FormatException($"Path data has an unknown command '{command}': {data}");
                }
            }

            private Point Mirror(Point p) => new(2 * _current.X - p.X, 2 * _current.Y - p.Y);

            private void Emit(Verb verb, Point p)
            {
                output.Add(new Segment(verb, p, default, default));
                _lastCubic = _lastQuad = null;
            }

            private void CubicTo(Point c1, Point c2, Point end)
            {
                output.Add(new Segment(Verb.Cubic, c1, c2, end));
                _current = end;
                _lastCubic = c2;
                _lastQuad = null;
            }

            private void QuadTo(Point control, Point end)
            {
                var c1 = new Point(_current.X + 2f / 3 * (control.X - _current.X), _current.Y + 2f / 3 * (control.Y - _current.Y));
                var c2 = new Point(end.X + 2f / 3 * (control.X - end.X), end.Y + 2f / 3 * (control.Y - end.Y));
                output.Add(new Segment(Verb.Cubic, c1, c2, end));
                _current = end;
                _lastQuad = control;
                _lastCubic = null;
            }

            /// <summary>An elliptical arc, as SVG's implementation notes (F.6) turn it to a
            /// centre and angles, in cubic curves of at most a quarter turn each.</summary>
            private void ArcTo(float rx, float ry, float degrees, bool large, bool sweep, Point end)
            {
                var start = _current;
                rx = Math.Abs(rx);
                ry = Math.Abs(ry);
                if (rx == 0 || ry == 0 || start == end)
                {
                    Emit(Verb.Line, end);
                    _current = end;
                    return;
                }
                var phi = degrees * MathF.PI / 180;
                var cos = MathF.Cos(phi);
                var sin = MathF.Sin(phi);
                var dx = (start.X - end.X) / 2;
                var dy = (start.Y - end.Y) / 2;
                var x1 = cos * dx + sin * dy;
                var y1 = -sin * dx + cos * dy;
                var lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
                if (lambda > 1)
                {
                    var grow = MathF.Sqrt(lambda);
                    rx *= grow;
                    ry *= grow;
                }
                var numerator = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
                var denominator = rx * rx * y1 * y1 + ry * ry * x1 * x1;
                var factor = MathF.Sqrt(Math.Max(0, numerator / denominator)) * (large == sweep ? -1 : 1);
                var cx1 = factor * rx * y1 / ry;
                var cy1 = -factor * ry * x1 / rx;
                var cx = cos * cx1 - sin * cy1 + (start.X + end.X) / 2;
                var cy = sin * cx1 + cos * cy1 + (start.Y + end.Y) / 2;
                var theta = Angle(1, 0, (x1 - cx1) / rx, (y1 - cy1) / ry);
                var delta = Angle((x1 - cx1) / rx, (y1 - cy1) / ry, (-x1 - cx1) / rx, (-y1 - cy1) / ry);
                if (!sweep && delta > 0)
                    delta -= 2 * MathF.PI;
                else if (sweep && delta < 0)
                    delta += 2 * MathF.PI;

                var pieces = (int)MathF.Ceiling(Math.Abs(delta) / (MathF.PI / 2));
                var step = delta / pieces;
                var k = 4f / 3 * MathF.Tan(step / 4);
                Point On(float angle, float along)
                {
                    var ex = MathF.Cos(angle) - along * MathF.Sin(angle);
                    var ey = MathF.Sin(angle) + along * MathF.Cos(angle);
                    return new Point(cx + rx * ex * cos - ry * ey * sin, cy + rx * ex * sin + ry * ey * cos);
                }
                for (var i = 0; i < pieces; i++)
                {
                    var a0 = theta + i * step;
                    var a1 = a0 + step;
                    var to = i == pieces - 1 ? end : On(a1, 0);
                    CubicTo(On(a0, k), On(a1, -k), to);
                }
                _current = end;
            }

            private static float Angle(float ux, float uy, float vx, float vy)
            {
                var angle = MathF.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
                return angle;
            }

            private void SkipSeparators()
            {
                while (_at < data.Length && (char.IsWhiteSpace(data[_at]) || data[_at] == ','))
                    _at++;
            }

            /// <summary>An arc's flag: one digit, which may touch what follows (<c>01</c>).</summary>
            private bool Flag()
            {
                SkipSeparators();
                if (_at >= data.Length || (data[_at] != '0' && data[_at] != '1'))
                    throw new FormatException($"Path data has an arc without its flags: {data}");
                return data[_at++] == '1';
            }

            private float Number()
            {
                SkipSeparators();
                var begin = _at;
                if (_at < data.Length && (data[_at] == '+' || data[_at] == '-'))
                    _at++;
                var dot = false;
                while (_at < data.Length && (char.IsDigit(data[_at]) || (data[_at] == '.' && !dot)))
                {
                    dot |= data[_at] == '.';
                    _at++;
                }
                if (_at < data.Length && (data[_at] == 'e' || data[_at] == 'E'))
                {
                    _at++;
                    if (_at < data.Length && (data[_at] == '+' || data[_at] == '-'))
                        _at++;
                    while (_at < data.Length && char.IsDigit(data[_at]))
                        _at++;
                }
                if (begin == _at)
                    throw new FormatException($"Path data lacks a number at {begin}: {data}");
                return float.Parse(data.AsSpan(begin, _at - begin), NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>The canvas, drawing path data and the app's icons.</summary>
    public static class CanvasPaths
    {
        public static void FillPath(this Canvas canvas, string data, Color color) =>
            canvas.FillPath(PathData.Parse(data).ToPath(), color);

        public static void StrokePath(this Canvas canvas, string data, Color color, float width = 1) =>
            canvas.StrokePath(PathData.Parse(data).ToPath(), color, width);

        /// <summary>An icon in the square at (<paramref name="x"/>, <paramref name="y"/>),
        /// <paramref name="side"/> points wide, as its view box fits it there.</summary>
        public static void FillIcon(this Canvas canvas, VectorIcon icon, float x, float y, float side, Color color)
        {
            var box = icon.ViewBox;
            var scale = side / Math.Max(box.Width, box.Height);
            canvas.FillPath(PathData.Parse(icon.Data).ToPath(scale, x - box.X * scale, y - box.Y * scale), color);
        }
    }
}
