using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Govori
{
    internal sealed class IdleMascot
    {
        private readonly Stopwatch sinceInput = new Stopwatch();
        private readonly CassetteFilm film;
        private Point? pointer;
        private bool rendering;
        private TimeSpan lastFrame;

        internal IdleMascot(CassetteFilm film)
        {
            this.film = film;
        }

        internal void Resume(Point? position)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                Pause();
                film.SetIdle(null, -1);
                return;
            }
            PointAt(position);
            if (rendering) return;
            rendering = true;
            lastFrame = TimeSpan.MinValue;
            CompositionTarget.Rendering += Render;
        }

        internal void Pause()
        {
            if (!rendering) return;
            rendering = false;
            CompositionTarget.Rendering -= Render;
        }

        private void Render(object sender, EventArgs e)
        {
            TimeSpan timestamp = ((RenderingEventArgs)e).RenderingTime;
            if (timestamp == lastFrame) return;
            lastFrame = timestamp;
            if (film.IsVisible) Update(sinceInput.Elapsed.TotalSeconds);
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
            film.SetIdle(pointer, whistleTime < 0 ? -1 : whistleTime);
        }
    }
}
