using System;
using System.Windows;
using System.Windows.Media;

namespace Govori
{
    // The same drawing is used for the interactive stance and the cartoon poses.
    internal sealed class CassetteFilm : FrameworkElement
    {
        internal const int Frames = 52;
        internal const int Fps = 12;
        private const int FramesPerWrittenLine = 17;
        private const int LinesPerPage = 3;
        private const int ResetFrames = 10;
        private const int WritingFrames = LinesPerPage * FramesPerWrittenLine;
        internal const int RecordingFrames = WritingFrames + ResetFrames;
        private const double WritingStartX = 235, WritingWidth = 42;
        private int frame = -1;
        private int recordingFrame = -1;
        private double stageLeft, stageRight = 390;
        private Vector idleGaze;
        private double idleLean, idleWhistle = -1;

        private static readonly Brush Ink = ColorBrush("#181715");
        private static readonly Brush Cream = ColorBrush("#FFF4DB");
        private static readonly Brush Pink = ColorBrush("#E978A0");
        private static readonly Brush DarkPink = ColorBrush("#B84D70");
        private static readonly Brush Lime = ColorBrush("#DAF85A");
        private static readonly Brush Sole = ColorBrush("#B96549");
        private static readonly Brush Disc = ColorBrush("#F3DEAE");
        private static readonly Brush DiscLines = ColorBrush("#B39368");
        private static readonly Brush Floor = ColorBrush("#554467");
        private static readonly Brush DeskWood = ColorBrush("#DCA374");
        private static readonly Brush ChairPaint = ColorBrush("#8A73B9");
        private static readonly Pen Fine = Stroke(Ink, 2);
        private static readonly Pen Detail = Stroke(Ink, 3.2);
        private static readonly Pen Outline = Stroke(Ink, 5);
        private static readonly Pen Arm = Stroke(Ink, 9.5);
        private static readonly Pen Leg = Stroke(Ink, 11);
        private static readonly Pen TapeEdge = Stroke(Ink, 11);
        private static readonly Pen TapeFill = Stroke(Lime, 5);
        private static readonly Pen Highlight = Stroke(Cream, 2.4);
        private static readonly Pen Rays = Stroke(DiscLines, 1.3);

