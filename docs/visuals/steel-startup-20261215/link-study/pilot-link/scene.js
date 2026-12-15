import * as T from 'three';
import {RoundedBoxGeometry} from 'three/addons/geometries/RoundedBoxGeometry.js';
import {mergeGeometries} from 'three/addons/utils/BufferGeometryUtils.js';
// Local WebXR calibration study. Source geometry: BossAct1_OnMap, Robot_v066_Shield_35m.
const canvas = document.querySelector('#ui'), w=1672,h=940.5;
const x0=w/2;
let ctx=canvas.getContext('2d',{alpha:true});
const tau=2*Math.PI,rad=Math.PI/180;
const {sin,cos,max,min,pow,abs}=Math;
const W='#fffef9',PEARL='#e9e6de',S='#bfbbb3',G='#ffb65b',GO='#ffd490';
const clamp=v=>min(1,max(0,v)), smooth=v=>{v=clamp(v);return v*v*(3-2*v)};
const txtFont='"Noto Sans KR","Malgun Gothic",sans-serif';
const tech='Bahnschrift,"Segoe UI",sans-serif';
let bg=[],clock=0;
const frac=v=>v-Math.floor(v);
function el(tag){return document.createElement(tag)}
function p(x,y,r,a){return [x+r*sin(a*rad),y-r*cos(a*rad)]}
function at(x,y,fn,scale=1,sy=scale,ang=0){ctx.save();ctx.translate(x,y);ctx.rotate(rad*ang);ctx.scale(scale,sy);fn();ctx.restore()}
function alpha(o,fn){ctx.save();ctx.globalAlpha*=clamp(o);fn();ctx.restore()}
function st(c=W,b=1,o=1){ctx.strokeStyle=c;ctx.lineWidth=b;let a=ctx.globalAlpha;ctx.globalAlpha*=o;ctx.stroke();ctx.globalAlpha=a}
function path(pts,c=W,b=1,o=1,fill=false){
 ctx.beginPath(); for(let k=0;k<pts.length;k++)ctx[k?'lineTo':'moveTo'](...pts[k]);
 if(!fill)st(c,b,o);else alpha(o,()=>{ctx.fillStyle=c;ctx.fill()});
}
function pixel(x,y,r,c=W,o=1){ctx.beginPath();ctx.arc(x,y,r,0,tau);alpha(o,()=>{ctx.fillStyle=c;ctx.fill()})}
function arc(r,a,b,c=W,width=1,o=1){ctx.beginPath();ctx.arc(0,0,r,(a-90)*rad,(b-90)*rad);st(c,width,o)}
function line(x,y,xx,yy,c=W,b=1,o=1){path([[x,y],[xx,yy]],c,b,o)}
function label(x,y,s,z,weight=600,c=W,space=0,font=tech,align='center'){
 ctx.font=weight+' '+z+'px '+font;ctx.fillStyle=c;ctx.letterSpacing=space+'px';ctx.textBaseline='middle';ctx.textAlign=align;
 ctx.fillText(s,x+(align==='center'?space*.5:0),y);
}
function glow(x,y,rx,ry,c=W,o=1,angle=0){
 if(o<=0)return;
 at(x,y,()=>{const gr=ctx.createRadialGradient(0,0,0,0,0,1);
 gr.addColorStop(0,c);gr.addColorStop(.3,c+'71');gr.addColorStop(1,c+'00');
 ctx.globalAlpha*=clamp(o);ctx.globalCompositeOperation='lighter';ctx.fillStyle=gr;ctx.fillRect(-1,-1,2,2)},rx,ry,angle);
}
function glint(x,y,c=GO,o=1,r=1,a=0){
 glow(x,y,72*r,13*r,c,.28*o,a);glow(x,y,116*r,1.6*r,c,.8*o,a);glow(x,y,8*r,5*r,W,o,a)
}
function shade(x,y,r,s,o){at(x,y,()=>{let g=ctx.createRadialGradient(0,0,0,0,0,1);
 g.addColorStop(0,'#030405');g.addColorStop(.6,'#0404069a');g.addColorStop(1,'#00000000');
 ctx.fillStyle=g;ctx.globalAlpha*=o;ctx.fillRect(-1,-1,2,2)},r,s)}
