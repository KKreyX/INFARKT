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
const file=dir+'/match.json';
let snapshot=JSON.parse(fs.readFileSync(file));
child.kill();await delay(400);a.destroy();b.destroy();
const unit=(cardId,power,ownerId,position)=>({ownerId,position,card:{cardId,power,ownerId,attack:2,health:8,abilityType:2,abilityActivationCost:1,cooldown:1,cardType:2}});
let st=snapshot.state;
st.board.slots=[unit('joker',4,1,3),unit('king',5,1,1),unit('ace',6,2,3),unit('queen',3,2,1),unit('jack',2,1,2),unit('q',3,2,2)];
st.player1.actionPoints=20;
const spell=(power,isArcane=false)=>({power,cardId:'s'+power,category:1,isArcane,cooldown:3,actionPointCost:1});
st.player1.hand=[spell(10,true),{...spell(7),cardId:'probe'},{...spell(7),cardId:'probe2'},spell(9),spell(7),spell(8),{cardId:'two',power:1},{cardId:'sac',cardType:2},{cardId:'k',requiresSacrifice:true,sacrificeAPCost:3,cardType:4}];
st.player2.hand=[spell(11,true),spell(9)];
st.player2.arcanum=[{...spell(10,true),isArmed:true,markedId:'king'}];
fs.writeFileSync(file,JSON.stringify(snapshot));
await launch(true);a=await connect(k);await a.get('Resumed');b=await connect(l);await b.get('Resumed');
await a.get('GameState');await b.get('GameState');
let seq=0;
async function act(s,actionType,cardId,fromPos,targetId,other={}){
s.send('GameAction',{actionType,cardId,fromPos,targetId,...other});
seq++;let x=await a.get('GameState',m=>m.eventNumber===seq),y=await b.get('GameState',m=>m.eventNumber===seq);
assert.deepEqual(x.board,y.board);return s===a?x:y}
const get=(x,id)=>x.board.slots.find(u=>u.card.cardId===id).card;
let x=await act(a,'CastFromHand','s9');assert.equal(x.player2.arcanum.length,1);
await act(a,'CastFromHand','s8');
await act(a,'Skill','joker',3,'ace');
x=await act(a,'Skill','king',1,'ace');assert(!get(x,'king').Stunned);
await act(a,'CastFromHand','s10',0,'ace');
x=await act(a,'Attack','jack',2,null,{targetPosition:2});assert.equal(get(x,'q').SkillCost,2);
x=await act(a,'SacrificeForSpecial','k',0,null,{sacrificeIds:['two','sac']});
x=await act(a,'PlaceUnit','k',0,null,{position:4});assert.equal(get(x,'k').statuses[0].turns,2);
x=await act(a,'EndTurn');assert.equal(x.player2.arcanum.length,0);
x=await act(b,'Skill','ace',3);assert.equal(get(x,'ace').health,4);assert(get(x,'ace').Stunned);assert.equal(get(x,'joker').health,8);assert.equal(x.player1.silence,1);
assert(!get(x,'ace').statuses.some(z=>z.kind===3));
await act(b,'CastFromHand','s11');
await act(b,'Skill','queen',1,'queen');
x=await act(b,'EndTurn');assert.equal(get(x,'q').SkillCost,1);assert.equal(get(x,'k').statuses[0].turns,1);
x=await act(a,'CastFromHand','s7',0,'q');assert(get(x,'q').PassiveEnabled);assert.equal(x.player1.etherBook.find(z=>z.power===7).currentCooldown,3);
assert.equal(x.player1.arcanum[0].currentCooldown,2);
await act(a,'EndTurn');
await act(b,'EndTurn');
x=await act(a,'CastFromHand','probe',0,'q');
assert(get(x,'q').PassiveEnabled);
assert(x.publicEvent.includes('заблокировано'));
x=await act(a,'CastFromHand','probe2',0,'q');
assert(!get(x,'q').PassiveEnabled);
assert(!get(x,'ace').Stunned);
assert.equal(get(x,'k').statuses.length,0);
console.log('Seekers OK: sacrifice, immunity, sight, seal, trap, punishment, stigmata, costs, silence, cooldowns, privacy');
})().catch(err=>{console.error(err);process.exitCode=1}).finally(()=>{for(let s of clients)s.destroy();child?.kill()})