        private static readonly Geometry Housing = Path("M-72,-53 Q-33,-57 65,-57 C78,-57 84,-50 84,-38 L87,35 Q87,50 74,53 L-70,57 Q-86,57 -87,43 L-90,-34 Q-91,-50 -72,-53 Z");
        private static readonly Geometry Panel = Path("M-76,-32 L69,-39 L73,29 L-73,38 Z");
        private static readonly Geometry Label = Path("M-74,-29 L67,-36 L68,-22 L-74,-16 Z");
        private static readonly Geometry Access = Path("M-52,42 L49,36 L55,53 L-59,56 Z");
        private static readonly Geometry Seams = Path("M-79,-40 Q-76,-47 -65,-47 L-31,-49 M57,-50 Q70,-53 75,-43");
        private static readonly Geometry OpenGlove = Path("M-11,8 C-21,4 -18,-4 -12,-3 L-6,0 C-11,-8 -11,-15 -6,-17 C-1,-18 1,-8 2,-5 C3,-11 7,-22 12,-19 C16,-17 12,-8 11,-4 C17,-10 23,-10 24,-5 C24,-1 19,4 16,8 Q14,20 2,19 Q-7,19 -11,8 Z");
        private static readonly Geometry ClosedGlove = Path("M-14,6 Q-20,1 -14,-6 Q-11,-12 -5,-11 Q0,-17 6,-12 Q13,-15 18,-8 Q24,-1 19,6 Q17,13 9,15 L-2,17 Q-11,16 -14,6 Z");
        private static readonly Geometry PalmGlove = Path("M-13,9 C-20,7 -20,-1 -13,-3 L-8,-2 Q-7,-15 -2,-16 Q5,-16 3,-6 Q9,-19 14,-15 Q18,-12 13,-3 Q22,-10 25,-4 Q26,1 19,7 L16,12 Q12,21 2,20 Q-7,20 -13,9 Z");
        private static readonly Geometry HipGlove = Path("M-11,-7 Q-13,-13 -7,-15 Q1,-17 4,-10 L9,-11 Q14,-10 14,-5 Q19,-2 17,3 Q17,9 11,12 Q3,16 -6,13 Q-14,10 -14,1 Q-14,-4 -11,-7 Z");
        private static readonly Geometry HipCreases = Path("M-8,-6 Q-4,-9 4,-7 M-9,0 Q-5,-2 1,0 M-7,6 Q-3,4 2,5");
        private static readonly Geometry Shoe = Path("M-13,-9 Q-6,-13 4,-7 Q9,-6 12,-9 C23,-12 35,-5 35,5 Q35,14 25,16 C11,21 -13,16 -18,10 Q-23,3 -13,-9 Z");
        private static readonly Geometry ShoeBottom = Path("M-18,5 C-4,13 18,15 35,6 Q34,15 26,17 C10,21 -13,17 -18,10 Z");
        private static readonly Geometry ShoeMarks = Path("M1,-6 L6,-2 M8,-7 L13,-3");
        private static readonly Geometry EyeOpen = Path("M-8,-19 C3,-22 12,-13 15,-2 C20,9 14,20 6,22 C-5,25 -14,17 -16,5 C-19,-6 -17,-15 -8,-19 Z");
        private static readonly Geometry EyeNarrow = Path("M-15,-13 Q0,-13 16,2 C17,11 13,18 6,20 C-7,23 -17,13 -17,1 Z");
        private static readonly Geometry Pupil = Path("M-2,-12 C4,-13 8,-6 8,1 C8,7 5,12 1,12 C-5,13 -8,7 -8,2 L0,0 L-7,-5 Q-6,-11 -2,-12 Z");
        private static readonly Geometry BrowsOpen = Path("M-51,-29 Q-44,-42 -23,-35 L-13,-27 Q-34,-32 -49,-25 Z M-3,-31 Q13,-47 31,-39 L37,-34 Q18,-35 1,-25 Z");
        private static readonly Geometry BrowsNarrow = Path("M-49,-28 Q-35,-31 -10,-14 L-17,-12 Q-39,-22 -49,-22 Z M2,-16 Q17,-32 37,-33 L41,-27 Q24,-25 9,-13 Z");
        private static readonly Geometry Grin = Path("M-45,13 C-22,26 15,27 48,8 C40,37 17,44 -6,41 C-24,38 -40,25 -45,13 Z");
        private static readonly Geometry GrinTeeth = Path("M-42,15 C-16,28 15,24 44,11 L36,25 C14,39 -21,38 -37,25 Z");
        private static readonly Geometry GrinLines = Path("M-25,22 L-23,31 M-8,25 L-7,34 M10,24 L11,34 M26,20 L28,30");
        private static readonly Geometry GrinTongue = Path("M-15,36 Q1,31 19,37 Q1,42 -15,36 Z");
        private static readonly Geometry Grit = Path("M-32,25 Q-7,18 23,22 Q36,24 31,34 Q10,41 -17,35 Q-29,34 -32,25 Z");
        private static readonly Geometry GritLines = Path("M-26,29 Q0,31 28,28 M-12,22 L-12,35 M5,22 L5,37 M21,23 L21,35");
        private static readonly Geometry WhistleMouth = Path("M-2,27 C-1,21 5,17 12,18 C19,18 22,22 20,28 C18,34 10,37 4,35 Q-2,34 -2,27 Z");
        private static readonly Geometry WhistleCheeks = Path("M-20,23 Q-14,25 -10,23 M25,20 Q29,18 32,14");
        private static readonly Geometry FirstNote = Path("M0,17 V1 L13,-2 V13 C13,17 10,19 7,18 C3,18 4,12 10,12 V4 L3,5 V17 C3,21 0,23 -3,22 C-7,22 -5,17 0,17 Z");
        private static readonly Geometry SecondNote = Path("M0,13 V0 L9,-2 V2 L3,4 V13 C3,17 0,19 -3,18 C-6,17 -5,13 0,13 Z");
        private static readonly Geometry PaperBurst = Path("M318,41 L329,50 M340,34 L344,47 M362,44 L356,54");
        private static readonly Geometry CatchBurst = Path("M47,74 L54,93 M30,97 L44,104 M37,129 L45,123");
        private static readonly Geometry SnapBurst = Path("M110,38 L122,49 M128,28 L135,42 M226,29 L221,41");
        private static readonly Geometry ChairBack = Path("M105,129 Q112,124 136,127 L144,178 L112,187 Z");
        private static readonly Geometry DeskLegs = Path("M70,204 H83 L75,231 H62 Z M279,204 H292 L300,231 H287 Z");
        private static readonly Geometry DeskTop = Path("M88,169 L273,169 L313,197 H54 Z");
        private static readonly Geometry DeskFront = Path("M54,197 H313 V207 H54 Z");
        private static readonly Geometry DeskGrain = Path("M66,202 H111 M250,202 H299 M71,187 H111 M265,185 H291");
        private static readonly Geometry NotebookLeft = Path("M184,172 Q155,166 132,171 L116,191 Q153,188 184,196 Z");
        private static readonly Geometry NotebookRight = Path("M184,172 Q213,166 236,171 L252,191 Q215,188 184,196 Z");
        private static readonly Geometry WritingBlink = Path("M-41,5 Q-26,12 -10,5 M1,2 Q17,10 32,2");
        private static readonly Geometry Pencil = Path("M0,0 L0,-9 L15,-47 Q19,-51 23,-44 L9,-5 Z");
        private static readonly Geometry PencilPoint = Path("M0,0 L0,-9 L9,-5 Z");
        private static readonly Geometry PencilEraser = Path("M14,-43 L15,-47 Q20,-52 23,-44 L21,-40 Z");
        private static readonly Geometry WritingEye = Path("M-15,-11 Q-3,-15 12,-10 C17,-4 18,8 13,17 Q7,27 -5,24 Q-18,20 -18,5 Q-19,-4 -15,-11 Z");
        private static readonly Geometry WritingLeftBrow = Path("M-48,-24 Q-36,-35 -25,-29 L-11,-21 Q-31,-27 -47,-20 Z");
        private static readonly Geometry WritingRightBrow = Path("M-2,-23 Q13,-34 28,-31 L36,-26 Q17,-28 1,-19 Z");