function seq(n,f){for(let i=0;i<n;i++)f(i)}
function ticks(r,a,b,n,interval,maj,short,c=W,o=1,stroke=1.3){
 ctx.beginPath();seq(n+1,i=>{let d=a+(b-a)*i/n;ctx.moveTo(...p(0,0,r,d));ctx.lineTo(...p(0,0,r+(i%interval?short:maj),d))});st(c,stroke,o)
}
function beep(phase){
 const t=frac(phase/3.8)*3.8;return t>.65?0:pow(max(0,sin(t*31.4)),2)*(1-t*.9)
}
function canopy(t,act,done){
 // The upper rail and near edges share the same centre as the pilot view.
 const accent=done?W:G;
 const amp=beep(t);
 for(const s of [-1,1])at(x0,53,()=>{
  ctx.beginPath();ctx.moveTo(104,0);ctx.quadraticCurveTo(324,-1,496,-19);ctx.lineTo(527,-43);ctx.lineTo(608,-43);st(S,1.3,.58);
  ctx.beginPath();ctx.moveTo(148,7);ctx.quadraticCurveTo(240,7,389,-5);st(S,1,.53);
  line(100,0,126,-.5,W,2.7,.95);line(409,-11,466,-16,W,2.5,.76);
  at(91,0,()=>arc(3,0,360,W,1.3,.92));
  seq(42,i=>{let q=1-abs((t*33%68)-i)/11;
    let y=-4-i*i*.0054; let z=2+(3+8*max(q,0)+5*amp)*abs(sin(.63*i+t*6)*cos(i*.26-t*2));
    line(123+5*i,y,123+5*i,y-z,i%5?S:W,1.65,.8)
  });
 },s,1);
 label(x0,54,'PILOT LINK',16,500,W,3);
 for (const s of [-1,1])at(x0,0,()=>{
   // Small alignment rails sit far out on the transparent visor.
   path([[590,86],[650,80],[693,115],[710,208]],PEARL,1.25,.35);
   path([[613,84],[649,80],[665,93]],W,2.3,.65);
   at(710,214,()=>arc(3,0,360,W,1.25,.65));
   ctx.beginPath();ctx.moveTo(716,246);ctx.quadraticCurveTo(748,480,712,695);st(S,1.35,.44);
   for(let i=-20;i<=20;i++){
     const x=731-.04*i*i, y=464+i*9;line(x+1,y,x+(i%5?6:14),y-1,S,1.2,i%5?.48:.8)
   }
   path([[701,454],[712,464],[730,464]],W,1.5,.8);
   const phase=frac((t+s*.4)/3.9);
   let ay=248+phase*430,ax=730-.00032*(ay-470)**2;
   line(ax,ay-16,ax,ay+16,W,2.1,.8*sin(phase*Math.PI));glint(ax,ay,W,.57*sin(phase*Math.PI),.6,90);
   path([[710,718],[686,813],[635,865],[584,870]],PEARL,1.3,.44);
   line(663,836,637,862,W,2.2,.76);
 },s,1);
 // Two strokes fill only as a step is acknowledged.
 for (const s of [-1,1])at(x0,151,()=>{
    path([[127,0],[211,0],[235,-8],[274,-8]],S,1.3,.71);
    line(128,0,201,0,s<0||act?accent:S,3.8,s<0||act?1:.42);
    pixel(278,-8,2.3,PEARL,.8);
    if (act||s<0)glint(135+64*frac(t*.55),0,accent,.54,.63)
 },s,1);
 label(x0-44,151,'팔 보정',23,600,PEARL,1,txtFont);
 label(x0+30,151,act?'02':'01',26,600,accent,1);
 label(x0+74,151,'/ 02',17,500,S,1);
}
function trigger(x,y,s,lit,t){
  at(x,y,()=>{
    // Index trigger and grip profile.
    path([[-14,26],[-21,1],[-20,-16],[-12,-25],[5,-25],[16,-18],[19,-10],[17,-4],[10,1],[5,28],[0,32],[-11,31],[-14,26]],W,2.5,.95);
    path([[-19,-8],[-4,-11],[9,-9],[17,-4]],W,1.65,.85);
    path([[-14,-24],[-11,-32],[-1,-32],[1,-26]],W,1.7,.85);
    path([[10,2],[19,-4],[17,9],[11,13],[8,12]],GO,0,1,true);
    let a=lit?1:.55+.45*sin(t*5);
    glow(14,3,23,20,G,.80*a);
    path([[36,-4],[28,3],[36,10]],G,2.8,.88);line(29,3,45,3,G,2,.9)
  },s,1);
}
const $=id=>document.getElementById(id);
const params=new URLSearchParams(location.search),capture=params.has('render');
if(capture)document.body.classList.add('render');
const view=$("view"),renderer=new T.WebGLRenderer({canvas:view,antialias:true,preserveDrawingBuffer:capture,alpha:false,powerPreference:'high-performance'});
const film=params.get('kind')==='movie';
renderer.setSize(film?1280:1600,film?720:900,false);
renderer.xr.enabled=true;
renderer.xr.setReferenceSpaceType('local');
const scene=new T.Scene(),camera=new T.PerspectiveCamera(78,16/9,.017,25);
const V=(...a)=>new T.Vector3(...a),Q=()=>new T.Quaternion();
const facing=Q().setFromAxisAngle(V(1,0,0),-14*rad);
camera.quaternion.copy(facing);
scene.background=new T.Color(0x0c0e10);scene.fog=new T.FogExp2(0x111419,.137);
const group=(parent)=>{let g=new T.Group();parent.add(g);return g};
function obj(g,geo,mat,x=0,y=0,z=0,a=0,b=0,c=0){
 let m=new T.Mesh(geo,mat);m.position.set(x,y,z);m.rotation.set(a,b,c);g.add(m);return m
}
function box(g,m,x,y,z,width,height,length,round=0,a=0,b=0,c=0){
 return obj(g,round?new RoundedBoxGeometry(width,height,length,1,round):new T.BoxGeometry(width,height,length),m,x,y,z,a,b,c)
}
function fuse(g){
 g.updateMatrixWorld(true);let by=new Map();
 for(let m of g.children.slice()){
  if(!m.isMesh) continue;
  let b=m.geometry.index?m.geometry.toNonIndexed():m.geometry;
  b.applyMatrix4(m.matrix);b.deleteAttribute('uv');if(!by.has(m.material))by.set(m.material,[]);
  by.get(m.material).push(b);g.remove(m)
 }
 for(let [mat,items] of by){obj(g,mergeGeometries(items),mat);items.forEach(b=>b.dispose())}
}
const flat=c=>new T.MeshBasicMaterial({color:c}),pale=flat(0xfff2d0),amber=flat(0xffac4d);
// Skin vertices in the pilot's wrist frame. Grip-space is right-handed with -Z forward.
function readPilot(){
 const bytes=Uint8Array.from(atob(ARM_DATA),x=>x.charCodeAt(0)), data=new DataView(bytes.buffer);
 const decoder=new TextDecoder(), pieces=[[],[],[],[]];
 let at=0;
 const u32=()=>{let v=data.getUint32(at,true);at+=4;return v};
 while(at<bytes.length){
  const len=bytes[at++],name=decoder.decode(bytes.subarray(at,at+=len));
  const count=u32(),tri=u32(),buffer=new Float32Array(count*8);
  for(let i=0;i<buffer.length;i++){
   const mirror=i%8===2||i%8===5;
   buffer[i]=data.getFloat32(at,true)*(mirror?-1:1)*(i%8<3?.82:1);
   at+=4
  }
  const geo=new T.BufferGeometry(),v=new T.InterleavedBuffer(buffer,8);
  for(const [k,n,o] of [['position',3,0],['normal',3,3],['uv',2,6]])
    geo.setAttribute(k,new T.InterleavedBufferAttribute(v,n,o));
  const idx=new Uint16Array(tri);
  // Reflection across Z reverses the exported winding.
  for(let j=0;j<tri;j+=3){idx[j]=u32();idx[j+2]=u32();idx[j+1]=u32()}
  geo.setIndex(new T.BufferAttribute(idx,1));
  pieces[(name.includes('Right')?2:0)+(name.endsWith('ForeArm')?1:0)].push(geo.toNonIndexed());
 }
 return pieces.map((parts,index)=>{
  if(parts.length!==(index%2?1:16))throw Error('Robot v066 arm incomplete');
  const g=mergeGeometries(parts),n=g.attributes.position.count,b=new Uint8Array(n*3);
  for(let i=0;i<n;i++)b[i*3+i%3]=1;
  g.setAttribute("corner",new T.BufferAttribute(b,3));
  return g
 })
}
const pilot=readPilot(),mapImage=new Image();
mapImage.src=TEX_URL;
const atlas=new T.Texture(mapImage);
atlas.colorSpace=T.SRGBColorSpace;
atlas.anisotropy=4;
const loaded=mapImage.decode().then(()=>atlas.needsUpdate=true);
const showArmor={value:0},time={value:0};
const depthPass=new T.MeshBasicMaterial({colorWrite:false,depthWrite:true,fog:false});
function hologram(link){
 return new T.ShaderMaterial({
  uniforms:{atlas:{value:atlas},solid:showArmor,tick:time,link},transparent:true,depthWrite:false,
  vertexShader:`
    attribute vec3 corner;
    varying vec3 p,n,v,b;
    varying vec2 tex;
    void main(){
     vec4 eye=modelViewMatrix*vec4(position,1.);
     v=-eye.xyz;p=position;b=corner;
     n=normalize(normalMatrix*normal);
     tex=uv;gl_Position=projectionMatrix*eye;
    }`,
  fragmentShader:`
    varying vec3 p,n,v,b;
    varying vec2 tex;
    uniform sampler2D atlas;
    uniform float solid,link,tick;
    float line(float x,float halfwidth){
     float aa=max(.00001,fwidth(x));
     return 1.-smoothstep(halfwidth,halfwidth+aa,abs(x));
    }
    void main(){
     vec3 N=normalize(n),V=normalize(v),R=reflect(-V,N);
     vec3 paint=texture2D(atlas,tex).rgb;
     float metal=dot(paint,vec3(.25,.65,.10));
     float fres=pow(max(0.,1.-abs(dot(N,V))),2.1);
     float top=.50+.48*N.y;
     float key=smoothstep(.05,.88,R.y);
     float strip=1.-smoothstep(.028,.18,abs(R.y-.57));
     float side=pow(abs(R.x),8.);
     float spec=pow(max(.0,dot(R,normalize(vec3(.24,.81,-.48)))),22.);
     float highlights=.12*key+.45*strip+.83*spec+.12*side;
     vec3 white=vec3(1.,.969,.902);
     vec3 gold=vec3(1.,.445,.097);
     vec3 steel=paint*(.33+1.5*top)+vec3(.018,.019,.022)*top;
     steel+=vec3(.97,.97,1.)*(.17+sqrt(metal))*highlights+white*(fres*.23);
     steel+=gold*(side*.085+.041*max(0.,-N.y));
     steel=steel/(.92+steel*.80);
     vec3 px=b/max(vec3(.0001),fwidth(b));
     float etch=1.-smoothstep(0.,.66,min(min(px.x,px.y),px.z));
     float joint=1.-smoothstep(.65,1.7,min(min(px.x+px.y,px.y+px.z),px.x+px.z));
     float pulse=.19+.81*link;
     float s=p.z-(.37-.59*fract(tick*.42));
     float beam=line(s,.00062);
     float trail=exp(-abs(s)*77.);
     float wrist=line(p.z-.038,.00057);
     float rib=line(p.z-.043,.00015);
     float wash=.5+.5*cos(tick*2.2+32.*p.z);
     vec3 glass=white*(.012+.076*top*top+metal*.56+highlights*(.15+sqrt(metal)*.51));
     glass+=white*(fres*.88+etch*(.063+.094*wash)+joint*.14);
     glass+=mix(white,gold,.36+link*.52)*(beam*.74+.31*trail);
     // Keep the v066 illuminated inlays, warming them on acquisition.
     float inlay=smoothstep(.055,.31,min(paint.b,paint.g)-paint.r);
     glass+=gold*(wrist+.56*rib)*pulse;
     glass=mix(glass,vec3(1.,.465,.097)*(.54+.62*link),inlay);
     float opacity=clamp(.47+fres*.61+.19*metal+.23*etch+.24*joint+.54*beam+.17*trail+wrist*.67+rib*.45,.0,1.);
     opacity+=inlay*.35;
     opacity*=1.-smoothstep(.144,.262,p.z)*.87;
     opacity*=smoothstep(.036,.121,v.z);
     gl_FragColor=vec4(mix(glass,steel,solid),mix(opacity,1.,solid));
     #include <colorspace_fragment>
    }`
 })
}
function pilotPart(geo,mat){
 const root=group(scene);
 // Only the nearest shell emits light, so hidden knuckles do not shine through the palm.
 const back=obj(root,geo,depthPass);back.renderOrder=2;
 obj(root,geo,mat).renderOrder=3;
 return root
}

