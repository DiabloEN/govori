// Runs every upstream pose with finite-coordinate and balanced-transform assertions.
const vm=require('node:vm'),fs=require('node:fs'),assert=require('node:assert/strict');
class Matrix {
 constructor(a=1,b=0,c=0,d=1,e=0,f=0){Object.assign(this,{a,b,c,d,e,f});}
 multiply(n){return new Matrix(this.a*n.a+this.c*n.b,this.b*n.a+this.d*n.b,this.a*n.c+this.c*n.d,this.b*n.c+this.d*n.d,this.a*n.e+this.c*n.f+this.e,this.b*n.e+this.d*n.f+this.f);}
 scale(x,y){return this.multiply(new Matrix(x,0,0,y));} translate(x,y){return this.multiply(new Matrix(1,0,0,1,x,y));}
 rotate(deg){const a=deg*Math.PI/180;return this.multiply(new Matrix(Math.cos(a),Math.sin(a),-Math.sin(a),Math.cos(a)));}
 transformPoint({x,y}){return{x:this.a*x+this.c*y+this.e,y:this.b*x+this.d*y+this.f};}
 inverse(){const det=this.a*this.d-this.b*this.c;return new Matrix(this.d/det,-this.b/det,-this.c/det,this.a/det,(this.c*this.f-this.d*this.e)/det,(this.b*this.e-this.a*this.f)/det);}
}
const finite=(...v)=>v.forEach(n=>assert(Number.isFinite(n),`non-finite drawing coordinate ${n}`));
class Path{moveTo(...v){finite(...v)}lineTo(...v){finite(...v)}bezierCurveTo(...v){finite(...v)}quadraticCurveTo(...v){finite(...v)}ellipse(...v){finite(...v)}closePath(){}}
let depth=0,draws=0;
const ctx={save(){depth++},restore(){assert(depth>0);depth--},transform:finite,setTransform:finite,clearRect:finite,fill(){draws++},stroke(){draws++},clip(){},globalAlpha:1};
const canvas={width:780,height:510,getContext:()=>ctx,getBoundingClientRect:()=>({width:390,height:255,left:0,top:0})};
let render;
const sandbox={Path2D:Path,DOMMatrix:Matrix,document:{getElementById:()=>canvas,addEventListener(){},querySelectorAll:()=>[],hidden:false},window:{},performance:{now:()=>0},devicePixelRatio:2,matchMedia:()=>({matches:false}),requestAnimationFrame:fn=>render=fn,Math};
vm.createContext(sandbox);vm.runInContext(fs.readFileSync('macos/Resources/cassette.js','utf8'),sandbox);
for(const [mode,count]of [['transcribing',52],['recording',60],['idle',1]])for(let i=0;i<count;i++){sandbox.window.drawCassetteFrame(mode,i);assert.equal(depth,0,`${mode} frame ${i} transform balance`);}
for(const mode of ['idle','transcribing','recording','paused','recording','idle']){sandbox.window.setCassetteState(mode);for(let t=0;t<12000;t+=41)render(t);}
assert(draws>10000);console.log(`PASS all 113 frames, idle whistle, state transitions and matrix stack (${draws} draw calls)`);
