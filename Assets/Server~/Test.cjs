const net=require('net'),fs=require('fs'),cp=require('child_process'),assert=require('assert'),path=require('path');
const dir=fs.mkdtempSync(path.join(require('os').tmpdir(),'infrakt-check-')),port=32000+Math.floor(Math.random()*20000);
const delay=t=>new Promise(r=>setTimeout(r,t));let child,clients=[];
fs.writeFileSync(dir+'/cards.json',JSON.stringify({decks:Array.from({length:24},(_,id)=>({id,cards:Array.from({length:15},(_,j)=>({cardId:id+'-'+j,cardName:'Проба '+id,cardType:1,health:2,attack:2,classId:id}))}))}));
async function launch(restore){
child=cp.spawn(path.resolve(__dirname,'../StreamingAssets/Server/InfraktServer.exe'),[dir,''+port,...restore?['restore']:[]],{windowsHide:true,stdio:'inherit'});
for(let i=0;i<60;i++){if(child.exitCode!==null)throw Error('server failed');if(fs.existsSync(dir+'/ready')&&fs.readFileSync(dir+'/ready','utf8')==String(child.pid))return;await delay(50)}throw Error('server startup timeout')}
async function connect(token,probe=false){
let s=net.connect(port,'127.0.0.1'),buf='',q=[];clients.push(s);s.setEncoding('utf8');s.on('error',()=>{});s.on('data',x=>{buf+=x;while(buf.includes('\n')){let m=JSON.parse(buf.slice(0,buf.indexOf('\n')));buf=buf.slice(buf.indexOf('\n')+1);q.push([m.type,JSON.parse(m.data)])}});
s.send=(type,data={})=>s.write(JSON.stringify({type,data:typeof data==='string'?data:JSON.stringify(data)})+'\n');
s.get=async(type,when=()=>true)=>{for(let i=0;i<120;i++){let j=q.findIndex(m=>m[0]===type&&when(m[1]));if(j>=0)return q.splice(j,1)[0][1];await delay(25)}throw Error(type+JSON.stringify(q.map(x=>x[0])))};
s.send(probe?'Probe':token?'Resume':'Connect',token||{});return s}
(async()=>{
await launch(false);let a=await connect(),b=await connect();
for(const [i,s] of [a,b].entries()){await s.get('ConnectionResult');s.send('ChangeRole',{targetSlot:i});await s.get('LobbyState',m=>m.currentPlayerSlot===i);s.send('Ready',{isReady:true})}
for(let i=0;i<8;i++){let s=[a,b][i%2];await s.get('LobbyState',m=>m.gameState.step===i&&m.gameState.playerReady.every(Boolean));s.send('ClassAction',{classId:i,actionType:'BBPPBBPP'[i]==='B'?'ban':'pick',slotIndex:i})}
const k=(await a.get('StartGame')).resumeKey,l=(await b.get('StartGame')).resumeKey;assert(k&&l&&k!==l);
let first=await a.get('GameState');assert(first.player1.hand.length===5&&first.player2.hand[0].cardId.startsWith('hidden'));await b.get('GameState');
assert(first.player1.health===30 && first.player2.health===30);let pick=first.player1.hand[0].cardId;
a.send('GameAction',{actionType:'PlaceUnit',cardId:pick,position:3});
await a.get('GameState',m=>m.board.slots.length===1);
a.send('GameAction',{actionType:'EndTurn'});let next=await b.get('GameState',m=>m.currentPlayerId===2);
b.send('GameAction',{actionType:'PlaceUnit',cardId:next.player2.hand[0].cardId,position:3});
b.send('GameAction',{actionType:'Attack',fromPos:3,targetPosition:3});
await b.get('GameState',m=>m.player1.eternalSleep.length===1 && m.player2.eternalSleep.length===1);

a.destroy();await b.get('Presence',m=>m.paused);b.send('GameAction',{actionType:'EndTurn'});
let check=await connect(k.slice(0,16),true);await check.get('Available');
let unknown=await connect('unknown',true);await unknown.get('Unavailable');
let bad=await connect('bad');await delay(1200);assert(bad.destroyed);
a=await connect(k);await a.get('Resumed');let r=await a.get('GameState');assert(r.currentPlayerId===2 && r.player1.eternalSleep[0].cardId===pick && r.player1.eternalSleep[0].sleepTimer===3);console.log("Sleep survived disconnect");
a.destroy();let left=await b.get('Presence',m=>m.paused&&m.seconds<300);console.log('Resume, pause, privacy, rejection, seconds:',left.seconds);
child.kill();await delay(300);await launch(true);a=await connect(k);await a.get('Resumed');b=await connect(l);await b.get('Resumed');let snapshot=await b.get('GameState');assert(snapshot.currentPlayerId===2 && snapshot.player1.eternalSleep[0].cardId===pick);
console.log('Restored match');
let saved=fs.readFileSync(dir+'/match.json');
a.destroy();await b.get('Presence',m=>m.paused);b.destroy();await delay(500);
assert.strictEqual(child.exitCode,0);assert.strictEqual(JSON.parse(fs.readFileSync(dir+'/result.json')).winner,-1);assert(!fs.existsSync(dir+'/match.json'));console.log('Both offline: draw');
fs.writeFileSync(dir+'/match.json',saved);await launch(true);a=await connect(k);await a.get('Resumed');b=await connect(l);await b.get('Resumed');
a.send('Concede');await b.get('GameState',m=>m.timeoutWinner===2);await a.get('GameState',m=>m.timeoutWinner===2);
a.destroy();b.destroy();await delay(500);assert.strictEqual(child.exitCode,0);
assert.strictEqual(JSON.parse(fs.readFileSync(dir+'/result.json')).winner,2);
console.log('Concede: P2 wins');fs.writeFileSync(dir+'/match.json',saved);

let file=dir+'/match.json',v=JSON.parse(fs.readFileSync(file));v.remaining=[2,300];v.utc=621355968000000000+Date.now()*10000;fs.writeFileSync(file,JSON.stringify(v));await launch(true);b=await connect(l);await b.get('Resumed');await b.get('GameState',m=>m.timeoutWinner===2);console.log('Timeout win OK'); b.destroy(); await delay(400);assert.strictEqual(child.exitCode,0);console.log('Clean exit')
})().catch(err=>{console.error(err);process.exitCode=1}).finally(()=>{for(let s of clients)s.destroy();child?.kill()})