// A closed maintenance bay. No exterior scene or panorama is used.
const bay=group(scene), wall=flat(0x161a1d),steelGrey=flat(0x222629),slat=flat(0x0a0d0e),seam=flat(0x36393a),floor=flat(0x1a1b1c);
box(bay,wall,0,.2,-4.95,12,6,.2);
box(bay,slat,0,3.2,0,12,.2,12);
box(bay,floor,0,-1.64,0,12,.08,12);
box(bay,slat,0,0,4.9,12,8,.2);
for(let i=-5;i<=5;i++){
 box(bay,slat,0,-1.59,i,10,.004,.017);
 box(bay,slat,i,-1.59,0,.017,.004,10);
 box(bay,slat,0,i*.34,-4.842,7.5,.012,.01);
}
for(let s of [-1,1]){
 box(bay,wall,s*4.1,0,0,.2,6,11);
 box(bay,slat,s*.025,0,-4.8,.04,6,.09);
 for(let j=0;j<4;j++){
   const z=-4.55+j*2.1,x=3.08+.19*j;
   box(bay,slat,s*x,0,z,.43,6,.55);
   box(bay,steelGrey,s*(x-.12),0,z+.16,.12,6,.3);
   box(bay,seam,s*(x-.22),0,z+.2,.014,5,.03);
   box(bay,steelGrey,s*(x-.45),1.45,z,.22,1.7,.48,0,0,0,s*-0.68);
   box(bay,slat,s*(x-.29),-.16,z+.22,.38,.36,.45);
   box(bay,amber,s*(x-.31),-.16,z+.452,.24,.042,.01);
   box(bay,pale,s*(x-.31),-.16,z+.458,.19,.02,.01);
   box(bay,amber,s*(x-.23),.88,z+.223,.028,.20,.026);
   box(bay,amber,s*(x-.23),-1.31,z+.28,.086,.04,.18);
   box(bay,slat,s*(x-.08),-1.27,z,.56,.62,.53);
 }
 for(let i=0;i<5;i++)box(bay,steelGrey,3.85*s,1.2+i*.08,0,.12,.052,10);
 for(let j=0;j<11;j++)box(bay,slat,s*2.08,1.21+j*.049,-4.8,1.4,.023,.05);
 for(let j=0;j<2;j++){
   box(bay,slat,s*(1.82+j*.17),-1.59,0,.075,.009,11);
   box(bay,seam,s*(1.78+j*.17),-1.59,0,.012,.012,11)
 }
 for(let j=0;j<4;j++)box(bay,amber,s*1.82,-1.582,-4+j*1.75,.124,.01,.035);
}
// Recessed ribs around the door and staggered service lights along the two walls.
const darkTrim=flat(0x111416),railGlow=flat(0x674d32),whiteTrim=flat(0x4b4944);
for(let s of [-1,1]){
 for(let i=0;i<3;i++){
  const x=s*(3.4+i*.15),z=-4.1+i*.9;
  box(bay,seam,x,-.14,z,.085,3.9,.09);
  box(bay,slat,x-s*.075,.13,z,.042,4.6,.06);
  for(let j=0;j<6;j++)box(bay,steelGrey,x-s*.08,j*.55-1.36,z+.05,.25,.095,.13);
  for(let j=0;j<3;j++)box(bay,steelGrey,x-s*.12,j*1.45-.8,z+.12,.068,1.6,.08,0,0,0,s*(j%2?.42:-.42));
  box(bay,railGlow,x,1.12,z+.1,.11,.5,.08);
  box(bay,amber,x,1.12,z+.15,.048,.41,.044);
 }
 for(let j=0;j<2;j++)box(bay,darkTrim,s*(2.45+j*.11),.5,-4.73,.066,4.5,.1);
 for(let j=0;j<12;j++)box(bay,steelGrey,3.7*s,-1.15+j*.112,-2.3,.16,.034,3.35);
 for(let i=0;i<5;i++){
  const z=-4.54+i*.67;
  box(bay,slat,2.75*s,-1.58,z,2.1,.023,.034);
  box(bay,i%2?railGlow:whiteTrim,2.61*s,-1.561,z+.068,.24,.01,.044);
 }
}
fuse(bay);
// In stereo, render each indicator on a separate plane at the depth of its controller.
const ringPlanes=[0,1].map(i=>{
 const cv=el("canvas");cv.width=1024;cv.height=576;
 const texture=new T.CanvasTexture(cv);texture.colorSpace=T.SRGBColorSpace;
 texture.minFilter=T.LinearFilter;texture.generateMipmaps=false;
 const m=new T.Mesh(new T.PlaneGeometry(1,1),new T.MeshBasicMaterial({map:texture,transparent:true,depthTest:false,depthWrite:false,fog:false,toneMapped:false}));
 m.renderOrder=109;m.frustumCulled=false;m.visible=false;scene.add(m);
 return {m,texture,board:cv.getContext("2d")}
});
const panelTex=new T.CanvasTexture(canvas);
panelTex.colorSpace=T.SRGBColorSpace;
panelTex.minFilter=T.LinearFilter;panelTex.generateMipmaps=false;
const panel=new T.Mesh(new T.PlaneGeometry(1,1),new T.MeshBasicMaterial({map:panelTex,transparent:true,depthTest:false,depthWrite:false,toneMapped:false,fog:false}));
panel.renderOrder=110;panel.frustumCulled=false;scene.add(panel);
const hands=[-1,1].map((s,i)=>{
 const link={value:0},mat=hologram(link);
 const model=pilotPart(pilot[2*i],mat),fore=pilotPart(pilot[2*i+1],mat);
 const grip=V(-s*.017,.008,-.068);
 return {s,model,fore,link,grip,pos:V(),rot:Q(),ok:false,tracked:true,trigger:false,reach:0,screen:V(),goal:V(),offset:V(),shoulder:V(),msg:'',enter:0}
});
let stage=0,held=false,mode='auto',selected=1,epoch=0,now=0,lockedUntil=0,xr=null,head=V(),basis=Q(),vrStarted=false;
let f=470.25/Math.tan(39*rad),uiRotation=Q(),lastNotice=-5;
const norm=(v)=>v.clone().normalize();
function renderHand(o,t){
 const {s,model,fore,pos,rot}=o;
 model.visible=fore.visible=o.tracked;
 if(!o.tracked)return;
 o.link.value=stage===2?1:o.ok?smooth((t-o.enter)/.32):0;
 model.quaternion.copy(rot);
 const wrist=model.position.copy(o.grip).applyQuaternion(rot).negate().add(pos);
 const outer=wrist.clone().sub(head).applyQuaternion(basis.clone().invert());
 const anchor=V(s*(.365+max(0,(abs(outer.x)-.3)*.42)),min(-.49,outer.y-.125),-.005).applyQuaternion(basis).add(head);
 const direction=anchor.clone().sub(wrist).normalize();
 // Grip and wrist are exact. Only the elbow direction is inferred from the head.
 fore.position.copy(wrist);
 let up=V(0,1,0).applyQuaternion(rot);
 if(Math.abs(up.dot(direction))>.975)up=V(1,0,0).applyQuaternion(rot).cross(direction);
 fore.quaternion.setFromRotationMatrix(new T.Matrix4().lookAt(direction,V(),up));
 fore.scale.z=min(1.1,max(.74,wrist.distanceTo(anchor)/.23));
}
function simulate(o,x,y,depth,roll=0){
 o.pos.set(x*o.s,y,-depth);
 const pitch=.31+clamp((.50-depth)/.32)*.69;
 o.rot.setFromEuler(new T.Euler(pitch,o.s*(.28+(.57-depth)*1.86),o.s*(.03+roll),'YXZ'))
}
function project(p){
 const q=p.clone().sub(head).applyQuaternion(uiRotation.clone().invert());
 let z=max(.04,-q.z);
 return V(x0+f*q.x/z,h/2-f*q.y/z,z)
}
function evaluate(o,t){
 const {s,pos}=o;
 const local=pos.clone().sub(head).applyQuaternion(basis.clone().invert());
 const d=-local.z,side=local.x*s;
 const target=stage===0?V(.21*s,-.207,-.525):V(.137*s,-.122,-.287);
 // First-step guides grow or recede with the player. A nominal visual depth is not an admission test.
 const limit=stage===0?.113:.101;
 let label='',arrow='';
 if(!o.tracked){label='추적 대기'}
 else if(local.y<target.y-limit){label='조금 위로';arrow='↑'}
 else if(local.y>target.y+limit){label='조금 아래로';arrow='↓'}
 else if(side<abs(target.x)-.097){label='바깥으로';arrow=s>0?'→':'←'}
 else if(side>abs(target.x)+.11){label='안쪽으로';arrow=s>0?'←':'→'}
 else if(stage===0 && d<.32){label='앞으로 뻗기';arrow='↗'}
 else if(stage===0 && d>.92){label='가까이 당기기'}
 else if(stage>0 && (d>.39||local.distanceTo(o.shoulder)>min(o.reach*.85,o.reach-.08))){label='더 가까이'}
 else if(stage>0 && d<.13){label='조금 앞으로'}
 o.local=local;
 const ok=!label;if(ok&&!o.ok)o.enter=t;
 o.ok=ok;o.msg=label||'준비 완료';o.arrow=arrow;
 o.screen=project(pos);
 if(o.tracked)target.z=-min(stage===0?.71:.38,max(stage===0?.45:.25,d));
 o.goal=project(target.applyQuaternion(basis).add(head));
}
function setStage(j){
 if(j===0)for(let o of hands){o.shoulder.set(o.s*.21,-.207,.09);o.reach=.615}
 stage=j;for(let o of hands){o.enter=now;o.ok=false}
}
function remember(){
 for(let o of hands) {
 const v=o.local;
 o.shoulder.set(o.s*min(.30,max(.1,o.s*v.x)),min(-.15,max(-.4,v.y)),.09);
 o.reach=v.distanceTo(o.shoulder)
 }
}
function confirm(){
 if(stage===2){reset(mode);return}
 if(!hands.every(o=>o.ok&&o.tracked)){lastNotice=now;return}
 if(!stage)remember();
 setStage(stage+1);lockedUntil=now+.42;
}
function reset(next){
 mode=next;epoch=now;lastNotice=-6;lockedUntil=0;held=false;setStage(0);
 $('pause').disabled=next!=='auto';
 $('pause').textContent='일시정지';
 for(let o of hands){o.tracked=true;simulate(o,.21,-.207,.51)}
 $('auto').setAttribute('aria-pressed',next==='auto');$('try').setAttribute('aria-pressed',next==='manual');
 $('track').disabled=next==='xr';
 $('ok').disabled=next==='xr';
 $('hint').textContent=next==='xr'?'양손 트리거로 확인합니다.':next==='auto'?'자동 시연 중입니다. 화면 속 손을 드래그하면 직접 조작할 수 있어요.':'손을 드래그하고 휠로 앞뒤 거리를 조절하세요. 클릭으로 손 선택 · Enter로 양손 확인';
}
function autoMove(t){
 let a=t%12;
 if(stage===2&&a<1)setStage(0);
 for(let o of hands){
  let s=o.s, delay=s<0?0:1.32, m=a-delay;
  const seek=smooth((m-.34)/2.6),fold=smooth((a-5.1-delay*.65)/2.52),lower=smooth((a-10.72)/1.22);
  const z=.31+.22*seek-.245*fold+.025*lower;
  let x=.32-.11*seek-.078*fold+.014*sin(t*2+s),y=-.44+.237*seek+.08*fold+.008*cos(t*2+s);
  let err=s>0?smooth((a-1.0)/.65)*(1-smooth((a-2.24)/1.1)):0;
  x+=err*.135;y+=err*.069;
  if(a<.4&&s===1)y-=.06*(1-a/.4);
  if(a>6.6&&s<0)y+=.045*sin((a-6.6)*1.47)*(1-smooth((a-7.52)/.92));
  x+=(.32-x)*lower;y+=((s<0?-.44:-.50)-y)*lower;
  simulate(o,x,y,z,sin(t*1.6+s)*.095);
  o.tracked=true;
 }
 if(stage===0&&a>4.64&&a<5.34&&hands.every(o=>o.ok)){remember();setStage(1)}
 if(stage===1&&a>9.15&&hands.every(o=>o.ok))setStage(2);
}
function tips(o,t,layer=0){
 const {s,screen,goal,ok,tracked}=o;
 const a=stage===2?tracked:ok,ink=a?GO:W;
 let rx=goal.x,ry=goal.y;
 const r=min(stage===0?151:184,max(87,f*.1/goal.z));
 let out=!tracked||screen.x<50||screen.x>w-50||screen.y<52||screen.y>h-60||screen.z<.075;
 const ax=min(w-110,max(110,screen.x)),ay=min(h-125,max(108,screen.y));
 const side=stage===0?445:556;
 const boxX=x0+s*side;
 if(layer!==2){
 if(!a){
  alpha(.74,()=>{ at(rx,ry,()=>{
    arc(r-5,0,360,S,1.1,.48);ticks(r,-175,175,64,8,12,4,PEARL,.74,1.3);
    for(let i=0;i<4;i++){
      const b=i*90;
      arc(r+3,b-15,b+15,PEARL,2.4,.92);
      path([p(0,0,r-15,b),p(0,0,r+3,b)],W,1.6,.82)
    }
    arc(r-10,t*40,t*40+68,GO,2,.93);arc(r-10,t*40+180,t*40+248,GO,2,.93);
    pixel(0,0,3,GO);
  })});
  if(tracked){
   const dx=rx-ax,dy=ry-ay,sep=Math.hypot(dx,dy);
   if(sep>46){
    at(ax,ay,()=>{
     ctx.setLineDash([4,7]);line(14,0,sep-13,0,GO,1.35,.7);ctx.setLineDash([]);
     const u=frac(t*.76);
     const px=12+(sep-32)*u;
     path([[px-8,-6],[px,0],[px-8,6]],GO,3,.95);glint(px,0,GO,.72,.46)
    },1,1,Math.atan2(dy,dx)/rad)
   }
   at(ax,ay,()=>{
    const radius=out?27:min(139,max(55,f*.075/screen.z));
    for(let i=0;i<4;i++)arc(radius,i*90-16,i*90+16,G,3,.88);
    if(out){pixel(0,0,23,'#121416',.94);label(0,0,s>0?'R':'L',23,600,G)}
   })
  }
 }else{
  const k=stage===2?1:smooth((t-o.enter)/.38);
  const ring=min(r*1.12,max(r*.84,f*.106/screen.z));
  let X=screen.x,Y=screen.y;
  at(X,Y,()=>{
    for(let j=0;j<4;j++){
     const b=j*90;
     arc(ring,b+4,b+86,PEARL,1.9,.9);ticks(ring+6,b+6,b+84,22,5,8,4,W,.73,1.15);
     path([p(0,0,ring-13,b),p(0,0,ring+1,b)],GO,2.4,.91)
    }
    for(let m=0;m<2;m++){
     const b=t*37*s+180*m;
     arc(ring-6,b-60,b+5,W,2.7,.96);glint(...p(0,0,ring-6,b+5),GO,.7,.8,b+5);
     arc(ring+16,180*m-85*k,180*m+85*k,GO,stage===2?4:2.5,.94)
    }
    glow(0,0,ring*1.5,ring*1.5,GO,.035+.08*(1-k));
   })
 }
 }
 if(layer===1)return;
 const ty=425;
 at(boxX,ty,()=>{
  shade(0,3,149,85,.72);
  label(0,-22,s===1?'R':'L',22,600,a?GO:PEARL,2);
  label(0,13,stage===2?'연결 완료':o.msg,26,650,a?GO:W,-.6,txtFont);
  const wd=67;line(-wd,39,wd,39,S,1.1,.58);
  if(a)path([[-10,52],[-2,60],[11,46]],GO,2.6,.99);
  else if(tracked)label(0,62,o.arrow||'↕',24,600,GO);
  else label(0,62,'···',27,600,G,3)
 });
}
function paint(t){
 ctx.clearRect(0,0,w,h);ctx.lineJoin='round';ctx.lineCap='round';
 for(let s of [-1,1]){
  const fixture=project(V(s*2.77,-.16,-4.10).applyQuaternion(basis).add(bay.position));
  glint(fixture.x,fixture.y,'#ff9c39',.91,1.26);
  glow(fixture.x,fixture.y,127,124,'#ff9031',.14);
  glow(fixture.x,fixture.y+184,66,244,'#ffa352',.056);
  const low=project(V(s*2.85,-1.31,-4.27).applyQuaternion(basis).add(bay.position));
  glint(low.x,low.y,'#ff8c3c',.85,1);
  glow(low.x,low.y+128,80,220,'#ff993e',.064);
 }
 glow(x0,516,730,147,'#cfdbda',.044);
 for(let s of [-1,1]){
   glow(x0+s*604,606,450,75,'#f8c997',.080);
   glow(x0+s*661,599,120,6,'#ffe4c3',.074);
   glow(x0+s*706,463,189,300,'#e6dcc8',.04);
   shade(x0+s*900,420,230,690,.53);
 }
 for(let i=0;i<64;i++){
   const x=frac(i*.38196)*w+sin(i+t*.21)*13,y=frac(i*1.731-t*.014)*h;
   const k=.10+.08*cos(i+t);
   pixel(x,y,.48+(i%4)*.24,i%5?PEARL:GO,k*sin(y/h*Math.PI));
 }
 canopy(t,stage>0,stage===2);
 let body=stage===2?'양팔 연결 완료':stage===1?'두 손을 얼굴 앞에 모으세요':'두 팔을 어깨 높이로 뻗으세요';
 shade(x0,224,620,141,.71);
 ctx.save();ctx.shadowColor='#000';ctx.shadowBlur=10;label(x0,226,body,49,720,W,-2,txtFont);ctx.restore();
 for(let [i,o] of hands.entries()){
  const {m,texture,board}=ringPlanes[i];
  m.visible=!!xr;
  if(!xr){tips(o,t);continue}
  const main=ctx;
  const depth=(!o.tracked||o.screen.z<.13)?o.goal.z:o.screen.z;
  m.position.set(0,0,-depth).applyQuaternion(uiRotation).add(head);
  m.quaternion.copy(uiRotation);m.scale.set(w*depth/f,h*depth/f,1);
  ctx=board;ctx.setTransform(1024/w,0,0,576/h,0,0);ctx.clearRect(0,0,w,h);
  tips(o,t,1);texture.needsUpdate=true;
  ctx=main;tips(o,t,2);
 }
 const ready=hands.every(o=>o.ok),missing=hands.some(o=>!o.tracked);
 const help=stage===2?'PILOT CONNECTED':missing?'컨트롤러를 시야 안으로 가져오세요':now-lastNotice<1.08?'두 손의 위치를 먼저 맞춰주세요':ready?stage===1?'양손 트리거를 다시 당기세요':'양손 트리거를 동시에 당기세요':'흰색 링을 따라 손을 움직이세요';
 shade(x0,806,521,117,.93);
 for(let s of [-1,1]){
  if(stage!==2&&ready)trigger(x0+s*247,803,-s,false,t);
  at(x0,804,()=>{path([[290,-23],[270,-43],[199,-43]],S,1.55,.75);line(222,-43,264,-43,GO,2.7,.9);path([[290,23],[270,43],[199,43]],S,1.55,.75)},s,1)
 }
 ctx.save();ctx.shadowBlur=12;ctx.shadowColor='#000';label(x0,803,help,stage===2?23:28,640,stage===2?GO:W,stage===2?4:-.6,stage===2?tech:txtFont);ctx.restore();
 if(stage===2)glint(x0,285,GO,.75,1.9);
 panelTex.needsUpdate=true;
}

