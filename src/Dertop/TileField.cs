using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Dertop.Core;
using static Dertop.Lang;

namespace Dertop
{
    internal static class Motion
    {
        /// <summary>False when Windows is set to show no animations.</summary>
        public static readonly bool On = SystemParameters.ClientAreaAnimation
#if DEBUG
            && Environment.GetEnvironmentVariable("DERTOP_TEST_STILL") == null
#endif
            ;

        public static void To(IAnimatable target, DependencyProperty property, double? from, double to, int ms) =>
            target.BeginAnimation(property, new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = TimeSpan.FromMilliseconds(Motion.On ? ms : 0),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        /// <summary>Holds <paramref name="from"/> for the delay, then eases to the target.</summary>
        public static void Later(IAnimatable target, DependencyProperty property, double from, double to, int delay, int ms) =>
            target.BeginAnimation(property, new DoubleAnimationUsingKeyFrames
            {
                KeyFrames =
                {
                    new DiscreteDoubleKeyFrame(from, TimeSpan.Zero),
                    new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)),
                    new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(delay + ms), new CubicEase { EasingMode = EasingMode.EaseOut })
                }
            });
    }

    /// <summary>One square per file: scattered before, gathered into folders, then one row per category.</summary>
    internal sealed class TileField
    {
        private const int PerRow = 18, MaxScattered = 42, Pitch = 24, TightPitch = 20;

        // Motion, in ms. A folder is 104 x 70: tab and back panel, then the front that rises to close it.
        private const int Start = 120, UndoStart = 380, Flight = 260, Lid = 140, Hold = 110, Morph = 240;
        private const int FolderWidth = 104, FolderHeight = 70, OpenTop = 32, ClosedTop = 10;
        // Squares pass between the two halves of a folder, so they never cover its writing.
        private const int BackZ = 0, SquareZ = 1, FrontZ = 2;

        private sealed class Tile
        {
            public Rectangle Shape;
            public RotateTransform Turn;
            public TranslateTransform Place;
            public int Row, Column;
            public double X, Y, Angle;
            public bool Visible; // in the scattered view
        }

        private sealed class Folder
        {
            public int Row, Size, Flown;
            public double X, Y;
            public long LastFlight;
            public bool Done; // closed (organizing) or gone (undoing)
            public Rectangle Tab, Back, Front;
            public TextBlock Name, Count;
            public UIElement[] Parts => new UIElement[] { Tab, Back, Front, Name, Count };
        }

        private readonly Canvas _field;
        private readonly List<Tile> _tiles = new List<Tile>();
        private readonly TextBlock[] _names = new TextBlock[Categories.All.Count];
        private readonly TextBlock[] _numbers = new TextBlock[Categories.All.Count];
        private int[] _counts, _flownInRow;
        private List<Tile> _order;
        private int _flown, _pitch, _top;
        private long _lastFlight, _closedAt, _settledAt;
        private bool _undo, _opened;
        private Folder[] _folders; // by category; null when motion is off

        public TileField(Canvas field) => _field = field;

        /// <summary>True once the motion has come to rest.</summary>
        public bool Landed { get; private set; }

        public void Clear()
        {
            _field.Children.Clear();
            _field.ToolTip = null;
            _tiles.Clear();
            _folders = null;
        }

        public void ShowEmpty()
        {
            Clear();
            for (var i = 0; i < 24; i++)
            {
                var r = new Rectangle { Width = 14, Height = 14, StrokeThickness = 1 };
                r.SetResourceReference(Shape.StrokeProperty, "Edge");
                Put(r, 124 + i % 6 * 18, 81 + i / 6 * 18);
            }
        }

        public void ShowScattered(int[] counts)
        {
            Build(counts, false);
            foreach (var t in _tiles) Scatter(t, 0, 1);
        }

        /// <param name="open">Opens the folder of a category; null when there is nothing to open.</param>
        public void ShowSorted(int[] counts, List<string> problems, Action<string> open)
        {
            Build(counts, problems.Count > 0);
            if (open != null) ShowLinks(open);
            ShowRows(counts);
            foreach (var t in _tiles) Stack(t, 0);
            if (problems.Count > 0) ShowProblems(problems);
        }

        public void BeginFlight(int[] counts, bool undo)
        {
            Build(counts, false);
            _undo = undo;
            _flown = 0;
            _flownInRow = new int[counts.Length];
            _lastFlight = _closedAt = _settledAt = 0;
            _opened = false;
            Landed = false;
            var random = new Random(11);
            _order = _tiles.OrderBy(t => random.Next()).ToList();

            if (!Motion.On)
            {
                ShowRows(undo ? counts : new int[counts.Length]);
                foreach (var t in _tiles)
                    if (undo) Stack(t, 0); else Scatter(t, 0, 0.28);
                return;
            }

            BuildFolders();
            foreach (var t in _tiles)
            {
                Panel.SetZIndex(t.Shape, SquareZ);
                if (undo) Store(t, 0); else Scatter(t, 0, 0.28);
            }
        }

        /// <summary>Starts every flight that is due and whose files really moved. Returns the number to show.</summary>
        public int Fly(long elapsed, int moved, int total)
        {
            var delay = _tiles.Count == 0 ? 0 : Math.Min(18, 560.0 / _tiles.Count);
            var animated = _folders != null;
            var start = _undo ? UndoStart : Start;

            if (animated && _undo && !_opened && elapsed >= Morph)
            {
                _opened = true;
                foreach (var f in _folders.Where(f => f != null)) SetLid(f, OpenTop);
            }

            while (_flown < _tiles.Count
                && (!animated || elapsed >= start + _flown * delay)
                && moved >= (long)(_flown + 1) * total / _tiles.Count)
            {
                var t = _order[_flown++];
                _lastFlight = elapsed;
                var ms = animated ? Flight : 0;
                if (_undo) Scatter(t, ms, 0.28);
                else if (animated) Store(t, ms);
                else Stack(t, 0);

                var inRow = ++_flownInRow[t.Row];
                var share = (int)Math.Round((double)_counts[t.Row] * inRow / _tiles.Count(x => x.Row == t.Row));
                var number = (_undo ? _counts[t.Row] - share : share).ToString();
                if (!animated)
                {
                    _numbers[t.Row].Text = number;
                    continue;
                }
                var folder = _folders[t.Row];
                folder.Count.Text = number;
                folder.Flown++;
                folder.LastFlight = elapsed;
            }

            var launched = _flown == _tiles.Count && moved >= total;
            if (!animated || _tiles.Count == 0) Landed = launched;
            else if (_undo)
            {
                // An emptied folder leaves.
                foreach (var f in _folders.Where(f => f != null && !f.Done && f.Flown == f.Size && elapsed >= f.LastFlight + Flight / 2))
                {
                    f.Done = true;
                    foreach (var e in f.Parts) Motion.To(e, UIElement.OpacityProperty, null, 0, 160);
                }
                Landed = launched && elapsed >= _lastFlight + Flight + 60;
            }
            else
            {
                // A folder closes only when its last square is inside.
                foreach (var f in _folders.Where(f => f != null && !f.Done && f.Flown == f.Size && elapsed >= f.LastFlight + Flight))
                {
                    f.Done = true;
                    _closedAt = elapsed;
                    SetLid(f, ClosedTop);
                }
                if (_settledAt == 0 && launched && _folders.All(f => f == null || f.Done) && elapsed >= _closedAt + Lid + Hold)
                {
                    _settledAt = elapsed;
                    Settle();
                }
                Landed = _settledAt > 0 && elapsed >= _settledAt + Morph + 20;
            }
            return _tiles.Count == 0 ? total : (int)((long)_flown * total / _tiles.Count);
        }

        /// <summary>One folder per category on a grid of up to 3 x 3. Undo grows them out of the result rows.</summary>
        private void BuildFolders()
        {
            _folders = new Folder[_counts.Length];
            var rows = Enumerable.Range(0, _counts.Length).Where(r => _counts[r] > 0).ToList();
            if (rows.Count == 0) return;
            var columns = rows.Count == 4 ? 2 : Math.Min(3, rows.Count);
            var lines = (rows.Count + columns - 1) / columns;
            var left = (352 - (columns * (FolderWidth + 20) - 20)) / 2;
            var top = (232 - (lines * (FolderHeight + 11) - 11)) / 2;

            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var f = _folders[row] = new Folder
                {
                    Row = row,
                    Size = _tiles.Count(t => t.Row == row),
                    X = left + i % columns * (FolderWidth + 20),
                    Y = top + i / columns * (FolderHeight + 11)
                };
                var lid = _undo ? ClosedTop : OpenTop;
                f.Tab = Slab(f.X, f.Y, 44, 6, "Edge", BackZ);
                f.Back = Slab(f.X, f.Y + 6, FolderWidth, FolderHeight - 6, "Edge", BackZ);
                f.Front = Slab(f.X, f.Y + lid, FolderWidth, FolderHeight - lid, "Ink", FrontZ);
                f.Name = Label(Categories.All[row], 13, "Ui", f.X + 8, f.Y + 34);
                f.Count = Label(_undo ? _counts[row].ToString() : "0", 15, "Num", f.X + 8, f.Y + 50);
                f.Count.FontWeight = FontWeights.SemiBold;

                if (!_undo)
                {
                    foreach (var e in f.Parts) Motion.To(e, UIElement.OpacityProperty, 0, 1, 140);
                    continue;
                }
                Motion.Later(f.Front, Canvas.LeftProperty, 104, f.X, 0, Morph);
                Motion.Later(f.Front, Canvas.TopProperty, BarTop(row), f.Y + lid, 0, Morph);
                Motion.Later(f.Front, FrameworkElement.WidthProperty, BarWidth(f), FolderWidth, 0, Morph);
                Motion.Later(f.Front, FrameworkElement.HeightProperty, 9, FolderHeight - lid, Morph / 2, Morph / 2);
                foreach (var e in new UIElement[] { f.Tab, f.Back, f.Name, f.Count })
                    Motion.Later(e, UIElement.OpacityProperty, 0, 1, Morph / 2, Morph / 2);
            }
        }

        private static void SetLid(Folder f, int top)
        {
            Motion.To(f.Front, Canvas.TopProperty, null, f.Y + top, Lid);
            Motion.To(f.Front, FrameworkElement.HeightProperty, null, FolderHeight - top, Lid);
        }

        /// <summary>Each closed folder flattens into its row of the result table and comes apart into its squares.</summary>
        private void Settle()
        {
            ShowRows(_counts);
            for (var row = 0; row < _counts.Length; row++)
            {
                var f = _folders[row];
                if (f == null) continue;
                Motion.Later(_names[row], UIElement.OpacityProperty, 0, 1, Morph / 2, Morph / 2);
                Motion.Later(_numbers[row], UIElement.OpacityProperty, 0, 1, Morph / 2, Morph / 2);
                foreach (var e in new UIElement[] { f.Tab, f.Back, f.Name, f.Count })
                    Motion.To(e, UIElement.OpacityProperty, null, 0, Morph / 3);
                Motion.To(f.Front, Canvas.LeftProperty, null, 104, Morph);
                Motion.To(f.Front, Canvas.TopProperty, null, BarTop(row), Morph);
                Motion.To(f.Front, FrameworkElement.WidthProperty, null, BarWidth(f), Morph);
                Motion.To(f.Front, FrameworkElement.HeightProperty, null, 9, Morph / 2); // thin first, so the bars do not merge
                Motion.Later(f.Front, UIElement.OpacityProperty, 1, 0, Morph * 2 / 3, Morph / 3);
            }
            foreach (var t in _tiles)
            {
                Stack(t, 0);
                Motion.Later(t.Shape, UIElement.OpacityProperty, 0, 1, Morph * 2 / 3, Morph / 3);
            }
        }

        private void Build(int[] counts, bool tight)
        {
            Clear();
            _counts = counts;
            _pitch = tight ? TightPitch : Pitch;
            _top = tight ? -2 : 8;
            var perTile = Math.Max(1, (int)Math.Ceiling(counts.Max() / (double)PerRow));
            if (perTile > 1) _field.ToolTip = T($"1 kare = {perTile} dosya", $"1 square = {perTile} files");

            var tiles = counts.Select(n => (int)Math.Ceiling(n / (double)perTile)).ToArray();
            var sum = tiles.Sum();
            var random = new Random(7);
            var cells = Enumerable.Range(0, 48).OrderBy(c => random.Next()).ToArray();
            var used = 0;
            for (var row = 0; row < tiles.Length; row++)
            {
                var visible = sum <= MaxScattered ? tiles[row] : Math.Max(1, tiles[row] * MaxScattered / sum);
                for (var column = 0; column < tiles[row]; column++)
                {
                    var t = new Tile
                    {
                        Row = row,
                        Column = column,
                        Visible = column < visible,
                        Turn = new RotateTransform(),
                        Place = new TranslateTransform(),
                        Shape = new Rectangle { RenderTransformOrigin = new Point(0.5, 0.5) }
                    };
                    var cell = cells[(t.Visible ? used++ : used) % cells.Length];
                    t.X = cell % 8 * 44 + 6 + random.NextDouble() * 18;
                    t.Y = cell / 8 * 38 + 6 + random.NextDouble() * 14;
                    t.Angle = random.NextDouble() * 70 - 35;
                    t.Shape.RenderTransform = new TransformGroup { Children = { t.Turn, t.Place } };
                    t.Shape.SetResourceReference(Shape.FillProperty, "Ink");
                    _tiles.Add(t);
                    _field.Children.Add(t.Shape);
                }
            }
        }

        // Categories without files take no room.
        private double RowTop(int row) => _top + _counts.Take(row).Count(n => n > 0) * _pitch;

        private double BarTop(int row) => RowTop(row) + (_pitch - 9) / 2;

        private static double BarWidth(Folder f) => f.Size * 12 - 3;

        private void Scatter(Tile t, int ms, double opacity) =>
            Place(t, t.X, t.Y, t.Angle, 14, t.Visible ? opacity : 0, ms);

        // Inside its folder: two lines of nine small squares.
        private void Store(Tile t, int ms)
        {
            var f = _folders[t.Row];
            Place(t, f.X + 8 + t.Column % 9 * 10, f.Y + 14 + t.Column / 9 * 10, 0, 7, 1, ms);
        }

        private void Stack(Tile t, int ms) =>
            Place(t, 104 + t.Column * 12, BarTop(t.Row), 0, 9, 1, ms);

        private static void Place(Tile t, double x, double y, double angle, double size, double opacity, int ms)
        {
            Motion.To(t.Place, TranslateTransform.XProperty, null, x, ms);
            Motion.To(t.Place, TranslateTransform.YProperty, null, y, ms);
            Motion.To(t.Turn, RotateTransform.AngleProperty, null, angle, ms);
            Motion.To(t.Shape, FrameworkElement.WidthProperty, ms == 0 ? size : (double?)null, size, ms);
            Motion.To(t.Shape, FrameworkElement.HeightProperty, ms == 0 ? size : (double?)null, size, ms);
            Motion.To(t.Shape, UIElement.OpacityProperty, null, opacity, ms / 2);
        }

        private void ShowRows(int[] numbers)
        {
            for (var row = 0; row < _counts.Length; row++)
            {
                if (_counts[row] == 0) continue;
                _names[row] = Text(Categories.All[row], 13, "Ui");
                Put(_names[row], 0, RowTop(row) + (_pitch - _names[row].Height) / 2 - 2);

                var n = _numbers[row] = Text(numbers[row].ToString(), 15, "Num");
                n.FontWeight = FontWeights.SemiBold;
                n.Width = 352;
                n.TextAlignment = TextAlignment.Right;
                Put(n, 0, RowTop(row) + (_pitch - n.Height) / 2 + 1);
            }
        }

        // Behind the writing and the squares, which let clicks through.
        private void ShowLinks(Action<string> open)
        {
            foreach (var t in _tiles) t.Shape.IsHitTestVisible = false;
            for (var row = 0; row < _counts.Length; row++)
            {
                if (_counts[row] == 0) continue;
                var category = Categories.All[row];
                var b = new Button { Width = 364, Height = _pitch, ToolTip = T("Klasörü aç", "Open folder") };
                b.SetResourceReference(FrameworkElement.StyleProperty, "Row");
                AutomationProperties.SetName(b, T($"{category} klasörünü aç", $"Open {category}"));
                b.Click += (s, e) => open(category);
                Panel.SetZIndex(b, -1);
                Put(b, -6, RowTop(row));
            }
        }

        private void ShowProblems(List<string> names)
        {
            var lines = names.Count <= 2 ? names : new List<string> { names[0], T($"ve {names.Count - 1} dosya daha", $"and {names.Count - 1} more") };
            var top = 232 - 7 - lines.Count * 20;
            var rule = new Rectangle { Width = 352, Height = 1 };
            rule.SetResourceReference(Shape.FillProperty, "Accent");
            Put(rule, 0, top);
            for (var i = 0; i < lines.Count; i++)
            {
                var y = top + 7 + i * 20;
                var box = new Rectangle { Width = 9, Height = 9, StrokeThickness = 2 };
                box.SetResourceReference(Shape.StrokeProperty, "Accent");
                Put(box, 0, y + 5);
                var text = Text(lines[i], 13, "Ui");
                text.Width = 335;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.IsHitTestVisible = true;
                text.ToolTip = string.Join("\n", names.Take(20));
                Put(text, 17, y + 1);
            }
        }

        private Rectangle Slab(double x, double y, double width, double height, string brush, int z)
        {
            var r = new Rectangle { Width = width, Height = height };
            r.SetResourceReference(Shape.FillProperty, brush);
            Panel.SetZIndex(r, z);
            Put(r, x, y);
            return r;
        }

        // Dark writing on a folder front.
        private TextBlock Label(string text, double size, string font, double x, double y)
        {
            var t = Text(text, size, font);
            t.SetResourceReference(TextBlock.ForegroundProperty, "Ground");
            Panel.SetZIndex(t, FrontZ);
            Put(t, x, y);
            return t;
        }

        private static TextBlock Text(string text, double size, string font)
        {
            var t = new TextBlock { Text = text, IsHitTestVisible = false, FontSize = size, Height = 18, LineHeight = 18, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            t.SetResourceReference(TextBlock.FontFamilyProperty, font);
            return t;
        }

        private void Put(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _field.Children.Add(e);
        }
    }
}
