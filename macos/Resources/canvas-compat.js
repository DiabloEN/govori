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