        private enum Face { Listen, Narrow, Wide, Grit, Blink, Grin, Whistle }
        private enum Glove { Open, Closed, Palm }

        private sealed class Pose
        {
            internal readonly int Frame;
            internal readonly Point Body, Left, Right, LeftFoot, RightFoot, Paper;
            internal readonly double Angle, Width, Height, PaperWidth, PaperAngle;
            internal readonly Face Expression;
            internal readonly Glove LeftHand, RightHand;

            internal Pose(int frame, Point body, double angle, double width, double height, Face expression,
                Point left, Glove leftHand, Point right, Glove rightHand, Point leftFoot, Point rightFoot,
                Point paper, double paperWidth, double paperAngle)
            {
                Frame = frame; Body = body; Angle = angle; Width = width; Height = height;
                Expression = expression; Left = left; Right = right; LeftHand = leftHand; RightHand = rightHand;
                LeftFoot = leftFoot; RightFoot = rightFoot;
                Paper = paper; PaperWidth = paperWidth; PaperAngle = paperAngle;
            }
        }

        private static Point P(double x, double y) { return new Point(x, y); }
        private static Pose Key(int f, double x, double y, double angle, double w, double h, Face face,
            double lx, double ly, Glove l, double rx, double ry, Glove r,
            double fx, double fy, double gx, double gy, double px = 0, double py = 0, double pw = 0, double pa = 0)
        {
            return new Pose(f, P(x, y), angle, w, h, face, P(lx, ly), l, P(rx, ry), r,
                P(fx, fy), P(gx, gy), P(px, py), pw, pa);
        }

        // The frame numbers give the listener a pause, then pack the reach and recoil
        // into fewer drawings. The feet stay planted as the weight moves between them.
        private static readonly Pose[] Keys = {
            Key(0, 198,117,-5,1,1,Face.Listen, 97,93,Glove.Palm, 291,144,Glove.Closed, 148,219,245,219),
            Key(5, 187,119,-9,.98,1.01,Face.Listen, 89,91,Glove.Palm, 284,143,Glove.Closed, 148,219,245,219),
            Key(8, 198,132,8,1.08,.83,Face.Narrow, 113,119,Glove.Closed, 289,143,Glove.Closed, 145,219,249,219),
            Key(9, 196,130,8,1.10,.81,Face.Narrow, 111,121,Glove.Closed, 289,143,Glove.Closed, 145,219,249,219),
            Key(10, 171,112,-12,1.16,.86,Face.Wide, 76,115,Glove.Open, 283,135,Glove.Palm, 135,215,241,215),
            Key(12, 156,110,-15,1.05,.98,Face.Wide, 62,121,Glove.Closed, 259,127,Glove.Palm, 123,219,229,211),
            Key(14, 163,115,-10,1.02,.98,Face.Grit, 66,122,Glove.Closed, 265,149,Glove.Closed, 122,219,226,219),
            Key(18, 190,130,7,1.02,.91,Face.Grit, 97,125,Glove.Closed, 293,149,Glove.Closed, 126,219,250,219),
            Key(21, 215,127,13,1.06,.90,Face.Grit, 125,122,Glove.Closed, 315,132,Glove.Closed, 140,219,255,219),
            Key(22, 219,126,14,1.03,.93,Face.Grit, 132,122,Glove.Closed, 314,128,Glove.Closed, 140,219,255,219),
            Key(23, 201,94,-8,.82,1.16,Face.Wide, 120,83,Glove.Open, 302,83,Glove.Open, 147,175,255,195),
            Key(25, 194,133,1,1.12,.79,Face.Blink, 101,147,Glove.Closed, 295,150,Glove.Palm, 142,219,247,219, 260,118,16,5),
            Key(28, 186,121,-5,1.04,.94,Face.Wide, 91,152,Glove.Closed, 291,142,Glove.Open, 140,219,242,219, 259,119,45,5),
            Key(31, 182,111,-8,1.02,1.04,Face.Listen, 88,139,Glove.Closed, 289,135,Glove.Closed, 140,219,242,219, 269,114,62,-7),
            Key(34, 178,104,-10,.97,1.05,Face.Grin, 82,144,Glove.Palm, 287,93,Glove.Closed, 139,219,238,215, 287,67,63,-24),
            Key(37, 181,109,-8,1,1,Face.Grin, 87,147,Glove.Closed, 288,101,Glove.Closed, 139,219,241,219, 290,76,64,-19),
            Key(42, 181,109,-8,1,1,Face.Grin, 87,147,Glove.Closed, 288,101,Glove.Closed, 139,219,241,219, 290,76,64,-19),
            Key(44, 185,114,-3,1.02,.96,Face.Grin, 89,148,Glove.Closed, 299,112,Glove.Palm, 141,219,244,219, 339,113,61,19),
            Key(47, 192,121,1,1.01,.95,Face.Blink, 94,129,Glove.Closed, 297,143,Glove.Closed, 145,219,245,219, 370,173,57,54),
            Key(50, 198,117,-5,1,1,Face.Listen, 97,93,Glove.Palm, 291,144,Glove.Closed, 148,219,245,219, 445,190,57,64),
            Key(52, 198,117,-5,1,1,Face.Listen, 97,93,Glove.Palm, 291,144,Glove.Closed, 148,219,245,219)
        };

