// DOM controls and pointer events only. The Unity player owns the scene and fabric.
'use strict';
(()=>{
const $=s=>document.querySelector(s);
const canvas=$('#stage'),status=$('#loading'),handle=$('#handle');
let player=null,flags=32,lastCounts=-1,sceneReady=false,loaded=false,lastPose=3;
const names={3:'侧向轻点',5:'双脚踮起',7:'并拢静立'};
const active=new Map();
let pending=null,pinch=0,cursorX=0,cursorY=0;
function send(op,i=0,v=0,x=0,y=0){
 if(!player||!sceneReady)return;
 player.SendMessage('Filament Studio','Browser',JSON.stringify({op,i,v,x,y}));
}
function layout(){send('layout',innerWidth<=690||innerHeight<=510?1:0,canvas.clientHeight)}
function ready(){
 if(loaded||!player||!sceneReady)return;
 loaded=true;requestAnimationFrame(layout);status.style.opacity='0';setTimeout(()=>status.hidden=true,310);
}
window.showFailure=err=>{
 const box=$('#err');box.hidden=false;box.textContent='载入失败 · '+String(err).slice(0,420);
};
function menu(visible){
 $('#poseBox').hidden=!visible;$('#pose').setAttribute('aria-expanded',String(visible));
 if(visible)$('aside').classList.remove('expanded');
}
function cursor(){
 const on=(flags&3)!==0&&!(flags&384);
 handle.style.display=on?'block':'none';
 handle.style.left=cursorX+'px';handle.style.top=cursorY+'px';
 canvas.style.cursor=(flags&6)?'grabbing':on?'grab':'default';
}
window.filamentState=(cm,bits,key)=>{
 flags=bits;lastPose=key;
 const on=b=>(bits&b)!==0;
 $('#read').textContent=cm.toFixed(1);
 $('#gauge').style.setProperty('--g',Math.min(100,cm*4.75)+'%');
 const playing=on(256);
 document.body.classList.toggle('clean',on(128));
 document.body.classList.toggle('showing',playing);
 document.body.dataset.pose=key;
 document.body.dataset.damaged=String(on(1024));
 if(on(128))menu(false);
 $('#lock').textContent=on(16)?'放开拉点':on(8)?'松手后固定':'固定拉点';
 $('#lock').classList.toggle('on',on(24));
 $('#rip').classList.toggle('on',on(512));
 $('#rip').setAttribute('aria-pressed',String(on(512)));
 // Packed counts follow the original interaction bits from BrowserInput.
 const left=(bits>>>11)&31,right=(bits>>>16)&31,limit=(bits>>>21)&31;
 if((bits>>>11)!==lastCounts||on(512)===$('#runs').hidden){
  lastCounts=bits>>>11;
  $('#runs').hidden=!on(512);
  for(const [id,count] of [['#leftRuns',left],['#rightRuns',right]]){
   $(id).textContent=count+'/'+limit;
   $(id).classList.toggle('full',count===limit);
  }
  $('#dragHint').textContent=!on(512)?'按住布面拖拽':(left===limit||right===limit)?'已达单侧上限 · 关闭修复':
    left+right?'换位置继续撕':'拉至 11 cm 保持一秒';
 }
 $('#motion').setAttribute('aria-pressed',String(on(32)));
 $('#motion span').textContent=on(32)?'自然动作':'已定格';
 $('#pose').classList.toggle('on',on(32));
 $('#pose span').textContent='站姿 · '+names[key];
 $('#pose').setAttribute('aria-label','切换站姿，当前为'+names[key]);
 $('#cam span').textContent=on(64)?'完整视角':'足部特写';
 for(const b of $('#poseGrid').children)b.setAttribute('aria-pressed',String(+b.getAttribute('aria-keyshortcuts')===key));
 cursor();
 if(!sceneReady){sceneReady=true;ready()}
};
function setPose(i){menu(false);if(i!==lastPose)send('stance',i)}
$('#pose').onclick=()=>menu($('#poseBox').hidden);
$('#dismiss').onclick=()=>menu(false);
for(const el of $('#poseGrid').children)el.onclick=()=>setPose(+el.getAttribute('aria-keyshortcuts'));
$('#mini').onclick=()=>$('aside').classList.toggle('expanded');
for(const [id,action] of Object.entries({motion:'idle',rip:'rip',lock:'pin',cam:'foot',undo:'reset',demo:'demo',stop:'stop'})){
 $('#'+id).onclick=()=>{if(id==='demo')menu(false);send(action)};
}
const colors=[['墨黑','Noir','#28232c'],['莓酒','Merlot','#722740'],['雾蓝','Brume','#4d6077'],['珍珠','Perle','#fff8eb']];
colors.forEach(([name,eng,ink],i)=>{
 const el=document.createElement('button');el.title=name;el.setAttribute('aria-label',name);el.style.setProperty('--ink',ink);
 if(i===0)el.classList.add('current');
 el.onclick=()=>{
  $('#colors .current').classList.remove('current');el.classList.add('current');
  $('#name').textContent=name;$('#english').textContent=eng;send('dye',i);
 };
 $('#colors').appendChild(el);
});
[...$('#styles').children].forEach((el,i)=>el.onclick=()=>{
 $('#styles .current').classList.remove('current');el.classList.add('current');send('weave',i);
});
for(const id of ['den','gloss','spring']){
 const input=$('#'+id);
 function display(){
  $('#'+id+'Val').textContent=input.value+(id==='den'?' D':'%');
  input.style.setProperty('--v',(input.value-input.min)/(input.max-input.min)*100+'%');
 }
 input.oninput=()=>{display();send(id==='den'?'density':id==='gloss'?'gloss':'return',0,+input.value/(id==='den'?1:100))};display();
}
addEventListener('keydown',e=>{
 if(e.metaKey||e.ctrlKey||e.altKey||e.repeat)return;
 let action=({KeyH:'clean',KeyP:'idle',KeyF:'foot',KeyR:'reset',KeyD:'demo',Space:'pin',Escape:flags&128?'clean':'reset'})[e.code];
 if(flags&256)action='stop';
 else if(e.key==='Escape'&&!$('#poseBox').hidden){menu(false);action=null}
 else if(names[e.key])setPose(+e.key);
 else if(!action)return;
 e.preventDefault();e.stopImmediatePropagation();if(action)send(action);
},true);
addEventListener('pointerdown',e=>{
 if(!$('#poseBox').hidden&&!$('#poseBox').contains(e.target)&&!$('#pose').contains(e.target))menu(false);
},true);
function point(op,x,y,i=0,v=0){send(op,i,v,x/canvas.clientWidth,y/canvas.clientHeight)}
function span(){
 const [a,b]=active.values();
 return [Math.max(.001,Math.hypot(a.x-b.x,a.y-b.y)),(a.x+b.x)/2,(a.y+b.y)/2];
}
function flush(){
 if(pending){point('move',pending.x,pending.y);pending=null}
}
canvas.oncontextmenu=e=>e.preventDefault();
canvas.onpointerdown=e=>{
 if(flags&256){send('stop');return}
 e.preventDefault();canvas.focus({preventScroll:true});$('aside').classList.remove('expanded');
 pending=null;cursorX=e.clientX;cursorY=e.clientY;canvas.setPointerCapture(e.pointerId);
 active.set(e.pointerId,{x:cursorX,y:cursorY});
 if(active.size>1){send('up');pinch=span()[0];return}
 point('down',cursorX,cursorY,e.shiftKey||e.button===1?2:e.altKey||e.button===2?1:0);
};
canvas.onpointermove=e=>{
 if(flags&256)return;
 cursorX=e.clientX;cursorY=e.clientY;cursor();
 const pt={x:cursorX,y:cursorY};
 if(active.has(e.pointerId))active.set(e.pointerId,pt);
 if(active.size>=2){
   const [size,x,y]=span();point('zoom',x,y,0,pinch/size);pinch=size;return;
 }
 if(pinch||(!active.size&&e.pointerType==='touch'))return;
 if(!pending)requestAnimationFrame(flush);
 pending=pt;
};
function drop(e){
 if(!active.has(e.pointerId))return;
 flush();active.delete(e.pointerId);send('up');if(!active.size)pinch=0;
}
canvas.onpointercancel=canvas.onpointerup=canvas.onlostpointercapture=drop;
canvas.onpointerleave=()=>{if(!active.size){pending=null;send('leave')}};
canvas.addEventListener('wheel',e=>{
 e.preventDefault();if(flags&256){send('stop');return}
 point('zoom',e.clientX,e.clientY,0,Math.exp(Math.max(-.33,Math.min(.33,e.deltaY*(e.ctrlKey?.013:.0016)))));
},{passive:false});
addEventListener('blur',()=>{pending=null;active.clear();pinch=0;send('up')});
addEventListener('resize',()=>requestAnimationFrame(layout));
if(location.protocol==='file:'){
 window.showFailure('请通过本地 Web 服务器或网站打开，不能直接双击 index.html。');return;
}
const loader=document.createElement('script');loader.src=loaderURL;
loader.onerror=()=>window.showFailure('未能载入 Unity Web 脚本');
loader.onload=()=>{
 createUnityInstance(canvas,webBuild,p=>{
   $('progress').value=p;$('#loading small').textContent='载入织物试验室　'+Math.round(p*100)+'%';
 }).then(instance=>{
   player=instance;ready();
   setTimeout(()=>{if(!sceneReady)window.showFailure('Unity 已启动，场景未就绪，请检查浏览器的 WebGL 2 支持。')},30000);
 }).catch(window.showFailure);
};
document.head.appendChild(loader);
})();
