using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Govori
{
    internal sealed class IdleMascot
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        private readonly Stopwatch sinceInput = new Stopwatch();
        private readonly TranslateTransform leftPupil, rightPupil, brows, notesMotion;
        private readonly FrameworkElement grin, whistle, notes;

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
            notesMotion = (TranslateTransform)notes.RenderTransform;
            timer.Tick += (s, e) => { if (View.IsVisible) Update(sinceInput.Elapsed.TotalSeconds); };
        }

        private FrameworkElement Element(string name)
        { return (FrameworkElement)View.FindName(name); }

        internal void Resume()
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            sinceInput.Restart();
            Update(0);
            timer.Start();
        }

        internal void Pause()
        {
            timer.Stop();
            PointAt(null);
        }

        internal void PointAt(Point? point)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            sinceInput.Restart();
            Aim(leftPupil, point, new Point(152, 105));
            Aim(rightPupil, point, new Point(204, 100));
            brows.Y = point.HasValue && new Rect(0, 0, Art.Width, Art.Height).Contains(point.Value) ? -3.5 : 0;
            Update(0);
        }

        internal void Update(double secondsSinceInput)
        {
            double phase = secondsSinceInput < 2.8 ? -1 : (secondsSinceInput - 2.8) % 8;
            bool whistling = phase >= 0 && phase < 1.35;
            grin.Visibility = whistling ? Visibility.Collapsed : Visibility.Visible;
            whistle.Visibility = notes.Visibility = whistling ? Visibility.Visible : Visibility.Collapsed;
            if (!whistling) return;
            notesMotion.X = phase * 13;
            notesMotion.Y = -phase * 16;
            notes.Opacity = Math.Min(1, Math.Min(phase * 7, (1.35 - phase) * 4));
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