        internal CassetteFilm() { Width = 390; Height = 255; }

        internal void SetIdle(Point? pointer, double whistleTime)
        {
            Vector direction = pointer.GetValueOrDefault(Keys[0].Body) - Keys[0].Body;
            direction /= Math.Max(95, direction.Length);
            double lean = whistleTime < 0 ? 5 * direction.X : 0;
            var local = Matrix.Identity;
            local.Rotate(-lean);
            Vector aim = local.Transform(direction);
            var gaze = new Vector(8 * aim.X, 5.5 * aim.Y);
            if (frame < 0 && recordingFrame < 0 && gaze == idleGaze && lean == idleLean && whistleTime == idleWhistle) return;
            frame = -1;
            recordingFrame = -1;
            idleGaze = gaze;
            idleLean = lean;
            idleWhistle = whistleTime;
            InvalidateVisual();
        }

        internal void SetStageEdges(double left, double right)
        {
            if (Math.Abs(stageLeft - left) < .1 && Math.Abs(stageRight - right) < .1) return;
            stageLeft = left;
            stageRight = right;
            InvalidateVisual();
        }

        internal void SetFrame(int value)
        {
            int next = value % Frames;
            if (next == frame) return;
            frame = next;
            recordingFrame = -1;
            InvalidateVisual();
        }

        internal void SetRecordingFrame(int value)
        {
            int next = value % RecordingFrames;
            if (next == recordingFrame) return;
            recordingFrame = next;
            frame = -1;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext draw)
        {
            Background(draw, frame);
            if (recordingFrame >= 0)
            {
                DrawRecording(draw, recordingFrame);
                return;
            }
            if (frame < 0)
            {
                DrawIdle(draw);
                return;
            }

            int tick = frame;
            Pose pose = Sample(tick);
            var matrix = Matrix.Identity;
            matrix.Scale(pose.Width, pose.Height);
            matrix.Rotate(pose.Angle);
            matrix.Translate(pose.Body.X, pose.Body.Y);

            draw.DrawEllipse(Floor, null, P(195, 233), tick == 23 ? 67 : 113, tick == 23 ? 4 : 9);
            if (tick >= 25 && tick <= 33) DrawPaper(draw, pose);
            Limb(draw, Leg, matrix.Transform(P(-43, 44)), pose.LeftFoot, -23, -22);
            Limb(draw, Leg, matrix.Transform(P(43, 41)), pose.RightFoot, 27, -14);
            DrawShoe(draw, pose.LeftFoot, true, tick == 23 ? -34 : -6);
            DrawShoe(draw, pose.RightFoot, false, tick == 23 ? 29 : 5);
            Matrix leftHand = HandTransform(pose.Left, true, tick < 9 ? -28 : -12);
            DrawTape(draw, tick, leftHand);
            Limb(draw, Arm, matrix.Transform(P(-77, -5)), pose.Left, -35, (tick <= 6 || tick == 23) ? 8 : 19);
            Limb(draw, Arm, matrix.Transform(P(73, -12)), pose.Right, 37, 19);
            draw.PushTransform(new MatrixTransform(matrix));
            DrawBody(draw);
            DrawFace(draw, pose.Expression, new Vector(tick >= 26 && tick <= 46 ? 8 : -8, 0));
            draw.Pop();
            if (tick >= 34 && tick < 50)
            {
                double exit = Math.Max(0, (tick - 42) / 8.0);
                DrawPaper(draw, pose, Math.Max(0, stageRight - 390) * exit);
            }
            DrawHand(draw, leftHand, pose.LeftHand);
            DrawHand(draw, HandTransform(pose.Right, false, tick >= 33 && tick <= 43 ? -22 : 9), pose.RightHand);
            if (tick >= 10 && tick <= 13) draw.DrawGeometry(null, Detail, CatchBurst);
            if (tick == 23 || tick == 24) draw.DrawGeometry(null, Detail, SnapBurst);
            if (tick >= 34 && tick <= 37) draw.DrawGeometry(null, Detail, PaperBurst);
        }

