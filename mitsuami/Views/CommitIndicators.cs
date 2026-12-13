using System;

using Mitsuamia;

namespace SourceGit.Views
{
    /// <summary>
    /// Upstream's <c>CommitStatusIndicator</c>: before a commit's labels, a
    /// 5-point dot when the current branch is ahead of its upstream by it
    /// (in the accent colour) or behind by it (in the label colour), 9
    /// points wide with its gap; nothing otherwise.
    /// </summary>
    public sealed class CommitStatusDot
    {
        private Color? _color;

        public CommitStatusDot()
        {
            View = new DrawnView(new Size(9, 5), (canvas, _) =>
            {
                if (_color is { } color)
                    canvas.FillEllipse(new Rect(0, 0, 5, 5), color);
            })
            {
                DebugName = "CommitStatus",
                IsHidden = true,
            };
        }

        public DrawnView View { get; }

        public void Show(Models.Commit commit, Models.Branch current)
        {
            Color? color = current switch
            {
                not null when current.Ahead.Contains(commit.SHA) => SemanticColor.Accent,
                not null when current.Behind.Contains(commit.SHA) => SemanticColor.Label,
                _ => null,
            };
            if (color == _color)
                return;
            _color = color;
            View.IsHidden = color == null;
            View.Redraw();
        }
    }

    /// <summary>
    /// Upstream's <c>BisectStateIndicator</c>: while bisecting, a commit
    /// marked good, bad or skipped shows a label 32 by 16 points (and 4
    /// after it): the bisect icon, a line, then the mark's icon on a tint
    /// of its colour (green, red, grey), outlined in it. The outline, line
    /// and tint are drawn; the icons are the platform's, as the ref labels'.
    /// </summary>
    public sealed class BisectMark
    {
        private readonly Row _label = new() { AlignItems = Align.Center, Margin = new Edges(Spacing.None, Spacing.Xs, Spacing.None, Spacing.None) };
        private readonly SymbolIcon _state = HistoryIcons.Of(Icons.Get("Good"), 10, SemanticColor.Label, new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Sm));
        private readonly DrawnView _backdrop;
        private (byte R, byte G, byte B) _color;
        private Models.BisectCommitFlag _flag = Models.BisectCommitFlag.None;

        public BisectMark()
        {
            _backdrop = new DrawnView(new Size(0, 0), (canvas, size) =>
            {
                var (r, g, b) = _color;
                var (w, h) = (size.Width, size.Height);
                canvas.FillPath(FormattableString.Invariant($"M16 0H{w - 2}Q{w} 0 {w} 2V{h - 2}Q{w} {h} {w - 2} {h}H16Z"), Color.FromRgb(r, g, b, 51));
                canvas.StrokePath("M16.5 0V16", Color.FromRgb(r, g, b));
                canvas.StrokeRect(new Rect(0.5f, 0.5f, w - 1, h - 1), Color.FromRgb(r, g, b), 1, 2);
            })
            {
                DebugName = "BisectMark",
                Position = Position.Absolute,
                Inset = new Edges(0),
            };
            _label.Width = 32;
            _label.Shrink = 0;
            _label.Height = 16;
            _label.Add(_backdrop);
            _label.Add(HistoryIcons.Of(Icons.Get("Bisect"), 10, SemanticColor.Label, new Edges(Spacing.None, Spacing.None, Spacing.None, Spacing.Xs)));
            _label.Add(_state);
            _label.IsHidden = true;
        }

        public Node View => _label;

        public void Show(Models.Commit commit, Models.Bisect bisect)
        {
            var flag = Models.BisectCommitFlag.None;
            if (bisect != null)
            {
                if (bisect.Bads.Contains(commit.SHA))
                    flag = Models.BisectCommitFlag.Bad;
                else if (bisect.Goods.Contains(commit.SHA))
                    flag = Models.BisectCommitFlag.Good;
                else if (bisect.Skipped.Contains(commit.SHA))
                    flag = Models.BisectCommitFlag.Skipped;
            }
            if (flag == _flag)
                return;
            _flag = flag;
            _label.IsHidden = flag == Models.BisectCommitFlag.None;
            if (flag == Models.BisectCommitFlag.None)
                return;
            _state.SetIcon(Icons.Get(flag switch
            {
                Models.BisectCommitFlag.Good => "Good",
                Models.BisectCommitFlag.Bad => "Bad",
                _ => "Skip",
            }));
            _label.ToolTip = flag.ToString();
            _color = flag switch
            {
                Models.BisectCommitFlag.Good => (0, 128, 0),
                Models.BisectCommitFlag.Bad => (255, 0, 0),
                _ => (128, 128, 128),
            };
            _backdrop.Redraw();
        }
    }
}
