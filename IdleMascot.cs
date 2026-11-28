using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Govori
{
    internal sealed class IdleMascot
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly Stopwatch sinceInput = new Stopwatch();
        private readonly Stopwatch idleTime = new Stopwatch();
        private readonly TranslateTransform leftPupil, rightPupil, brows, body;
        private readonly FrameworkElement grin, whistle, notes, firstNote, secondNote;
        private readonly BezierSegment leftBend = new BezierSegment { Point3 = new Point(135, 212), IsStroked = true };
        private readonly BezierSegment rightBend = new BezierSegment { Point3 = new Point(249, 208), IsStroked = true };
        private readonly PathFigure leftLeg = new PathFigure();
        private readonly PathFigure rightLeg = new PathFigure();
        private Point? pointer;

        internal Viewbox View { get; private set; }
        internal Canvas Art { get; private set; }

        internal IdleMascot(Viewbox view)
        {
            View = view;
            Art = (Canvas)view.FindName("IdleArt");
            leftPupil = (TranslateTransform)Element("IdleLeftPupil").RenderTransform;
            rightPupil = (TranslateTransform)Element("IdleRightPupil").RenderTransform;
            brows = (TranslateTransform)Element("IdleBrows").RenderTransform;
            grin = Element("IdleGrin");
            whistle = Element("IdleWhistle");
            notes = Element("IdleNotes");
            firstNote = Element("IdleFirstNote");
            secondNote = Element("IdleSecondNote");
            body = (TranslateTransform)Element("IdleBody").RenderTransform;
            leftLeg.Segments.Add(leftBend);
            rightLeg.Segments.Add(rightBend);
            ((Path)Element("IdleLegs")).Data = new PathGeometry(new[] { leftLeg, rightLeg });
            UpdateSpring(0);
            timer.Tick += (s, e) =>
            {
                if (View.IsVisible) Update(sinceInput.Elapsed.TotalSeconds, idleTime.Elapsed.TotalSeconds);
            };
        }

        private FrameworkElement Element(string name)
        { return (FrameworkElement)View.FindName(name); }

        internal void Resume(Point? position)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            idleTime.Restart();
            UpdateSpring(0);
            PointAt(position);
            timer.Start();
        }

        internal void Pause()
        {
            timer.Stop();
            idleTime.Stop();
            ShowWhistle(-1);
        }

        internal void PointAt(Point? point)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            sinceInput.Restart();
            pointer = point;
            LookAtPointer();
            ShowWhistle(point.HasValue ? -1 : 0);
        }

        internal void Update(double secondsSinceInput, double secondsInIdle)
        {
            UpdateSpring(secondsInIdle);
            LookAtPointer();
            ShowWhistle(pointer.HasValue ? secondsSinceInput - 2 : secondsSinceInput);
        }

        private void UpdateSpring(double seconds)
        {
            double dip = (1 - Math.Cos(seconds * 2 * Math.PI * .82)) / 2;
            double bend = .4 + .42 * dip;
            double drop = 3.5 * dip;
            body.Y = drop;
            leftLeg.StartPoint = new Point(151, 171 + drop);
            rightLeg.StartPoint = new Point(229, 167 + drop);
            leftBend.Point1 = new Point(160 - 9 * bend, 194 + drop * .55);
            rightBend.Point1 = new Point(230 + 9 * bend, 193 + drop * .55);
            leftBend.Point2 = new Point(134 - 5 * bend, 192 + drop * .33);
            rightBend.Point2 = new Point(257 + 5 * bend, 189 + drop * .33);
        }

        private void LookAtPointer()
        {
            Point? point = pointer.HasValue ? new Point(pointer.Value.X, pointer.Value.Y - body.Y) : (Point?)null;
            Aim(leftPupil, point, new Point(152, 105));
            Aim(rightPupil, point, new Point(204, 100));
            brows.Y = point.HasValue && new Rect(0, 0, Art.Width, Art.Height).Contains(point.Value) ? -3.5 : 0;
        }

        private void ShowWhistle(double seconds)
        {
            bool whistling = seconds >= 0;
            grin.Visibility = whistling ? Visibility.Collapsed : Visibility.Visible;
            whistle.Visibility = notes.Visibility = whistling ? Visibility.Visible : Visibility.Collapsed;
            if (!whistling) return;
            double phase = (seconds / 1.35) % 1;
            FloatNote(firstNote, phase);
            FloatNote(secondNote, (phase + .5) % 1);
        }

        private static void FloatNote(FrameworkElement note, double phase)
        {
            var motion = (TranslateTransform)note.RenderTransform;
            motion.X = phase * 13;
            motion.Y = -phase * 16;
            note.Opacity = Math.Sin(Math.PI * phase);
        }

        private static void Aim(TranslateTransform pupil, Point? pointer, Point center)
        {
            Vector direction = pointer.GetValueOrDefault(center) - center;
            double range = Math.Max(95, direction.Length);
            pupil.X = -4 + 8 * direction.X / range;
            pupil.Y = 5.5 * direction.Y / range;
        }
    }
}