        private static void DrawRecording(DrawingContext draw, int tick)
        {
            int writingTick = Math.Min(tick, WritingFrames - 1);
            int line = writingTick / FramesPerWrittenLine;
            int beat = writingTick % FramesPerWrittenLine;
            bool lastLine = line == LinesPerPage - 1;
            double progress = Math.Min(1, beat / 9.0);
            double returnStroke = lastLine ? 0 : Ease(11, 14, beat);
            int resetTick = Math.Max(0, tick - WritingFrames + 1);
            double reset = Ease(4, 7, resetTick);
            double lift = lastLine
                ? 16 * Ease(1, 4, resetTick) * (1 - Ease(7, ResetFrames + 1, resetTick))
                : 16 * Ease(9, 12, beat) * (1 - Ease(14, FramesPerWrittenLine, beat));
            Point page = WritingPoint(line, progress);
            if (reset > 0) page = Mix(page, WritingPoint(0, 0), reset);
            else if (returnStroke > 0) page = Mix(page, WritingPoint(line + 1, 0), returnStroke);
            Point tip = page - new Vector(0, lift);
            Point writer = tip + new Vector(8, -18);
            Point helper = P(132, 177);
            double sweep = (page.X - (WritingStartX - WritingWidth)) / WritingWidth;
            double nod = 1.1 * Math.Sin(2 * Math.PI * tick / FramesPerWrittenLine);
            var body = Matrix.Identity;
            body.Scale(.91, .90);
            body.Rotate(-6 + 1.8 * sweep);
            body.Translate(180 + 3 * sweep, 113 + nod);

            draw.DrawEllipse(Floor, null, P(194, 233), 134, 9);
            draw.DrawGeometry(ChairPaint, Detail, ChairBack);
            draw.DrawLine(Arm, P(116, 179), P(111, 225));
            draw.DrawLine(Arm, P(146, 181), P(160, 224));
            draw.DrawLine(Arm, P(114, 185), P(182, 185));
            Point leftFoot = P(151, 221), rightFoot = P(211, 223);
            draw.DrawGeometry(null, Leg, Curve(body.Transform(P(-43, 43)), P(111, 185), P(135, 205), leftFoot));
            draw.DrawGeometry(null, Leg, Curve(body.Transform(P(39, 42)), P(186, 187), P(191, 209), rightFoot));
            DrawShoe(draw, leftFoot, true, -10);
            DrawShoe(draw, rightFoot, false, 6);

            draw.DrawGeometry(Sole, Detail, DeskLegs);
            draw.DrawGeometry(DeskWood, Detail, DeskTop);
            draw.DrawGeometry(Sole, Detail, DeskFront);
            draw.DrawGeometry(null, Fine, DeskGrain);

            draw.DrawGeometry(null, Arm, Curve(body.Transform(P(-78, -6)), P(85, 125), P(99, 163), helper));
            draw.DrawGeometry(null, Arm, Curve(body.Transform(P(74, -8)), P(282, 122), P(274, 161), writer));
            draw.PushTransform(new MatrixTransform(body));
            DrawBody(draw);
            body.Invert();
            DrawWritingFace(draw, body.Transform(page), tick);
            draw.Pop();

            DrawNotebook(draw, line, progress, 1 - reset);
            DrawWritingHand(draw, helper, true, -25);
            draw.PushTransform(new TranslateTransform(tip.X, tip.Y));
            draw.DrawGeometry(Lime, Fine, Pencil);
            draw.DrawGeometry(Ink, null, PencilPoint);
            draw.DrawGeometry(Pink, Fine, PencilEraser);
            draw.Pop();
            DrawWritingHand(draw, writer, false, 14 - .9 * lift);
        }

        private static Point WritingPoint(int row, double progress)
        {
            // The writer faces the viewer from across the notebook.
            return P(WritingStartX - WritingWidth * progress, 186.5 - 5.25 * row + .65 * Math.Sin(6 * Math.PI * progress));
        }

        private static void DrawNotebook(DrawingContext draw, int line, double progress, double opacity)
        {
            draw.DrawGeometry(Cream, Detail, NotebookLeft);
            draw.DrawGeometry(Cream, Detail, NotebookRight);
            if (opacity == 0) return;
            draw.PushOpacity(opacity);
            DrawNotebookInk(draw, line, progress);
            draw.Pop();
        }

        private static void DrawNotebookInk(DrawingContext draw, int line, double progress)
        {
            var ink = new StreamGeometry();
            using (var path = ink.Open())
            {
                for (int row = 0; row <= line; row++)
                {
                    double written = row == line ? progress : 1;
                    if (written == 0) continue;
                    path.BeginFigure(WritingPoint(row, 0), false, false);
                    int segments = (int)Math.Ceiling(written * 18);
                    for (int segment = 1; segment <= segments; segment++)
                        path.LineTo(WritingPoint(row, Math.Min(written, segment / 18.0)), true, true);
                }
            }
            draw.DrawGeometry(null, Fine, ink);
        }

        private static void DrawWritingFace(DrawingContext draw, Point page, int tick)
        {
            int blink = Math.Abs(tick - (WritingFrames + 3));
            if (blink == 0) draw.DrawGeometry(null, Detail, WritingBlink);
            else
            {
                double eyeHeight = blink == 1 ? .66 : 1;
                DrawWritingEye(draw, P(-24, -3), -7, page, eyeHeight);
                DrawWritingEye(draw, P(17, -6), 1, page, eyeHeight);
            }
            int beat = tick % FramesPerWrittenLine;
            double thought = tick < WritingFrames ? Ease(6, 10, beat) : Math.Sin(Math.PI * Ease(WritingFrames, RecordingFrames, tick));
            draw.DrawGeometry(Ink, null, WritingLeftBrow);
            draw.PushTransform(new TranslateTransform(0, -2.1 * thought));
            draw.DrawGeometry(Ink, null, WritingRightBrow);
            draw.Pop();
            DrawWritingMouth(draw, tick < WritingFrames ? beat : 0);
        }

        private static void DrawWritingMouth(DrawingContext draw, int beat)
        {
            double pressure = Ease(3, 8, beat) * (1 - Ease(9, 12, beat));
            draw.DrawGeometry(null, Fine, Curve(P(-13 + 2 * pressure, 26.5),
                P(-4, 26 + pressure), P(5, 29.5 - pressure), P(14 - pressure, 27 + pressure)));
        }

