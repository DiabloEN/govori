using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace Govori
{
    internal sealed class IdleMascot
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly Stopwatch sinceInput = new Stopwatch();
        private readonly CassetteFilm film;
        private Point? pointer;

        internal IdleMascot(CassetteFilm film)
        {
            this.film = film;
            timer.Tick += (s, e) =>
            {
                if (film.IsVisible) Update(sinceInput.Elapsed.TotalSeconds);
            };
        }

        internal void Resume(Point? position)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                film.SetIdle(null, -1);
                return;
            }
            PointAt(position);
            timer.Start();
        }

        internal void Pause() { timer.Stop(); }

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
            film.SetIdle(pointer, whistleTime < 0 ? -1 : whistleTime);
        }
    }
}
