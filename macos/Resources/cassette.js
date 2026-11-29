// Generated from ../../CassetteFilm.cs; regenerate with scripts/port-cassette.py.
(() => {
// WPF drawing semantics on Canvas. Matrix operations append in WPF row-vector order.
function P(X,Y){return {X,Y,get Length(){return Math.hypot(X,Y);}};}
function add(a,b){return P(a.X+b.X,a.Y+b.Y);} function sub(a,b){return P(a.X-b.X,a.Y-b.Y);} function mul(a,b){return P(a.X*b,a.Y*b);}
function Mix(a,b,t){return typeof a==='number'?a+(b-a)*t:P(Mix(a.X,b.X,t),Mix(a.Y,b.Y,t));}
function ColorBrush(c){return c;} function Stroke(color,width){return {color,width};} function Path(s){return new Path2D(s);}
class Matrix {
 constructor(m=new DOMMatrix()){this.m=m;}
 static get Identity(){return new Matrix();}
 Scale(x,y){this.m=new DOMMatrix().scale(x,y).multiply(this.m);}
 Rotate(a){this.m=new DOMMatrix().rotate(a).multiply(this.m);}
 RotateAt(a,x,y){this.m=new DOMMatrix().translate(x,y).rotate(a).translate(-x,-y).multiply(this.m);}
 Translate(x,y){this.m=new DOMMatrix().translate(x,y).multiply(this.m);}
 Transform(p){const r=this.m.transformPoint({x:p.X,y:p.Y});return P(r.x,r.y);}
 Invert(){this.m=this.m.inverse();}
}
class MatrixTransform {constructor(m){this.m=m.m;}}
class TranslateTransform {constructor(x,y){this.m=new DOMMatrix().translate(x,y);}}
class ScaleTransform {constructor(x,y,cx=0,cy=0){this.m=new DOMMatrix().translate(cx,cy).scale(x,y).translate(-cx,-cy);}}
class StreamGeometry extends Path2D {
 Open(){return this;}
 BeginFigure(p,filled,closed){this.moveTo(p.X,p.Y);this.closed=closed;}
 LineTo(p){this.lineTo(p.X,p.Y);}
 BezierTo(a,b,c){this.bezierCurveTo(a.X,a.Y,b.X,b.Y,c.X,c.Y);}
 QuadraticBezierTo(a,b){this.quadraticCurveTo(a.X,a.Y,b.X,b.Y);}
}
class DrawingContext {
 constructor(ctx){this.c=ctx;}
 DrawGeometry(fill,pen,path){const c=this.c;if(path.closed){path.closePath();path.closed=false;}if(fill){c.fillStyle=fill;c.fill(path);}if(pen){c.strokeStyle=pen.color;c.lineWidth=pen.width;c.lineCap='round';c.lineJoin='round';c.stroke(path);}}
 DrawEllipse(fill,pen,p,rx,ry){const path=new Path2D();path.ellipse(p.X,p.Y,rx,ry,0,0,Math.PI*2);this.DrawGeometry(fill,pen,path);}
 DrawLine(pen,a,b){const p=new Path2D();p.moveTo(a.X,a.Y);p.lineTo(b.X,b.Y);this.DrawGeometry(null,pen,p);}
 PushTransform(t){this.c.save();const m=t.m;this.c.transform(m.a,m.b,m.c,m.d,m.e,m.f);}
 PushOpacity(a){this.c.save();this.c.globalAlpha*=a;}
 PushClip(p){this.c.save();this.c.clip(p);}
 Pop(){this.c.restore();}
}
const Frames=52, Fps=12, StrokeFrames=12, LineReturnFrames=7, PageReturnFrames=10, FramesPerWrittenLine=19, LinesPerPage=3, RecordingFrames=60, WritingStartX=235, WritingWidth=42, WhistlePhrase=4.65;
let frame=-1, recordingFrame=-1, stageLeft=0, stageRight=390, idleGaze=P(0,0), idleLean=0, idleWhistle=-1;
const Ink = "#181715";
const Cream = "#FFF4DB";
const Pink = "#E978A0";
const DarkPink = "#B84D70";
const Lime = "#DAF85A";
const Sole = "#B96549";
const ShoeToeColor = "#C77755";
const Disc = "#F3DEAE";
const DiscLines = "#B39368";
const Floor = "#554467";
const DeskWood = "#DCA374";
const ChairPaint = "#8A73B9";
const Fine = Stroke(Ink, 2);
const Detail = Stroke(Ink, 3.2);
const Outline = Stroke(Ink, 5);
const Arm = Stroke(Ink, 9.5);
const DeskSleeve = Stroke(ColorBrush("#282129"), 6.1);
const Leg = Stroke(Ink, 11);
const TapeEdge = Stroke(Ink, 11);
const TapeFill = Stroke(Lime, 5);
const Highlight = Stroke(Cream, 2.4);
const Rays = Stroke(DiscLines, 1.3);
const Housing = Path("M-72,-53 Q-33,-57 65,-57 C78,-57 84,-50 84,-38 L87,35 Q87,50 74,53 L-70,57 Q-86,57 -87,43 L-90,-34 Q-91,-50 -72,-53 Z");
const Panel = Path("M-76,-32 L69,-39 L73,29 L-73,38 Z");
const Label = Path("M-74,-29 L67,-36 L68,-22 L-74,-16 Z");
const Access = Path("M-52,42 L49,36 L55,53 L-59,56 Z");
const Seams = Path("M-79,-40 Q-76,-47 -65,-47 L-31,-49 M57,-50 Q70,-53 75,-43");
const OpenGlove = Path("M-11,8 C-21,4 -18,-4 -12,-3 L-6,0 C-11,-8 -11,-15 -6,-17 C-1,-18 1,-8 2,-5 C3,-11 7,-22 12,-19 C16,-17 12,-8 11,-4 C17,-10 23,-10 24,-5 C24,-1 19,4 16,8 Q14,20 2,19 Q-7,19 -11,8 Z");
const ClosedGlove = Path("M-14,6 Q-20,1 -14,-6 Q-11,-12 -5,-11 Q0,-17 6,-12 Q13,-15 18,-8 Q24,-1 19,6 Q17,13 9,15 L-2,17 Q-11,16 -14,6 Z");
const PalmGlove = Path("M-13,9 C-20,7 -20,-1 -13,-3 L-8,-2 Q-7,-15 -2,-16 Q5,-16 3,-6 Q9,-19 14,-15 Q18,-12 13,-3 Q22,-10 25,-4 Q26,1 19,7 L16,12 Q12,21 2,20 Q-7,20 -13,9 Z");
const HipGlove = Path("M-11,-7 Q-13,-13 -7,-15 Q1,-17 4,-10 L9,-11 Q14,-10 14,-5 Q19,-2 17,3 Q17,9 11,12 Q3,16 -6,13 Q-14,10 -14,1 Q-14,-4 -11,-7 Z");
const HipCreases = Path("M-8,-6 Q-6,-7.5 -2,-7.5 M-9,0 Q-7,-1.1 -4,-1 M-7,6 Q-5,4.8 -2.5,4.8");
const RestingGlove = Path("M-15,-5 L-18,-8 Q-20,-10 -17,-13 Q-15,-14 -12,-12 L-9,-10 C-5,-12 -1,-11 2,-10 C8,-9 13,-5 15,-1 C17,3 15,5 12,5 Q10,5 9,4 C9,8 5,9 2,6 C1,10 -3,10 -5,7 Q-7,5 -8,2 C-12,1 -14,-1 -15,-5 Z");
const RestingFingers = Path("M9,4 Q8,0 4,-2 M2,6 Q1,2 -3,0 M-9,-10 Q-13,-8 -15,-5");
const WritingGlove = Path("M14,-6 C10,-12 3,-12 -3,-9 C-8,-7 -12,-2 -12,2 C-12,5 -9,7 -6,5 C-6,9 -2,10 1,8 C3,11 7,10 10,7 Q13,5 15,1 L18,0 Q21,-2 19,-6 Q18,-9 14,-6 Z");
const WritingFingers = Path("M-6,5 C-6,2 -3,-2 0,-3 M1,8 Q0,5 3,2 M14,-6 Q17,-3 15,1");
const TranscriptionShoe = Path("M-13,-9 Q-6,-13 4,-7 Q9,-6 12,-9 C23,-12 35,-5 35,5 Q35,14 25,16 C11,21 -13,16 -18,10 Q-23,3 -13,-9 Z");
const TranscriptionShoeBottom = Path("M-18,5 C-4,13 18,15 35,6 Q34,15 26,17 C10,21 -13,17 -18,10 Z");
const TranscriptionShoeMarks = Path("M1,-6 L6,-2 M8,-7 L13,-3");
const Shoe = Path("M-16,4 Q-18,-5 -13,-10 Q-6,-14 6,-9 C13,-16 27,-15 34,-7 C42,2 39,11 32,15 Q23,20 6,17 Q-3,16 -12,13 Q-18,11 -16,4 Z");
const ShoeBottom = Path("M-16,6 Q-6,11 6,12 Q25,17 37,8 Q35,15 27,17 Q16,20 6,17 Q-5,16 -12,13 Q-17,11 -16,6 Z");
const ShoeCollar = Path("M-13,-10 Q-16,-15 -10,-18 Q-3,-22 5,-17 Q12,-14 9,-10 Q5,-5 -4,-6 Q-10,-6 -13,-10 Z");
const ShoeOpening = Path("M-10,-13 Q-5,-18 2,-16 Q8,-14 6,-12 Q2,-9 -5,-10 Q-10,-10 -10,-13 Z");
const ShoeFrontRim = Path("M-13,-13 Q-11,-10 -5,-9 Q4,-8 10,-13 Q10,-10 8,-8 Q3,-5 -5,-6 Q-11,-7 -13,-10 Z");
const ShoeFrontEdge = Path("M-13,-13 Q-11,-10 -5,-9 Q4,-8 10,-13");
const ShoeToe = Path("M7,-9 C15,-15 27,-14 33,-7 Q39,-1 37,8 Q23,16 12,11 Q8,7 7,-9 Z");
const ShoeToeSeam = Path("M7,-9 C6,-4 8,5 12,11");
const EyeOpen = Path("M-8,-19 C3,-22 12,-13 15,-2 C20,9 14,20 6,22 C-5,25 -14,17 -16,5 C-19,-6 -17,-15 -8,-19 Z");
const EyeNarrow = Path("M-15,-13 Q0,-13 16,2 C17,11 13,18 6,20 C-7,23 -17,13 -17,1 Z");
const Pupil = Path("M-2,-12 C4,-13 8,-6 8,1 C8,7 5,12 1,12 C-5,13 -8,7 -8,2 L0,0 L-7,-5 Q-6,-11 -2,-12 Z");
const BrowsOpen = Path("M-51,-29 Q-44,-42 -23,-35 L-13,-27 Q-34,-32 -49,-25 Z M-3,-31 Q13,-47 31,-39 L37,-34 Q18,-35 1,-25 Z");
const BrowsNarrow = Path("M-49,-28 Q-35,-31 -10,-14 L-17,-12 Q-39,-22 -49,-22 Z M2,-16 Q17,-32 37,-33 L41,-27 Q24,-25 9,-13 Z");
const Grin = Path("M-45,13 C-22,26 15,27 48,8 C40,37 17,44 -6,41 C-24,38 -40,25 -45,13 Z");
const GrinTeeth = Path("M-42,15 C-16,28 15,24 44,11 L36,25 C14,39 -21,38 -37,25 Z");
const GrinLines = Path("M-25,22 L-23,31 M-8,25 L-7,34 M10,24 L11,34 M26,20 L28,30");
const GrinTongue = Path("M-15,36 Q1,31 19,37 Q1,42 -15,36 Z");
const Grit = Path("M-32,25 Q-7,18 23,22 Q36,24 31,34 Q10,41 -17,35 Q-29,34 -32,25 Z");
const GritLines = Path("M-26,29 Q0,31 28,28 M-12,22 L-12,35 M5,22 L5,37 M21,23 L21,35");
const WhistleMouth = Path("M-2,27 C-1,21 5,17 12,18 C19,18 22,22 20,28 C18,34 10,37 4,35 Q-2,34 -2,27 Z");
const WhistleCheeks = Path("M-20,23 Q-14,25 -10,23 M25,20 Q29,18 32,14");
const FirstNote = Path("M0,17 V1 L13,-2 V13 C13,17 10,19 7,18 C3,18 4,12 10,12 V4 L3,5 V17 C3,21 0,23 -3,22 C-7,22 -5,17 0,17 Z");
const SecondNote = Path("M0,13 V0 L9,-2 V2 L3,4 V13 C3,17 0,19 -3,18 C-6,17 -5,13 0,13 Z");
const PaperBurst = Path("M318,41 L329,50 M340,34 L344,47 M362,44 L356,54");
const CatchBurst = Path("M47,74 L54,93 M30,97 L44,104 M37,129 L45,123");
const SnapBurst = Path("M110,38 L122,49 M128,28 L135,42 M226,29 L221,41");
const ChairBack = Path("M105,129 Q112,124 136,127 L144,178 L112,187 Z");
const DeskLegs = Path("M70,204 H83 L75,231 H62 Z M279,204 H292 L300,231 H287 Z");
const DeskTop = Path("M88,169 L273,169 L313,197 H54 Z");
const DeskFront = Path("M54,197 H313 V207 H54 Z");
const DeskGrain = Path("M66,202 H111 M250,202 H299 M71,187 H111 M265,185 H291");
const Notebook = Path("M184,172 Q155,166 132,171 L116,191 Q153,188 184,196 Q215,188 252,191 L236,171 Q213,166 184,172 Z");
const NotebookSpine = Path("M184,172 L184,196");
const WritingBlink = Path("M-41,5 Q-26,12 -10,5 M1,2 Q17,10 32,2");
const Pencil = Path("M0,0 L0,-9 L15,-47 Q19,-51 23,-44 L9,-5 Z");
const PencilPoint = Path("M0,0 L0,-9 L9,-5 Z");
const PencilEraser = Path("M14,-43 L15,-47 Q20,-52 23,-44 L21,-40 Z");
const WritingEye = Path("M-15,-11 Q-3,-15 12,-10 C17,-4 18,8 13,17 Q7,27 -5,24 Q-18,20 -18,5 Q-19,-4 -15,-11 Z");
const WritingLeftBrow = Path("M-48,-24 Q-36,-35 -25,-29 L-11,-21 Q-31,-27 -47,-20 Z");
const WritingRightBrow = Path("M-2,-23 Q13,-34 28,-31 L36,-26 Q17,-28 1,-19 Z");
const Face = Object.fromEntries("Listen Narrow Wide Grit Blink Grin Whistle".split(" ").map(x=>[x,x])); const Glove=Object.fromEntries("Open Closed Palm".split(" ").map(x=>[x,x]));
class Pose { constructor(Frame, Body, Angle, Width, Height, Expression, Left, LeftHand, Right, RightHand, LeftFoot, RightFoot, Paper, PaperWidth, PaperAngle) {Object.assign(this,{Frame,Body,Angle,Width,Height,Expression,Left,LeftHand,Right,RightHand,LeftFoot,RightFoot,Paper,PaperWidth,PaperAngle});}}
class WhistleCue { constructor(Shape,Start,Lifetime,Distance,Rise,Size){Object.assign(this,{Shape,Start,Lifetime,Distance,Rise,Size});}}
const Keys=[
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
            Key(52, 198,117,-5,1,1,Face.Listen, 97,93,Glove.Palm, 291,144,Glove.Closed, 148,219,245,219)];
const WhistleCues=[
            new WhistleCue(FirstNote, .04, .87, 101, 65, 1.08),
            new WhistleCue(SecondNote, .31, .76, 78, 90, .90),
            new WhistleCue(SecondNote, 1.20, .95, 110, 80, 1.03),
            new WhistleCue(FirstNote, 1.86, .84, 117, 56, 1.02),
            new WhistleCue(SecondNote, 2.09, .80, 80, 85, .92),
            new WhistleCue(FirstNote, 3.07, 1.04, 107, 71, 1.13),
            new WhistleCue(SecondNote, 3.59, .95, 111, 64, .88),
            new WhistleCue(FirstNote, 3.91, .82, 92, 91, .97)];
function Key(f, x, y, angle, w, h, face,
            lx, ly, l, rx, ry, r,
            fx, fy, gx, gy, px = 0, py = 0, pw = 0, pa = 0) {
            return new Pose(f, P(x, y), angle, w, h, face, P(lx, ly), l, P(rx, ry), r,
                P(fx, fy), P(gx, gy), P(px, py), pw, pa);

}
function DrawFrame(draw) {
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

            let tick = frame;
            let pose = Sample(tick);
            let matrix = Matrix.Identity;
            matrix.Scale(pose.Width, pose.Height);
            matrix.Rotate(pose.Angle);
            matrix.Translate(pose.Body.X, pose.Body.Y);

            draw.DrawEllipse(Floor, null, P(195, 233), tick == 23 ? 67 : 113, tick == 23 ? 4 : 9);
            if (tick >= 25 && tick <= 33) DrawPaper(draw, pose);
            Limb(draw, Leg, matrix.Transform(P(-43, 44)), pose.LeftFoot, -23, -22);
            Limb(draw, Leg, matrix.Transform(P(43, 41)), pose.RightFoot, 27, -14);
            DrawTranscriptionShoe(draw, pose.LeftFoot, true, tick == 23 ? -34 : -6);
            DrawTranscriptionShoe(draw, pose.RightFoot, false, tick == 23 ? 29 : 5);
            let leftHand = HandTransform(pose.Left, true, tick < 9 ? -28 : -12);
            DrawTape(draw, tick, leftHand);
            Limb(draw, Arm, matrix.Transform(P(-77, -5)), pose.Left, -35, (tick <= 6 || tick == 23) ? 8 : 19);
            Limb(draw, Arm, matrix.Transform(P(73, -12)), pose.Right, 37, 19);
            draw.PushTransform(new MatrixTransform(matrix));
            DrawBody(draw);
            DrawFace(draw, pose.Expression, P(tick >= 26 && tick <= 46 ? 8 : -8, 0));
            draw.Pop();
            if (tick >= 34 && tick < 50)
            {
                let exit = Math.max(0, (tick - 42) / 8.0);
                DrawPaper(draw, pose, Math.max(0, stageRight - 390) * exit);
            }
            DrawHand(draw, leftHand, pose.LeftHand);
            DrawHand(draw, HandTransform(pose.Right, false, tick >= 33 && tick <= 43 ? -22 : 9), pose.RightHand);
            if (tick >= 10 && tick <= 13) draw.DrawGeometry(null, Detail, CatchBurst);
            if (tick == 23 || tick == 24) draw.DrawGeometry(null, Detail, SnapBurst);
            if (tick >= 34 && tick <= 37) draw.DrawGeometry(null, Detail, PaperBurst);

}
function DrawRecording(draw, tick) {
            let line = Math.min(Math.floor(tick / FramesPerWrittenLine), LinesPerPage - 1);
            let beat = tick - line * FramesPerWrittenLine;
            let lastLine = line == LinesPerPage - 1;
            let progress = Ease(0, 1, Math.min(1, beat / StrokeFrames));
            let returnFrames = lastLine ? PageReturnFrames : LineReturnFrames;
            let turn = Math.max(0, beat - StrokeFrames) / returnFrames;
            let travel = Ease(0, 1, turn);
            let arc = Math.sin(turn * Math.PI);
            let lift = 12 * arc * arc;
            let page = Mix(WritingPoint(line, progress), WritingPoint((line + 1) % LinesPerPage, 0), travel);
            let tip = sub(page, P(0, lift));
            let sweep = (page.X - (WritingStartX - WritingWidth)) / WritingWidth;
            let pencilAngle = (.5 - sweep) * 36 - .4 * lift;
            let pencil = Matrix.Identity;
            pencil.Rotate(pencilAngle);
            pencil.Translate(tip.X, tip.Y);
            let writer = pencil.Transform(P(8, -18));
            let helper = P(138, 178);
            let grip = Matrix.Identity;
            grip.Rotate(pencilAngle * .55 - 4 + .35 * lift);
            grip.Translate(writer.X, writer.Y);
            let gripTransform = new MatrixTransform(grip);
            let nod = 1.1 * Math.sin(2 * Math.PI * LinesPerPage * tick / RecordingFrames);
            let body = Matrix.Identity;
            body.Scale(.91, .90);
            body.Rotate(-6 + 1.8 * sweep);
            body.Translate(180 + 3 * sweep, 108 + nod);

            draw.DrawEllipse(Floor, null, P(194, 233), 134, 9);
            draw.DrawGeometry(ChairPaint, Detail, ChairBack);
            draw.DrawLine(Arm, P(116, 179), P(111, 225));
            draw.DrawLine(Arm, P(146, 181), P(160, 224));
            draw.DrawLine(Arm, P(114, 185), P(182, 185));
            DrawLegAndShoe(draw, add(body.Transform(P(-43, 43)), P(0, 5)), P(111, 185), P(151, 221), true, -10);
            DrawLegAndShoe(draw, add(body.Transform(P(39, 42)), P(0, 5)), P(186, 187), P(211, 223), false, 6);

            draw.DrawGeometry(Sole, Detail, DeskLegs);
            draw.DrawGeometry(DeskWood, Detail, DeskTop);
            draw.DrawGeometry(Sole, Detail, DeskFront);
            draw.DrawGeometry(null, Fine, DeskGrain);

            let shoulderHeight = 3;
            let restingWrist = add(helper, P(-15.5, -9));
            let leftShoulder = body.Transform(P(-82, shoulderHeight));
            draw.DrawGeometry(null, DeskSleeve, Curve(leftShoulder, P(89, 124), P(99, 151), restingWrist));

            let rightShoulder = body.Transform(P(82, shoulderHeight));
            let wrist = grip.Transform(P(17, -4));
            let elbow = add(rightShoulder, P(17 + .14 * (wrist.X - 238), 35 + .22 * (wrist.Y - 156)));
            let elbowTangent = P(-.16, 1);
            draw.DrawGeometry(null, DeskSleeve, Curve(rightShoulder, add(rightShoulder, P(22, 3)),
                sub(elbow, mul(elbowTangent, 14)), elbow));
            draw.PushTransform(new MatrixTransform(body));
            DrawBody(draw);
            body.Invert();
            DrawWritingFace(draw, body.Transform(page), tick, progress, travel);
            draw.Pop();

            let inkOpacity = lastLine ? 1 - Ease(.04, .54, turn) : 1;
            DrawNotebook(draw, line, progress, inkOpacity);
            draw.DrawGeometry(null, DeskSleeve, Curve(elbow, add(elbow, mul(elbowTangent, 15)),
                add(wrist, P(15, 4)), wrist));
            draw.PushTransform(new TranslateTransform(helper.X, helper.Y));
            draw.DrawGeometry(Cream, Fine, RestingGlove);
            draw.DrawGeometry(null, Fine, RestingFingers);
            draw.Pop();

            draw.PushTransform(new MatrixTransform(pencil));
            draw.DrawGeometry(Lime, Fine, Pencil);
            draw.DrawGeometry(Ink, null, PencilPoint);
            draw.DrawGeometry(Pink, Fine, PencilEraser);
            draw.Pop();
            draw.PushTransform(gripTransform);
            draw.DrawGeometry(Cream, Fine, WritingGlove);
            draw.DrawGeometry(null, Fine, WritingFingers);

            draw.Pop();

}
function WritingPoint(row, progress) {
            // The writer faces the viewer from across the notebook.
            return P(WritingStartX - WritingWidth * progress, 186.5 - 5.25 * row + .65 * Math.sin(6 * Math.PI * progress));

}
function DrawNotebook(draw, line, progress, inkOpacity) {
            draw.DrawGeometry(Cream, Detail, Notebook);
            draw.DrawGeometry(null, Detail, NotebookSpine);
            if (inkOpacity == 0) return;

            draw.PushOpacity(inkOpacity);
            DrawNotebookInk(draw, line, progress);
            draw.Pop();

}
function DrawNotebookInk(draw, line, progress) {
            let ink = new StreamGeometry();
            { let path = ink.Open();
                for (let row = 0; row <= line; row++)
                {
                    let written = row == line ? progress : 1;
                    if (written == 0) continue;
                    path.BeginFigure(WritingPoint(row, 0), false, false);
                    let segments = Math.floor(Math.ceil(written * 18));
                    for (let segment = 1; segment <= segments; segment++)
                        path.LineTo(WritingPoint(row, Math.min(written, segment / 18.0)), true, true);
                }
            }
            draw.DrawGeometry(null, Fine, ink);

}
function DrawWritingFace(draw, page, tick, progress, travel) {
            let blink = Math.abs(tick - (RecordingFrames - PageReturnFrames / 2));
            if (blink == 0) draw.DrawGeometry(null, Detail, WritingBlink);
            else
            {
                let eyeHeight = blink == 1 ? .66 : 1;
                DrawWritingEye(draw, P(-24, -3), -7, page, eyeHeight);
                DrawWritingEye(draw, P(17, -6), 1, page, eyeHeight);
            }
            let thought = Ease(.55, 1, progress) * (1 - travel);
            draw.DrawGeometry(Ink, null, WritingLeftBrow);
            draw.PushTransform(new TranslateTransform(0, -2.1 * thought));
            draw.DrawGeometry(Ink, null, WritingRightBrow);
            draw.Pop();
            DrawWritingMouth(draw, progress);

}
function DrawWritingMouth(draw, progress) {
            let pressure = Ease(.25, .73, progress) * (1 - Ease(.74, 1, progress));
            draw.DrawGeometry(null, Fine, Curve(P(-13 + 2 * pressure, 26.5),
                P(-4, 26 + pressure), P(5, 29.5 - pressure), P(14 - pressure, 27 + pressure)));

}
function Ease(start, end, at) {
            let amount = Math.max(0, Math.min(1, (at - start) / (end - start)));
            return amount * amount * (3 - 2 * amount);

}
function DrawWritingEye(draw, center, angle, page, height) {
            let direction = sub(page, center);
            let distance = Math.max(50, direction.Length);
            let gaze = P(14 * direction.X / distance, 10.5 + 2 * direction.Y / distance);
            draw.PushTransform(new ScaleTransform(1, height, center.X, center.Y + 8));
            Eye(draw, center.X, center.Y, angle, false, false, false, gaze, WritingEye);
            draw.Pop();

}
function DrawIdle(draw) {
            let whistling = idleWhistle >= 0;
            let dip = whistling ? (1 - Math.cos(idleWhistle * 2 * Math.PI * .82)) / 2 : 0;
            let stance = Keys[0];
            let matrix = Matrix.Identity;
            matrix.RotateAt(idleLean, 0, 43);
            matrix.Translate(stance.Body.X, stance.Body.Y + 3.5 * dip);

            draw.DrawEllipse(Floor, null, P(195, 233), 113, 9);
            let leftHip = matrix.Transform(P(-43, 44));
            let rightHip = matrix.Transform(P(43, 41));
            let bend = 8 - 5 * dip;
            DrawLegAndShoe(draw, leftHip, add(leftHip, P(bend, 25)), stance.LeftFoot, true, -6);
            DrawLegAndShoe(draw, rightHip, add(rightHip, P(-bend, 25)), stance.RightFoot, false, 5);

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
                let lips = matrix.Transform(P(17, 26));
                let beat = idleWhistle % WhistlePhrase;
                for (const cue of WhistleCues)
                {
                    let age = beat - cue.Start;
                    if (age < 0 && idleWhistle >= WhistlePhrase) age += WhistlePhrase;
                    if (age >= 0 && age < cue.Lifetime) FloatNote(draw, lips, cue, age / cue.Lifetime);
                }
            }

}
function DrawHipArm(draw, side, handHeight) {
            draw.DrawGeometry(null, Arm, Curve(P(side * 78, -14), P(side * 122, -9),
                P(side * 122, handHeight - 11), P(side * 103, handHeight - 2)));

}
function DrawHipGlove(draw, left, height, angle) {
            draw.PushTransform(new MatrixTransform(HandTransform(P(left ? -91 : 91, height), left, angle)));
            draw.DrawGeometry(Cream, Detail, HipGlove);
            draw.DrawGeometry(null, Fine, HipCreases);
            draw.Pop();

}
function FloatNote(draw, origin, cue, phase) {
            let size = cue.Size * (.64 + .36 * phase);
            let rise = cue.Rise * phase + 3 * Math.sin(phase * 2 * Math.PI);
            let motion = Matrix.Identity;
            motion.Scale(size, size);
            motion.Translate(origin.X + cue.Distance * phase, origin.Y - rise - 14 * size);
            draw.PushOpacity(Math.sin(Math.PI * phase));
            draw.PushTransform(new MatrixTransform(motion));
            draw.DrawGeometry(Ink, null, cue.Shape);
            draw.Pop();
            draw.Pop();

}
function Sample(tick) {
            let segment = 0;
            while (tick >= Keys[segment + 1].Frame) segment++;
            let a = Keys[segment], b = Keys[segment + 1];
            let t = (tick - a.Frame) / (b.Frame - a.Frame);
            let paper = b.PaperWidth == 0 ? a.Paper : Mix(a.PaperWidth == 0 ? b.Paper : a.Paper, b.Paper, t);
            return new Pose(tick, Mix(a.Body, b.Body, t), Mix(a.Angle, b.Angle, t),
                Mix(a.Width, b.Width, t), Mix(a.Height, b.Height, t), a.Expression,
                Mix(a.Left, b.Left, t), a.LeftHand, Mix(a.Right, b.Right, t), a.RightHand,
                Mix(a.LeftFoot, b.LeftFoot, t), Mix(a.RightFoot, b.RightFoot, t),
                paper, Mix(a.PaperWidth, b.PaperWidth, t), Mix(a.PaperAngle, b.PaperAngle, t));

}
function MakeBackdrop(draw) {


            {
                draw.DrawEllipse(Disc, Detail, P(195, 122), 111, 104);
                for (let i = 0; i < 24; i++)
                {
                    let angle = .262 * i;
                    let x = Math.cos(angle), y = Math.sin(angle);
                    draw.DrawLine(Rays, P(195 + x * 105, 122 + y * 98), P(195 + x * 98, 122 + y * 91));
                }
                draw.DrawGeometry(Lime, Detail, Path("M41,43 L47,57 L63,60 L51,70 L53,86 L39,78 L25,85 L28,70 L17,60 L32,58 Z"));
                draw.DrawGeometry(Cream, Fine, Path("M336,185 L341,197 L353,201 L341,206 L337,218 L331,206 L319,201 L331,197 Z"));
            }



}
function Background(draw, tick) {
            MakeBackdrop(draw);
            if (tick >= 0 && tick < 9)
            {
                let x = tick < 4 ? 10 : 17;
                draw.PushTransform(new TranslateTransform(x, 0));
                draw.DrawGeometry(null, Detail, Path("M-2,105 Q13,101 18,101 M-2,119 L21,118 M0,133 L15,135"));
                draw.Pop();
            }

}
function Limb(draw, pen, start, end, bow, sag) {
            let middle = Mix(start, end, .57);
            draw.DrawGeometry(null, pen, Curve(start, P(start.X + bow, start.Y + sag),
                P(middle.X + bow * .7, end.Y + sag), end));

}
function DrawTranscriptionShoe(draw, foot, left, angle) {
            let matrix = Matrix.Identity;
            if (left) matrix.Scale(-1, 1);
            matrix.Rotate(angle);
            matrix.Translate(foot.X, foot.Y - 5);
            draw.PushTransform(new MatrixTransform(matrix));
            draw.DrawGeometry(Sole, Detail, TranscriptionShoe);
            draw.DrawGeometry(Cream, Fine, TranscriptionShoeBottom);
            draw.DrawGeometry(null, Fine, TranscriptionShoeMarks);
            draw.Pop();

}
function DrawLegAndShoe(draw, hip, bend, foot, left, angle) {
            let matrix = Matrix.Identity;
            if (left) matrix.Scale(-1, 1);
            matrix.Rotate(angle);
            matrix.Translate(foot.X, foot.Y - 5);
            let shoe = new MatrixTransform(matrix);
            draw.PushTransform(shoe);
            draw.DrawGeometry(Sole, Detail, Shoe);
            draw.DrawGeometry(ShoeToeColor, null, ShoeToe);
            draw.DrawGeometry(null, Fine, ShoeToeSeam);
            draw.DrawGeometry(Cream, Fine, ShoeBottom);
            draw.DrawGeometry(Sole, Fine, ShoeCollar);
            draw.DrawGeometry(Ink, null, ShoeOpening);
            draw.Pop();

            let ankle = matrix.Transform(P(-2, -13));
            draw.DrawGeometry(null, Leg, Curve(hip, bend, matrix.Transform(P(-2, -29)), ankle));

            draw.PushTransform(shoe);
            draw.DrawGeometry(Sole, null, ShoeFrontRim);
            draw.DrawGeometry(null, Fine, ShoeFrontEdge);
            draw.Pop();

}
function HandTransform(hand, left, angle) {
            let matrix = Matrix.Identity;
            if (left) matrix.Scale(-1, 1);
            matrix.Rotate(angle);
            matrix.Translate(hand.X, hand.Y);
            return matrix;

}
function DrawHand(draw, hand, action) {
            draw.PushTransform(new MatrixTransform(hand));
            draw.DrawGeometry(Cream, Detail, action == Glove.Palm ? PalmGlove : action == Glove.Open ? OpenGlove : ClosedGlove);
            draw.DrawGeometry(null, Fine, action == Glove.Closed
                ? Path("M-11,0 Q-6,6 2,4 M-3,-9 Q2,-5 2,1 M7,-11 Q12,-6 11,0")
                : Path("M-7,3 Q0,0 5,8 M7,-2 L9,-6"));
            draw.Pop();

}
function DrawBody(draw) {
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
function DrawFace(draw, face, gaze) {
            if (face == Face.Blink)
            {
                draw.DrawGeometry(null, Detail, Path("M-49,-6 Q-35,5 -20,-5 M3,-7 Q20,4 33,-8"));
                draw.DrawGeometry(Cream, Detail, Grit);
                draw.DrawGeometry(null, Fine, GritLines);
                return;
            }

            let narrow = face == Face.Narrow || face == Face.Grit;
            let wide = face == Face.Wide;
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
function Eye(draw, x, y, angle, wide, mirror, narrow,
            gaze, outline = null) {
            let m = Matrix.Identity;
            if (mirror && narrow) m.Scale(-1, 1);
            m.Scale(wide ? 1.12 : 1, wide ? 1.15 : 1);
            m.Rotate(angle);
            m.Translate(x, y);
            draw.PushTransform(new MatrixTransform(m));
            let eye = outline ?? (narrow ? EyeNarrow : EyeOpen);
            draw.DrawGeometry(Cream, Detail, eye);
            draw.PushClip(eye);
            draw.PushTransform(new TranslateTransform(mirror && narrow ? -gaze.X : gaze.X, (narrow ? 5 : 1) + gaze.Y));
            draw.DrawGeometry(Ink, null, Pupil);
            draw.Pop();
            draw.Pop();
            draw.Pop();

}
function DrawTape(draw, tick, hand) {
            if (tick < 5 || tick > 22) return;
            // Meet the fingers at the end of the approach, then stay pinned there during the pull.
            let fingers = P(9, -4);
            let catchHand = tick < 10 ? HandTransform(Sample(10).Left, true, -12) : hand;
            let tip = catchHand.Transform(fingers);
            if (tick < 10)
            {
                let approach = (tick - 5) / 5.0;
                tip = Mix(P(15, 118), tip, approach);
                tip.Y -= Math.sin(approach * Math.PI) * 31;
            }
            let entry = Math.min(-14, stageLeft - 10);
            let tail = tick < 13 ? entry : Math.min(tip.X - 11, Mix(entry, 123, (tick - 13) / 9.0));
            let wave = tick >= 16 ? (22 - tick) * 2.5 : 32;
            let span = tip.X - tail;
            let tailHeight = 135 + wave * .3;
            let ribbon = Curve(P(tail, tailHeight),
                P(tip.X - Math.min(54, span * .78), Math.min(164 + wave, tailHeight + span * .6)),
                P(tip.X - Math.min(31, span * .47), tip.Y - wave * 1.9), tip);
            draw.DrawGeometry(null, TapeEdge, ribbon);
            draw.DrawGeometry(null, TapeFill, ribbon);

}
function DrawPaper(draw, pose, offset = 0) {
            let w = pose.PaperWidth;
            if (w < 4) return;
            let m = Matrix.Identity;
            m.Rotate(pose.PaperAngle);
            m.Translate(pose.Paper.X + offset, pose.Paper.Y);
            draw.PushTransform(new MatrixTransform(m));
            let page = new StreamGeometry();
            { let c = page.Open();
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
function Curve(a, b, c, d) {
            let path = new StreamGeometry();
            { let p = path.Open(); p.BeginFigure(a, false, false); p.BezierTo(b, c, d, true, false); }
            return path;

}

let pointer = null, sinceInput = performance.now(), lastTick=-1, state="idle", stateStart=performance.now(), pausedElapsed=0;
const canvas=document.getElementById("cassette"), ctx=canvas.getContext("2d"), draw=new DrawingContext(ctx);
window.setCassetteState = value => { if(state!==value){ if(value==="paused") pausedElapsed=performance.now()-stateStart; else if(state==="paused" && value==="recording") stateStart=performance.now()-pausedElapsed; else stateStart=performance.now(); state=value; lastTick=-1;} };
document.addEventListener("pointermove", e=>{ const r=canvas.getBoundingClientRect(); const scale=Math.min((r.width-8)/390,(r.height-3)/255);pointer=P((e.clientX-r.left-(r.width-390*scale)/2)/scale,(e.clientY-r.top-(r.height-255*scale)/2)/scale); sinceInput=performance.now(); });
document.addEventListener("pointerleave",()=>{pointer=null;sinceInput=performance.now();});
const reduced=matchMedia("(prefers-reduced-motion: reduce)");
function render(time) {
 requestAnimationFrame(render);
 if(document.hidden) return;
 const tick=Math.floor((state==="paused"?pausedElapsed:time-stateStart)/1000*12); if(state!=="idle" && tick===lastTick) return; lastTick=tick;
 const r=canvas.getBoundingClientRect(), dpr=devicePixelRatio||1;
 if(canvas.width!==Math.round(r.width*dpr)||canvas.height!==Math.round(r.height*dpr)){canvas.width=Math.round(r.width*dpr);canvas.height=Math.round(r.height*dpr);}
 ctx.setTransform(1,0,0,1,0,0);ctx.clearRect(0,0,canvas.width,canvas.height); const scale=Math.min((canvas.width-8*dpr)/390,(canvas.height-3*dpr)/255); const left=(canvas.width-390*scale)/2;ctx.setTransform(scale,0,0,scale,left,(canvas.height-255*scale)/2);stageLeft=-left/scale;stageRight=(canvas.width-left)/scale;
 frame=state==="transcribing" ? tick%Frames:-1;
 recordingFrame=state==="recording" ? tick%RecordingFrames : state==="paused" ? tick%RecordingFrames:-1;
 if(reduced.matches){ frame=-1; recordingFrame=state==="recording"||state==="paused"?12:-1; idleWhistle=-1;idleGaze=P(0,0);idleLean=0; }
 else {
  let direction=sub(pointer||Keys[0].Body,Keys[0].Body);direction=mul(direction,1/Math.max(95,direction.Length));
  idleWhistle=(time-sinceInput)/1000-(pointer?2:0);
  idleLean=idleWhistle<0?5*direction.X:0;
  let m=Matrix.Identity;m.Rotate(-idleLean);const aim=m.Transform(direction);idleGaze=P(8*aim.X,5.5*aim.Y);
 }
 DrawFrame(draw);
 const heights=[5,10,16,27,16,10,21,15,6];document.querySelectorAll('#meter i').forEach((bar,i)=>{bar.style.height=(state==='transcribing'&&!reduced.matches?4+(heights[i]-3)*Math.abs(Math.sin(tick*.61+i*.75)):heights[i])+'px';});
}
// Exposed for deterministic visual QA of every Windows frame.
window.drawCassetteFrame=(mode,tick)=>{frame=mode==='transcribing'?tick%52:-1;recordingFrame=mode==='recording'?tick%60:-1;ctx.clearRect(0,0,390,255);DrawFrame(draw);};
requestAnimationFrame(render);
})();