$('pause').onclick=()=>{
 if(mode==='auto'){
  mode='inspect';$('pause').textContent='계속 보기';$('pause').dataset.time=String(now-epoch);
 }else if(mode==='inspect'){
  mode='auto';epoch=now-Number($('pause').dataset.time);$('pause').textContent='일시정지';
 }
};
$('look').onclick=()=>{
 showArmor.value=1-showArmor.value;
 $('look').textContent=showArmor.value?'홀로그램 보기':'원본 장갑 보기';
};
let dragging=null,prev=0;
function manual(){if(mode==='xr')return;if(mode!=='manual'||stage===2){reset('manual');simulate(hands[1],.28,-.34,.4)}}
function point(e){
 const rc=view.getBoundingClientRect();
 return {x:(e.clientX-rc.left)/rc.width*w,y:(e.clientY-rc.top)/rc.height*h}
}
function place(o,x,y,d){
 d=min(.85,max(.17,d));
 const ray=V((x-x0)/f,(h/2-y)/f,-1).applyQuaternion(facing);
 const scale=d/(-ray.z);
 const px=min(.7,max(-.7,ray.x*scale)),py=min(.32,max(-.8,ray.y*scale));
 simulate(o,px*o.s,py,d);
}
view.onpointerdown=e=>{
 if(mode==='xr')return;
 let a=point(e),idx=a.x>x0?1:0;
 if((mode==='auto'||mode==='inspect')&&stage!==2){mode='manual';$('pause').disabled=true;$('pause').textContent='일시정지';$('auto').setAttribute('aria-pressed','false');$('try').setAttribute('aria-pressed','true');$('hint').textContent='손을 드래그하고 휠로 앞뒤 거리를 조절하세요. Enter로 양손 확인'}
 manual();selected=idx;dragging=e.pointerId;if(e.isTrusted)view.setPointerCapture(e.pointerId);
 const o=hands[idx];o.tracked=true;place(o,a.x,a.y,-o.pos.z);
};
view.onpointermove=e=>{if(e.pointerId!==dragging)return;let a=point(e),o=hands[selected];place(o,a.x,a.y,-o.pos.z)};
view.onlostpointercapture=()=>dragging=null;
view.onwheel=e=>{
 if(mode==='xr')return;e.preventDefault();manual();const p=point(e);selected=p.x>x0?1:0;const o=hands[selected];
 place(o,o.screen.x,o.screen.y,-o.pos.z-(e.deltaY>0?-.026:.026))
};
$('try').onclick=()=>{if(!xr){reset('manual');simulate(hands[1],.29,-.37,.4)}};
$('auto').onclick=()=>{if(!xr)reset('auto')};
$('reset').onclick=()=>{reset(mode);vrStarted=false};
$('track').onclick=()=>{manual();hands[selected].tracked=!hands[selected].tracked};
$('ok').onclick=()=>{if(mode==='auto'||mode==='inspect')manual();else if(!xr)confirm()};
document.addEventListener('keydown',e=>{
 if(mode==='xr'||e.repeat)return;
 if(e.key==='Enter'||e.key===' '){e.preventDefault();$('ok').click()}
 if(e.key.toLowerCase()==='h')$('look').click();
 if(e.key==='Escape')reset('auto');
 if(e.key==='1'||e.key==='2'){manual();selected=e.key==='1'?0:1}
 if(e.key==='ArrowUp'||e.key==='ArrowDown'){e.preventDefault();manual();const o=hands[selected];place(o,o.screen.x,o.screen.y,-o.pos.z+(e.key==='ArrowUp'?.026:-.026))}
});
async function connect(){
 if(!navigator.xr){$('xr').textContent='VR 미연결';return}
 try{
 if(!await navigator.xr.isSessionSupported('immersive-vr')){$('xr').textContent='VR 미연결';return}
 $('xr').textContent='VR로 체험';$('xr').disabled=false;
 $('xr').onclick=async()=>{
  try{
   if(xr){await xr.end();return}
   const session=await navigator.xr.requestSession('immersive-vr');
   session.addEventListener('end',()=>{
    xr=null;head.set(0,0,0);basis.identity();camera.position.copy(head);camera.quaternion.copy(facing);
    camera.fov=78;camera.aspect=16/9;camera.updateProjectionMatrix();
    bay.position.set(0,0,0);bay.quaternion.identity();reset('auto')
   });
   await renderer.xr.setSession(session);xr=session;vrStarted=false;reset('xr');held=true
  }catch(err){$('hint').textContent='VR 연결을 확인해 주세요. '+err.message}
 };
 }catch(err){$('xr').textContent='VR 미연결'}
}
function readXR(frame){
 const space=renderer.xr.getReferenceSpace(),viewer=frame.getViewerPose(space);
 for(let o of hands){o.tracked=false;o.trigger=false}
 if(!viewer)return;
 head.copy(viewer.transform.position);
 if(!vrStarted){
  basis.setFromEuler(new T.Euler(0,new T.Euler().setFromQuaternion(Q().copy(viewer.transform.orientation),'YXZ').y,0));
  bay.position.copy(head);bay.quaternion.copy(basis);vrStarted=true
 }
 for(const src of frame.session.inputSources){
  if(!src.gripSpace||!['left','right'].includes(src.handedness))continue;
  const pose=frame.getPose(src.gripSpace,space);if(!pose||pose.emulatedPosition)continue;
  const o=hands[src.handedness==='right'?1:0];
  o.tracked=true;o.pos.copy(pose.transform.position);o.rot.copy(pose.transform.orientation);
  o.trigger=!!src.gamepad?.buttons[0]?.pressed
 }
}
function tick(t,frame){
 now=t;
 if(mode==='auto')autoMove(now-epoch);
 if(xr&&frame)readXR(frame);
 uiRotation.copy(basis).multiply(facing);
 panel.position.set(0,0,-.83).applyQuaternion(uiRotation).add(head);
 panel.quaternion.copy(uiRotation);panel.scale.set(w*.83/f,h*.83/f,1);
 for(let o of hands){evaluate(o,t);renderHand(o,t)}
 if(mode==='xr'){
  if(!hands.every(o=>o.tracked))held=true;
  else if(hands.every(o=>!o.trigger))held=false;
  else if(!held&&hands.every(o=>o.trigger)&&now>=lockedUntil){confirm();held=true}
 }
 time.value=t;
 paint(t);
 if(!capture){
  $('reading').textContent=hands.map(o=>(o.s===1?'R ':'L ')+(o.tracked?Math.round(-o.local.z*100)+' cm':'—')).join('　');
  $('track').textContent=(selected?'R ':'L ')+(hands[selected].tracked?'추적 끊기':'추적 복구');
  $('ok').textContent=stage===2?'다시 체험 ↵':'양손 입력 ↵';
 }
 renderer.render(scene,camera)
}
reset('auto');
if(capture){
 (async()=>{
 await loaded;
 let n=+params.get('render'),kind=params.get('kind');
 for(let i=0;i<n;i++){
 const t=kind==='stills'?[2.59,4.18,4.18,7.85,9.78,9.78][i]:i/24;
 if(kind==='stills')showArmor.value=(i===1||i===4)?1:0;
 if(kind==='stills'&&i===3){remember();setStage(1)}
 tick(t,null);
 const blob=await new Promise(r=>view.toBlob(r,kind==='stills'?'image/png':'image/jpeg',.963));
 let resp=await fetch('/output/'+i,{method:'POST',body:blob});
 if(!resp.ok)throw Error('frame '+i)
 }
 })()
}else{
 connect();let t0;
 renderer.setAnimationLoop((time,frame)=>{t0??=time;tick((time-t0)/1000,frame)})
}