        private static double Ease(double start, double end, double at)
        {
            double amount = Math.Max(0, Math.Min(1, (at - start) / (end - start)));
            return amount * amount * (3 - 2 * amount);
        }

        private static void DrawWritingEye(DrawingContext draw, Point center, double angle, Point page, double height)
        {
            Vector direction = page - center;
            double distance = Math.Max(50, direction.Length);
            var gaze = new Vector(14 * direction.X / distance, 10.5 + 2 * direction.Y / distance);
            draw.PushTransform(new ScaleTransform(1, height, center.X, center.Y + 8));
            Eye(draw, center.X, center.Y, angle, false, false, false, gaze, WritingEye);
            draw.Pop();
        }

        private static void DrawWritingHand(DrawingContext draw, Point position, bool left, double angle)
        {
            Matrix hand = Matrix.Identity;
            hand.Scale(left ? -.65 : .65, .65);
            hand.Rotate(angle);
            hand.Translate(position.X, position.Y);
            DrawHand(draw, hand, Glove.Closed);
        }

        private void DrawIdle(DrawingContext draw)
        {
            bool whistling = idleWhistle >= 0;
            double dip = whistling ? (1 - Math.Cos(idleWhistle * 2 * Math.PI * .82)) / 2 : 0;
            Pose stance = Keys[0];
            var matrix = Matrix.Identity;
            matrix.RotateAt(idleLean, 0, 43);
            matrix.Translate(stance.Body.X, stance.Body.Y + 3.5 * dip);

            draw.DrawEllipse(Floor, null, P(195, 233), 113, 9);
            IdleLeg(draw, matrix.Transform(P(-43, 44)), stance.LeftFoot, -1, dip);
            IdleLeg(draw, matrix.Transform(P(43, 41)), stance.RightFoot, 1, dip);
            DrawShoe(draw, stance.LeftFoot, true, -6);
            DrawShoe(draw, stance.RightFoot, false, 5);

            draw.PushTransform(new MatrixTransform(matrix));
            DrawHipArm(draw, -1, 35);
            DrawHipArm(draw, 1, 31);
            DrawBody(draw);
            DrawFace(draw, whistling ? Face.Whistle : Face.Grin, idleGaze);
            DrawHipGlove(draw, true, 35, -14);
            DrawHipGlove(draw, false, 31, 14);
            draw.Pop();

            if (whistling)
            {
                double phase = (idleWhistle / 1.35) % 1;
                FloatNote(draw, FirstNote, P(311, 103), phase);
                FloatNote(draw, SecondNote, P(341, 86), (phase + .5) % 1);
            }
        }

        private static void DrawHipArm(DrawingContext draw, int side, double handHeight)
        {
            draw.DrawGeometry(null, Arm, Curve(P(side * 78, -14), P(side * 122, -9),
                P(side * 122, handHeight - 11), P(side * 103, handHeight - 2)));
        }

        private static void DrawHipGlove(DrawingContext draw, bool left, double height, double angle)
        {
            draw.PushTransform(new MatrixTransform(HandTransform(P(left ? -91 : 91, height), left, angle)));
            draw.DrawGeometry(Cream, Detail, HipGlove);
            draw.DrawGeometry(null, Fine, HipCreases);
            draw.Pop();
        }

        private static void IdleLeg(DrawingContext draw, Point hip, Point foot, int side, double dip)
        {
            draw.DrawGeometry(null, Leg, Curve(hip, P(hip.X - side * (8 - 5 * dip), hip.Y + 25),
                P(foot.X + side * (13 + 3 * dip), foot.Y - 24), foot));
        }

        private static void FloatNote(DrawingContext draw, Geometry note, Point origin, double phase)
        {
            draw.PushOpacity(Math.Sin(Math.PI * phase));
            draw.PushTransform(new TranslateTransform(origin.X + 13 * phase, origin.Y - 16 * phase));
            draw.DrawGeometry(Ink, null, note);
            draw.Pop();
            draw.Pop();
        }

        private static Pose Sample(int tick)
        {
            int segment = 0;
            while (tick >= Keys[segment + 1].Frame) segment++;
            Pose a = Keys[segment], b = Keys[segment + 1];
            double t = (double)(tick - a.Frame) / (b.Frame - a.Frame);
            Point paper = b.PaperWidth == 0 ? a.Paper : Mix(a.PaperWidth == 0 ? b.Paper : a.Paper, b.Paper, t);
            return new Pose(tick, Mix(a.Body, b.Body, t), Mix(a.Angle, b.Angle, t),
                Mix(a.Width, b.Width, t), Mix(a.Height, b.Height, t), a.Expression,
                Mix(a.Left, b.Left, t), a.LeftHand, Mix(a.Right, b.Right, t), a.RightHand,
                Mix(a.LeftFoot, b.LeftFoot, t), Mix(a.RightFoot, b.RightFoot, t),
                paper, Mix(a.PaperWidth, b.PaperWidth, t), Mix(a.PaperAngle, b.PaperAngle, t));
        }

