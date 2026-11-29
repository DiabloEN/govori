#!/usr/bin/env python3
"""Mechanical Canvas port of CassetteFilm.cs. Geometry, poses and timings stay upstream-owned.
Run after changing the Windows animation. Small explicit substitutions implement C# vector math.
"""
import re
from pathlib import Path
root = Path(__file__).resolve().parents[2]
src = (root / 'CassetteFilm.cs').read_text()
out = ['// Generated from ../../CassetteFilm.cs; regenerate with scripts/port-cassette.py.\n(() => {\n']
out.append((root / 'macos/Resources/canvas-compat.js').read_text())
out.append('const Frames=52, Fps=12, StrokeFrames=12, LineReturnFrames=7, PageReturnFrames=10, FramesPerWrittenLine=19, LinesPerPage=3, RecordingFrames=60, WritingStartX=235, WritingWidth=42, WhistlePhrase=4.65;\nlet frame=-1, recordingFrame=-1, stageLeft=0, stageRight=390, idleGaze=P(0,0), idleLean=0, idleWhistle=-1;\n')
for name, val in re.findall(r'private static readonly Brush (\w+) = ColorBrush\("([^"]+)"\);',src):
    out.append(f'const {name} = "{val}";\n')
for name, val in re.findall(r'private static readonly Pen (\w+) = Stroke\((.+)\);',src):
    out.append(f'const {name} = Stroke({val});\n')
for name, val in re.findall(r'private static readonly Geometry (\w+) = Path\("([^"]+)"\);',src):
    out.append(f'const {name} = Path("{val}");\n')
out.append('const Face = Object.fromEntries("Listen Narrow Wide Grit Blink Grin Whistle".split(" ").map(x=>[x,x])); const Glove=Object.fromEntries("Open Closed Palm".split(" ").map(x=>[x,x]));\n')
out.append('class Pose { constructor(Frame, Body, Angle, Width, Height, Expression, Left, LeftHand, Right, RightHand, LeftFoot, RightFoot, Paper, PaperWidth, PaperAngle) {Object.assign(this,{Frame,Body,Angle,Width,Height,Expression,Left,LeftHand,Right,RightHand,LeftFoot,RightFoot,Paper,PaperWidth,PaperAngle});}}\nclass WhistleCue { constructor(Shape,Start,Lifetime,Distance,Rise,Size){Object.assign(this,{Shape,Start,Lifetime,Distance,Rise,Size});}}\n')
keys = re.search(r'Pose\[\] Keys = \{(.*?)\n        \};',src,re.S).group(1)
cues = re.search(r'WhistleCue\[\] WhistleCues =\s*\{(.*?)\n        \};',src,re.S).group(1)
out.append('const Keys=['+keys+'];\nconst WhistleCues=['+cues+'];\n')
names = ['Key','DrawFrame','DrawRecording','WritingPoint','DrawNotebook','DrawNotebookInk','DrawWritingFace','DrawWritingMouth','Ease','DrawWritingEye','DrawIdle','DrawHipArm','DrawHipGlove','FloatNote','Sample','MakeBackdrop','Background','Limb','DrawTranscriptionShoe','DrawLegAndShoe','HandTransform','DrawHand','DrawBody','DrawFace','Eye','DrawTape','DrawPaper','Curve']
for name in names:
    m = re.search(r'private (?:static )?\w+ '+name+r'\((.*?)\)\s*\{',src,re.S)
    assert m, name
    start=m.end(); depth=1; i=start
    while depth:
        if src[i]=='{':depth+=1
        if src[i]=='}':depth-=1
        i+=1
    args=re.sub(r'\b(?:WhistleCue|DrawingContext|Point|Vector|Pose|Pen|Matrix|Glove|Face|Geometry|int|double|bool)\s+','',m.group(1))
    body=src[start:i-1]
    if name=='MakeBackdrop':
        body=body.replace('var image = new DrawingGroup();','').replace('using (DrawingContext draw = image.Open())','').replace('image.Freeze();','').replace('return image;','')
        args='draw'
    body=re.sub(r'using \((?:var|StreamGeometryContext) (\w+) = (.*?)\)\s*\{',r'{ let \1 = \2;',body)
    body=body.replace('draw.DrawDrawing(StageBackdrop);','MakeBackdrop(draw);')
    body=re.sub(r'foreach \(WhistleCue (\w+) in (\w+)\)',r'for (const \1 of \2)',body)
    body=re.sub(r'\b(?:const )?(?:var|double|int|bool|Point|Vector|Pose|Matrix|Geometry)\s+(?=[a-zA-Z_]\w*\s*(?:=|;|,))','let ',body)
    body=re.sub(r'\(double\)','',body)
    body=re.sub(r'\(int\)(Math\.Ceiling\([^;]+\))',r'Math.floor(\1)',body)
    body=body.replace('Math.PI','Math.PI')
    for a,b in [('Max','max'),('Min','min'),('Abs','abs'),('Sin','sin'),('Cos','cos'),('Ceiling','ceil')]: body=body.replace('Math.'+a,'Math.'+b)
    body=body.replace('new Vector(', 'P(')
    replacements={
      'tick / FramesPerWrittenLine':'Math.floor(tick / FramesPerWrittenLine)',
      'page - P(0, lift)':'sub(page, P(0, lift))',
      'body.Transform(P(-43, 43)) + P(0, 5)':'add(body.Transform(P(-43, 43)), P(0, 5))',
      'body.Transform(P(39, 42)) + P(0, 5)':'add(body.Transform(P(39, 42)), P(0, 5))',
      'helper + P(-15.5, -9)':'add(helper, P(-15.5, -9))',
      'rightShoulder + P(17 + .14 * (wrist.X - 238), 35 + .22 * (wrist.Y - 156))':'add(rightShoulder, P(17 + .14 * (wrist.X - 238), 35 + .22 * (wrist.Y - 156)))',
      'rightShoulder + P(22, 3)':'add(rightShoulder, P(22, 3))',
      'elbow - elbowTangent * 14':'sub(elbow, mul(elbowTangent, 14))',
      'elbow + elbowTangent * 15':'add(elbow, mul(elbowTangent, 15))',
      'wrist + P(15, 4)':'add(wrist, P(15, 4))',
      'page - center':'sub(page, center)',
      'leftHip + P(bend, 25)':'add(leftHip, P(bend, 25))',
      'rightHip + P(-bend, 25)':'add(rightHip, P(-bend, 25))',
    }
    for a,b in replacements.items():body=body.replace(a,b)
    out.append(f'function {name}({args}) {{ {body}\n}}\n')
out.append('''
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
''')
(root / 'macos/Resources/cassette.js').write_text('\n'.join(line.rstrip() for line in ''.join(out).splitlines())+'\n')
print(f'Ported {len(names)} drawing/helper functions and original geometry/keyframes from CassetteFilm.cs')
