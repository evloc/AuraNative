import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createHash } from "node:crypto";
import ts from "typescript";
import * as queue from "../src/lib/queueCore";
import * as imports from "../src/lib/importCore";
import { snapshots } from "../src/lib/snapshots";
import { DefaultSettings } from "../src/lib/types";

// Exercise the production store, importer and player. Only the device boundaries
// (audio, files, notifications, background timers) are simulated.
const disk = new Map<string,string>();
const prefs = new Map<string,string>();
const storage = {
  getItem: async (k:string) => prefs.get(k) ?? null,
  setItem: async (k:string,v:string) => { prefs.set(k,v); },
};
class Local {
  uri: string;
  constructor(uri: string, name?: string) { this.uri = name ? uri + "/" + name : uri; }
  get size() { return disk.get(this.uri)?.length ?? 0; }
  get exists() { return disk.has(this.uri); }
  delete() { disk.delete(this.uri); }
  async digest() { return createHash("sha256").update(disk.get(this.uri)!).digest("hex"); }
  async copy(to: Local) { disk.set(to.uri,disk.get(this.uri)!); }
}
let devices: any[] = [];
function device() {
  const d = { playing:false, removed:false, uri:"", notify:(_:any)=>{},
    addListener(_:string,f:any) { this.notify=f; }, setActiveForLockScreen(){},updateLockScreenMetadata(){},clearLockScreenControls(){},
    play(){this.playing=true}, pause(){this.playing=false}, remove(){this.removed=true},
    replace(src:any){this.uri=src.uri},seekTo(){} };
  devices.push(d);
  return d;
}
const mocks: Record<string,any> = {
  "react":{}, "react-native":{Alert:{alert:()=>{}}}, "expo-document-picker":{}, "@missingcore/audio-metadata":{},
  "expo-audio": { createAudioPlayer: device, setAudioModeAsync:async()=>{} },
  "expo-file-system":{File:Local,Paths:{cache:{uri:"file://cache/"}}},
  "@react-native-async-storage/async-storage": storage,
  "./files":{ musicFolder:"file://music",fileExists:(uri:string)=>disk.has(uri),ensure(){},deleteFile:(uri:string)=>disk.delete(uri),
    rebase:(uri:string)=>uri,extOf:(uri:string)=>uri.split(".").pop() },
  "./jobs":{say(){},setJob(){}}, "./types":{DefaultSettings}, "./snapshots":{snapshots}, "./colors":{},
  "./queueCore":queue, "./importCore":imports,
};
function load(name:string) {
  const code=ts.transpileModule(readFileSync("src/lib/"+name+".ts","utf8"),{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS,esModuleInterop:true}}).outputText;
  const exports:any={};
  new Function("exports","require","setInterval","setTimeout","clearTimeout",code)(exports,(k:string)=>{assert(k in mocks,k);return mocks[k]},()=>{},()=>0,()=>{});
  return exports;
}
let passed=0;
function check(c:unknown,name:string) {assert(c,name); passed++;console.log("PASS",name);}
async function main() {
  const store=mocks["./store"]=load("store");
  await store.load();
  const p=load("player"), now=p.getPlayer;
  store.subscribe(p.songsChanged);
  const imp=mocks["./importer"]=load("importer");
  const files=["aa","bb","aa","cc","dd","ee","ff"].map((bytes,i)=>{
    const uri="file://cache/"+i;
    disk.set(uri,bytes);
    return {uri,name:["Intro.wav","Intro.wav","Renamed.wav","雨.wav","雪.wav","Mix.wav","More.wav"][i]};
  });
  const accepted=await imp.importFiles(files);
  const songs=store.getState().songs;
  check(accepted.size===7 && songs.length===6,"renamed exact copy deduplicated within batch");
  check(songs.filter((s:any)=>s.title==="Intro").length===2,"same filename and size but different bytes retained");
  check(songs[2].title==="雨" && songs[3].title==="雪","distinct Unicode filenames");
  disk.set("file://cache/7","aa");
  await imp.importFiles([{name:"different.wav",uri:"file://cache/7"}]);
  check(store.getState().songs.length===6,"exact duplicate skipped on later import");
  const [a,b,c,d,e,x]=songs.map((s:any)=>s.id);
  store.toggleFavorite(a);
  disk.delete(songs[0].uri); disk.set("file://cache/8","aa");
  await imp.importFiles([{name:"again.wav",uri:"file://cache/8"}]);
  check(store.getSong(a).favorite && disk.has(store.getSong(a).uri),"reconnected missing file keeps favorite");
  p.playList([a,b,c,d],a,false); p.playNext([x]); p.playNext([x,x]);
  check(now().upNext===1 && now().queue.length===5,"Play Next twice has one entry");
  p.addToQueue([x,e]); p.addToQueue([x]);
  check(now().upNext===2 && now().queue[2]===x,"re-adding does not inflate manual count");
  p.clearUpNext(true);
  check(now().queue.join()===[a,b,c,d].join(),"clearing manual entries leaves ordinary songs");
  p.setShuffle(true);p.playNext([x]);p.removeFromQueue(now().queue.indexOf(c));p.setShuffle(false);
  check(now().queue.join()===[a,x,b,d].join() && now().upNext===1,"unshuffle preserves next and removal");
  p.jumpTo(3);p.next();
  check(now().now.key===d && !now().playing && !devices.at(-1).playing,"Next at end stops with repeat off");
  p.cycleRepeat();p.next();
  check(now().now.key===a,"Next with repeat all wraps");
  p.cycleRepeat();devices.at(-1).notify({playing:false,isLoaded:true,didJustFinish:true,duration:60,currentTime:60});
  check(now().now.key===a && devices.at(-1).playing,"natural end repeats one");
  p.cycleRepeat();p.playList([a,b,c,d],b,false);p.playNext([x]);p.setShuffle(true);
  store.removeSongs([a,x]);p.setShuffle(false);
  check(now().pos===0 && now().upNext===0 && now().queue.join()===[b,c,d].join(),"prune earlier and priority songs while shuffled");
  const previous=devices.at(-1);
  store.removeSongs([b]);
  check(previous.removed && now().now.key===c && now().playing,"deleting playing song releases device and continues");
  previous.notify({didJustFinish:true});
  check(now().now.key===c,"old native callbacks ignored");
  devices.at(-1).notify({playing:false,isLoaded:true,duration:60,currentTime:3});
  store.removeSongs([c]);
  check(now().now.key===d && !now().playing,"deleting paused song stays paused");
  store.removeSongs([d]);
  check(!now().now && !now().playing && now().pos===-1 && !now().queue.length,"empty queue releases playback");
  await p.flushPlayback(); await store.flushSaves();
  check(JSON.parse(prefs.get("AURA2_PLAYBACK")!).queue.length===0,"empty playback persists");
  store.addSongs([songs[0],songs[5]]);
  p.playList([a,e,a],a,false);
  p.jumpTo(2);
  await p.flushPlayback();
  const reopened=load("player");
  await reopened.restore();
  check(reopened.getPlayer().pos===2 && reopened.getPlayer().now.key===a,"restore keeps duplicate occurrence");
  p.playList([a,e],e,false);p.playNext([x]);p.prev();
  check(now().queue.join()===[a,x,e].join() && now().upNext===1,"Previous preserves pending manual picks");
  const answered:string[][]=[];
  let serial=0;
  mocks["expo-crypto"]={randomUUID:()=>String(++serial)};
  mocks["expo-file-system"].Directory=class { exists=true; toString(){return "file://cache/pc";} };
  (Local as any).downloadFileAsync=async (url:string,f:Local)=>{
    disk.set(f.uri,url.endsWith("/second")?"second recording":"first recording");return f;
  };
  const transfer=load("receive");
  const oldFetch=globalThis.fetch;
  globalThis.fetch=async()=>new Response("aura");
  try {
    transfer.onAnswer((_id:string,done:string[],failed:string[])=>answered.push(done,failed));
    const incoming=["first","second"].map(f=>({name:"Same name.wav",f,sha:createHash("sha256").update(f+" recording").digest("hex")}));
    transfer.offered({id:"batch",fromName:"Test",lan:["http://example.invalid"],token:"sample",songs:incoming});
    await transfer.download("batch");
    const saved=store.getState().songs.filter((s:any)=>s.title==="Same name").map((s:any)=>disk.get(s.uri));
    check(saved.join()==="first recording,second recording","transfer keeps both recordings named identically");
    check(answered[0].length===2 && answered[1].length===0,"transfer acknowledges imported files");
    transfer.offered({id:"unsupported",fromName:"Test",lan:["http://example.invalid"],token:"sample",songs:[{f:"other",name:"track.xyz",sha:createHash("sha256").update("first recording").digest("hex")}]});
    // A fresh file whose download verifies but whose format cannot be imported.
    (Local as any).downloadFileAsync=async (_url:string,f:Local)=>{disk.set(f.uri,"unreadable");return f};
    transfer.offered({id:"declined",fromName:"Test",lan:["http://example.invalid"],token:"sample",songs:[{f:"bad",name:"track.xyz",sha:createHash("sha256").update("unreadable").digest("hex")}]});
    await transfer.download("declined");
    check(answered.at(-1)?.includes("bad"),"downloaded but unimported song reported as failed");
  } finally { globalThis.fetch=oldFetch; }
  const copy=snapshots(storage,()=>{});
  await Promise.all([copy.write("TEST",[1]),copy.write("TEST",[2]),copy.write("TEST",[3])]);
  check(prefs.get("TEST")==="[3]" && prefs.get("TEST_PREVIOUS")==="[2]","ordered writes and previous snapshot");
  prefs.set("TEST","broken");
  check(JSON.stringify(await copy.read("TEST",Array.isArray))==="[2]","corrupted primary falls back to previous");
  await copy.write("TEST",[4]);
  check(prefs.get("TEST_PREVIOUS")==="[2]","recovery keeps last good copy");
  prefs.set("BAD","{}");prefs.set("BAD_PREVIOUS","invalid");
  await assert.rejects(copy.read("BAD",Array.isArray));
  check(prefs.get("BAD")==="{}","two invalid records block startup without overwriting");
  let count=0;
  const unreliable=snapshots({...storage,async getItem(k){if(!count++)throw Error("offline");return storage.getItem(k)}},()=>{});
  check(JSON.stringify(await unreliable.read("TEST",Array.isArray))==="[4]" && count===2,"transient read retried");
  const errors:string[]=[];
  const full=snapshots({...storage,async setItem(){throw Error("disk full")}},m=>errors.push(m));
  check(!await full.write("TEST",[9]) && errors.length===1 && prefs.get("TEST")==="[4]","save failure reported and old data retained");
  for (const n of [1000,5000,10000]) {
    const ids=Array.from({length:n},(_,i)=>String(i));
    const times:number[]=[];
    for (let k=0;k<21;k++) {
      const t=performance.now();
      let q=queue.qEnqueue({queue:[...ids].reverse(),pos:0,upNext:0},["manual","manual"],true);
      q=queue.qUnshuffle(q,ids);
      q=queue.qPrune(q,id=>id!=="2",false).next;
      times.push(performance.now()-t);
      assert.equal(q.queue.length,n);assert.equal(q.queue[1],"manual");
    }
    console.log(n,"queue edit, unshuffle and prune median ms",times.sort((a,b)=>a-b)[10].toFixed(2));
  }
  console.log(passed,"iOS stability checks passed");
}
main().catch(e=>{console.error(e);process.exitCode=1;});