        private static double Mix(double a, double b, double t) { return a + (b - a) * t; }
        private static Point Mix(Point a, Point b, double t) { return P(Mix(a.X, b.X, t), Mix(a.Y, b.Y, t)); }

        private static void Background(DrawingContext draw, int tick)
        {
            draw.DrawEllipse(Disc, Detail, P(195, 122), 111, 104);
            for (int i = 0; i < 24; i++)
            {
                double angle = .262 * i;
                double x = Math.Cos(angle), y = Math.Sin(angle);
                draw.DrawLine(Rays, P(195 + x * 105, 122 + y * 98), P(195 + x * 98, 122 + y * 91));
            }
            draw.DrawGeometry(Lime, Detail, Path("M41,43 L47,57 L63,60 L51,70 L53,86 L39,78 L25,85 L28,70 L17,60 L32,58 Z"));
            draw.DrawGeometry(Cream, Fine, Path("M336,185 L341,197 L353,201 L341,206 L337,218 L331,206 L319,201 L331,197 Z"));
            if (tick >= 0 && tick < 9)
            {
                double x = tick < 4 ? 10 : 17;
                draw.PushTransform(new TranslateTransform(x, 0));
                draw.DrawGeometry(null, Detail, Path("M-2,105 Q13,101 18,101 M-2,119 L21,118 M0,133 L15,135"));
                draw.Pop();
            }
        }

        private static void Limb(DrawingContext draw, Pen pen, Point start, Point end, double bow, double sag)
        {
            Point middle = Mix(start, end, .57);
            draw.DrawGeometry(null, pen, Curve(start, P(start.X + bow, start.Y + sag),
                P(middle.X + bow * .7, end.Y + sag), end));
        }

        private static void DrawShoe(DrawingContext draw, Point foot, bool left, double angle)
        {
            var matrix = Matrix.Identity;
            if (left) matrix.Scale(-1, 1);
            matrix.Rotate(angle);
            matrix.Translate(foot.X, foot.Y - 5);
            draw.PushTransform(new MatrixTransform(matrix));
            draw.DrawGeometry(Sole, Detail, Shoe);
            draw.DrawGeometry(Cream, Fine, ShoeBottom);
            draw.DrawGeometry(null, Fine, ShoeMarks);
            draw.Pop();
        }

        private static Matrix HandTransform(Point hand, bool left, double angle)
        {
            var matrix = Matrix.Identity;
            if (left) matrix.Scale(-1, 1);
            matrix.Rotate(angle);
            matrix.Translate(hand.X, hand.Y);
            return matrix;
        }

        private static void DrawHand(DrawingContext draw, Matrix hand, Glove action)
        {
            draw.PushTransform(new MatrixTransform(hand));
            draw.DrawGeometry(Cream, Detail, action == Glove.Palm ? PalmGlove : action == Glove.Open ? OpenGlove : ClosedGlove);
            draw.DrawGeometry(null, Fine, action == Glove.Closed
                ? Path("M-11,0 Q-6,6 2,4 M-3,-9 Q2,-5 2,1 M7,-11 Q12,-6 11,0")
                : Path("M-7,3 Q0,0 5,8 M7,-2 L9,-6"));
            draw.Pop();
        }

        private static void DrawBody(DrawingContext draw)
        {
            draw.PushTransform(new TranslateTransform(4, 7));
            draw.DrawGeometry(Ink, Outline, Housing);
            draw.Pop();
            draw.DrawGeometry(Pink, Outline, Housing);
            draw.DrawGeometry(null, Highlight, Seams);
            draw.DrawGeometry(Cream, Detail, Panel);
            draw.DrawGeometry(Lime, null, Label);
            draw.DrawGeometry(DarkPink, Fine, Access);
            draw.DrawEllipse(Ink, null, P(-29, 49), 3, 2);
            draw.DrawEllipse(Ink, null, P(31, 44), 3, 2);
            draw.DrawLine(Fine, P(-75, -15), P(70, -22));
        }

        private static void DrawFace(DrawingContext draw, Face face, Vector gaze)
        {
            if (face == Face.Blink)
            {
                draw.DrawGeometry(null, Detail, Path("M-49,-6 Q-35,5 -20,-5 M3,-7 Q20,4 33,-8"));
                draw.DrawGeometry(Cream, Detail, Grit);
                draw.DrawGeometry(null, Fine, GritLines);
                return;
            }

            bool narrow = face == Face.Narrow || face == Face.Grit;
            bool wide = face == Face.Wide;
            Eye(draw, -24, -3, narrow ? 12 : -7, wide, false, narrow, gaze);
            Eye(draw, 17, -6, narrow ? -13 : 1, wide, true, narrow, gaze);
            draw.DrawGeometry(Ink, null, narrow ? BrowsNarrow : BrowsOpen);
            if (face == Face.Grin)
            {
                draw.DrawGeometry(Ink, Detail, Grin);
                draw.DrawGeometry(Cream, Fine, GrinTeeth);
                draw.DrawGeometry(Pink, null, GrinTongue);
                draw.DrawGeometry(null, Fine, GrinLines);
            }
            else if (face == Face.Grit)
            {
                draw.DrawGeometry(Cream, Detail, Grit);
                draw.DrawGeometry(null, Fine, GritLines);
            }
            else if (face == Face.Wide)
            {
                draw.DrawEllipse(Ink, null, P(4, 28), 13, 12);
                draw.DrawEllipse(Pink, null, P(5, 34), 6, 3);
            }
            else if (face == Face.Whistle)
            {
                draw.DrawGeometry(Pink, Fine, WhistleMouth);
                draw.DrawEllipse(Ink, null, P(12, 26), 5, 3.7);
                draw.DrawGeometry(null, Fine, WhistleCheeks);
            }
            else
            {
                draw.DrawGeometry(null, Detail, Path("M-24,23 Q-9,34 13,25 M10,21 Q16,23 18,27"));
            }
        }

