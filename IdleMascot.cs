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
        private readonly TranslateTransform leftPupil, rightPupil, brows, bodyShift;
        private readonly TransformGroup body;
        private readonly RotateTransform bodyLean;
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
            body = (TransformGroup)Element("IdleBody").RenderTransform;
            bodyLean = (RotateTransform)body.Children[0];
            bodyShift = (TranslateTransform)body.Children[1];
            leftLeg.Segments.Add(leftBend);
            rightLeg.Segments.Add(rightBend);
            ((Path)Element("IdleLegs")).Data = new PathGeometry(new[] { leftLeg, rightLeg });
            UpdatePose(-1);
            timer.Tick += (s, e) =>
            {
                if (View.IsVisible) Update(sinceInput.Elapsed.TotalSeconds);
            };
        }

        private FrameworkElement Element(string name)
        { return (FrameworkElement)View.FindName(name); }

        internal void Resume(Point? position)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            PointAt(position);
            timer.Start();
        }

        internal void Pause()
        {
            timer.Stop();
            ShowWhistle(-1);
        }

        internal void PointAt(Point? point)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            sinceInput.Restart();
            pointer = point;
            Update(0);
        }

        internal void Update(double secondsSinceInput)
        {
            double whistleTime = pointer.HasValue ? secondsSinceInput - 2 : secondsSinceInput;
            UpdatePose(whistleTime);
            LookAtPointer();
            ShowWhistle(whistleTime);
        }

        private void UpdatePose(double whistleTime)
        {
            bool whistling = whistleTime >= 0;
            double dip = whistling ? (1 - Math.Cos(whistleTime * 2 * Math.PI * .82)) / 2 : 0;
            double bend = .4 + .42 * dip;
            bodyShift.Y = 3.5 * dip;
            bodyLean.Angle = whistling ? 0 : PointerLean();

            var leftHip = new Point(151, 171);
            var rightHip = new Point(229, 167);
            leftLeg.StartPoint = body.Transform(leftHip);
            rightLeg.StartPoint = body.Transform(rightHip);
            Vector leftShift = leftLeg.StartPoint - leftHip;
            Vector rightShift = rightLeg.StartPoint - rightHip;
            leftBend.Point1 = new Point(160 - 9 * bend, 194) + leftShift * .55;
            rightBend.Point1 = new Point(230 + 9 * bend, 193) + rightShift * .55;
            leftBend.Point2 = new Point(134 - 5 * bend, 192) + leftShift * .33;
            rightBend.Point2 = new Point(257 + 5 * bend, 189) + rightShift * .33;
        }

        private double PointerLean()
        {
            if (!pointer.HasValue) return 0;
            Vector direction = pointer.Value - new Point(190, 110);
            return 5 * direction.X / Math.Max(100, direction.Length);
        }

        private void LookAtPointer()
        {
            Point? point = pointer.HasValue ? (Point?)body.Inverse.Transform(pointer.Value) : null;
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
