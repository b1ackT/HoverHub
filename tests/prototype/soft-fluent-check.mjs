import {spawn} from 'node:child_process';
import {readFile,writeFile,mkdir} from 'node:fs/promises';
import {resolve} from 'node:path';
import {pathToFileURL} from 'node:url';

// Isolated headless browser; never attaches to the user's browser/profile.
const artifacts=resolve('artifacts/soft-fluent-v1');await mkdir(artifacts,{recursive:true});
const profile=resolve(artifacts,'edge-profile-'+Date.now());
const edge=spawn('C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',[
 '--headless=new','--disable-gpu','--no-first-run','--no-default-browser-check','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'
],{windowsHide:true,stdio:['ignore','ignore','pipe']});
let socket;const sleep=ms=>new Promise(r=>setTimeout(r,ms));
try{
 let port;for(let i=0;i<120;i++){try{port=Number((await readFile(resolve(profile,'DevToolsActivePort'),'utf8')).split('\n')[0]);if(port)break;}catch{}await sleep(100);}
 if(!port)throw Error('Headless Edge did not publish a debug port.');
 const pages=await(await fetch(`http://127.0.0.1:${port}/json/list`)).json();const page=pages.find(x=>x.type==='page');
 socket=new WebSocket(page.webSocketDebuggerUrl);await new Promise((r,j)=>{socket.onopen=r;socket.onerror=j;});
 let serial=0;const pending=new Map();const errors=[];
 socket.onmessage=e=>{const message=JSON.parse(e.data);if(message.id){const p=pending.get(message.id);pending.delete(message.id);message.error?p?.reject(Error(JSON.stringify(message.error))):p?.resolve(message.result);}else if(message.method==='Runtime.exceptionThrown')errors.push(message.params.exceptionDetails);};
 function cdp(method,params={}){return new Promise((resolve,reject)=>{const id=++serial;pending.set(id,{resolve,reject});socket.send(JSON.stringify({id,method,params}));});}
 async function evaluate(expression){const result=await cdp('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});if(result.exceptionDetails)throw Error(JSON.stringify(result.exceptionDetails));return result.result.value;}
 const check=(value,message)=>{if(!value)throw Error(message);};
 await cdp('Runtime.enable');await cdp('Page.enable');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1120,height:960,deviceScaleFactor:1,mobile:false});
 await cdp('Page.navigate',{url:pathToFileURL(resolve('design/prototypes/soft-fluent-v1/index.html')).href});
 for(let i=0;i<60;i++){if(await evaluate('Boolean(window.HoverHubPrototype)'))break;await sleep(100);}
 check(await evaluate('Boolean(window.HoverHubPrototype)'),'Prototype did not initialize.');
 await sleep(400);
 const initial=await evaluate('HoverHubPrototype.snapshot()');check(initial.playing&&initial.source==='music','Missing playing-music entry scenario.');
 await evaluate("document.getElementById('home').click()");await sleep(400);
 check(await evaluate("HoverHubPrototype.snapshot().layout==='main'&&document.querySelectorAll('.tabbar button').length===5"),'Music blocked the main interface.');
 for(const tab of ['overview','music','notification','game','tools']){
  await evaluate(`document.querySelector('[data-tab="${tab}"]').click()`);await sleep(380);
  check(await evaluate(`HoverHubPrototype.snapshot().tab==='${tab}'`),'Main navigation failed: '+tab);
  check(await evaluate("document.querySelector('.main-content').getBoundingClientRect().top < document.getElementById('capsule').getBoundingClientRect().bottom"),'Main content hidden.');
 }
 await evaluate("document.querySelector('[data-source=music]').click();document.querySelector('[data-layout=expanded]').click()");await sleep(400);
 const title=await evaluate('HoverHubPrototype.snapshot().musicTitle');
 await evaluate("document.getElementById('header-play').click()");
 check(await evaluate('!HoverHubPrototype.snapshot().playing'),'Pause simulation failed.');
 await evaluate("document.getElementById('capabilities').value='readonly';document.getElementById('capabilities').dispatchEvent(new Event('change'))");
 check(await evaluate("document.getElementById('header-play').disabled&&!document.getElementById('home').disabled"),'Read-only media disabled main access.');
 await evaluate("document.getElementById('home').click()");await sleep(380);
 check(await evaluate("HoverHubPrototype.snapshot().layout==='main'"),'Home unavailable in read-only session.');
 await evaluate("document.querySelector('[data-source=music]').click();document.getElementById('new-notice').click()");
 check(await evaluate("HoverHubPrototype.snapshot().layout==='main'&&HoverHubPrototype.snapshot().tab==='music'"),'New notification hijacked user-opened main interface.');
 await evaluate("document.querySelector('[data-source=music]').click();document.querySelector('[data-layout=expanded]').click();document.getElementById('invalid-progress').click()");await sleep(380);
 check(await evaluate("!document.querySelector('#body-layer .music-progress')"),'Invalid progress was fabricated.');
 await evaluate("document.getElementById('missing-metadata').click()");check(await evaluate("document.getElementById('header-title').textContent==='媒体已连接'"),'Metadata fallback failed.');
 await evaluate("document.getElementById('disconnect').click()");await sleep(380);
 check(await evaluate("!HoverHubPrototype.snapshot().connected&&HoverHubPrototype.snapshot().layout==='compact'&&!document.getElementById('home').disabled"),'Source exit trapped the interface.');
 await evaluate("document.getElementById('home').click()");await sleep(380);check(await evaluate("HoverHubPrototype.snapshot().layout==='main'"),'Source exit lost main access.');
 await evaluate("document.getElementById('disconnect').click();document.getElementById('missing-metadata').click();document.getElementById('invalid-progress').click();document.getElementById('capabilities').value='all';document.getElementById('capabilities').dispatchEvent(new Event('change'));document.querySelector('[data-layout=compact]').click()");await sleep(380);
 const continuity=await evaluate(`(async()=>{const c=document.getElementById('capsule'),h=()=>c.getBoundingClientRect().height;document.querySelector('[data-layout=expanded]').click();await new Promise(r=>setTimeout(r,105));const mid=h();document.querySelector('[data-layout=compact]').click();const redirected=h();await new Promise(r=>setTimeout(r,380));return{mid,redirected,end:h(),same:c===document.getElementById('capsule')}})()`);
 check(continuity.same&&continuity.mid>48&&continuity.mid<245&&Math.abs(continuity.redirected-continuity.mid)<4&&Math.abs(continuity.end-48)<2,'Interrupted container transition snapped or recreated its root.');
 for(const dock of ['top','left','right','bottom']){
  await evaluate(`document.getElementById('dock').value='${dock}';document.getElementById('dock').dispatchEvent(new Event('change'));document.getElementById('home').click()`);await sleep(380);
  check(await evaluate("(()=>{const c=document.getElementById('capsule').getBoundingClientRect(),s=document.getElementById('stage').getBoundingClientRect();return c.left>=s.left&&c.right<=s.right&&c.top>=s.top&&c.bottom<=s.bottom})()"),'Dock overflow: '+dock);
 }
 await evaluate("document.getElementById('dock').value='top';document.getElementById('dock').dispatchEvent(new Event('change'));document.querySelector('[data-tab=overview]').click()");await sleep(380);
 const desktop=await cdp('Page.captureScreenshot',{format:'png',captureBeyondViewport:true});await writeFile(resolve(artifacts,'desktop-main.png'),Buffer.from(desktop.data,'base64'));
 await evaluate("document.querySelector('[data-source=game]').click();document.querySelector('[data-layout=expanded]').click()");await sleep(380);
 check(await evaluate("!document.getElementById('body-layer').textContent.includes('Luna Bay')"),'Game UI mixed music metadata.');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:980,deviceScaleFactor:1,mobile:false});await sleep(400);
 for(const layout of ['compact','preview','expanded','main']){
  await evaluate(`document.querySelector('#layout-controls [data-layout=${layout}]').click()`);await sleep(380);
  check(await evaluate("document.documentElement.scrollWidth<=innerWidth"),'Narrow viewport page overflow: '+layout);
  check(await evaluate("(()=>{const h=document.getElementById('home').getBoundingClientRect(),c=document.getElementById('capsule').getBoundingClientRect();return h.width>=28&&h.left>=c.left&&h.right<=c.right&&h.top>=c.top&&h.bottom<=c.bottom})()"),'Main button clipped: '+layout);
 }
 const mobile=await cdp('Page.captureScreenshot',{format:'png',captureBeyondViewport:true});await writeFile(resolve(artifacts,'narrow-main.png'),Buffer.from(mobile.data,'base64'));
 check(errors.length===0,'JavaScript errors: '+JSON.stringify(errors));
 console.log('PASS standalone prototype: playing/read-only/disconnected media → all main tabs; metadata/progress fallback; interrupted same-container geometry; four dock anchors; 390px overflow/hit regions; separate music/game data; no JS exceptions.');
 console.log('Screenshots: '+artifacts);
}finally{socket?.close();edge.kill();}