        private static void Eye(DrawingContext draw, double x, double y, double angle, bool wide, bool mirror, bool narrow,
            Vector gaze, Geometry outline = null)
        {
            var m = Matrix.Identity;
            if (mirror && narrow) m.Scale(-1, 1);
            m.Scale(wide ? 1.12 : 1, wide ? 1.15 : 1);
            m.Rotate(angle);
            m.Translate(x, y);
            draw.PushTransform(new MatrixTransform(m));
            Geometry eye = outline ?? (narrow ? EyeNarrow : EyeOpen);
            draw.DrawGeometry(Cream, Detail, eye);
            draw.PushClip(eye);
            draw.PushTransform(new TranslateTransform(mirror && narrow ? -gaze.X : gaze.X, (narrow ? 5 : 1) + gaze.Y));
            draw.DrawGeometry(Ink, null, Pupil);
            draw.Pop();
            draw.Pop();
            draw.Pop();
        }

        private void DrawTape(DrawingContext draw, int tick, Matrix hand)
        {
            if (tick < 5 || tick > 22) return;
            // Meet the fingers at the end of the approach, then stay pinned there during the pull.
            Point fingers = P(9, -4);
            Matrix catchHand = tick < 10 ? HandTransform(Sample(10).Left, true, -12) : hand;
            Point tip = catchHand.Transform(fingers);
            if (tick < 10)
            {
                double approach = (tick - 5) / 5.0;
                tip = Mix(P(15, 118), tip, approach);
                tip.Y -= Math.Sin(approach * Math.PI) * 31;
            }
            double entry = Math.Min(-14, stageLeft - 10);
            double tail = tick < 13 ? entry : Math.Min(tip.X - 11, Mix(entry, 123, (tick - 13) / 9.0));
            double wave = tick >= 16 ? (22 - tick) * 2.5 : 32;
            double span = tip.X - tail;
            double tailHeight = 135 + wave * .3;
            Geometry ribbon = Curve(P(tail, tailHeight),
                P(tip.X - Math.Min(54, span * .78), Math.Min(164 + wave, tailHeight + span * .6)),
                P(tip.X - Math.Min(31, span * .47), tip.Y - wave * 1.9), tip);
            draw.DrawGeometry(null, TapeEdge, ribbon);
            draw.DrawGeometry(null, TapeFill, ribbon);
        }

        private static void DrawPaper(DrawingContext draw, Pose pose, double offset = 0)
        {
            double w = pose.PaperWidth;
            if (w < 4) return;
            var m = Matrix.Identity;
            m.Rotate(pose.PaperAngle);
            m.Translate(pose.Paper.X + offset, pose.Paper.Y);
            draw.PushTransform(new MatrixTransform(m));
            var page = new StreamGeometry();
            using (StreamGeometryContext c = page.Open())
            {
                c.BeginFigure(P(0, -21), true, true);
                c.BezierTo(P(w * .35, -30), P(w * .74, -24), P(w, -30), true, false);
                c.QuadraticBezierTo(P(w - 10, -8), P(w - 2, 7), true, false);
                c.QuadraticBezierTo(P(w + 1, 16), P(w + 6, 19), true, false);
                c.BezierTo(P(w * .75, 29), P(w * .32, 21), P(0, 28), true, false);
                c.QuadraticBezierTo(P(-9, 8), P(0, -21), true, false);
            }
            draw.DrawGeometry(Cream, Detail, page);
            if (w > 28)
            {
                draw.DrawGeometry(null, Fine, Curve(P(7,-12), P(16,-16), P(w-22,-13), P(w-12,-16)));
                draw.DrawGeometry(null, Fine, Curve(P(6,-2), P(17,-6), P(w-26,-3), P(w-16,-6)));
                draw.DrawGeometry(null, Fine, Curve(P(6,8), P(21,3), P(w-24,9), P(w-12,5)));
                draw.DrawGeometry(null, Fine, Curve(P(8,17), P(17,14), P(w-32,16), P(w-26,13)));
            }
            draw.Pop();
        }

        private static Geometry Curve(Point a, Point b, Point c, Point d)
        {
            var path = new StreamGeometry();
            using (StreamGeometryContext p = path.Open()) { p.BeginFigure(a, false, false); p.BezierTo(b, c, d, true, false); }
            return path;
        }

        private static Geometry Path(string outline)
        {
            Geometry g = Geometry.Parse(outline);
            g.Freeze();
            return g;
        }

        private static Brush ColorBrush(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }

        private static Pen Stroke(Brush brush, double width)
        {
            var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }
    }
}
