import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import ts from "typescript";
import * as sources from "../src/lib/lyricSources";
import * as lrc from "../src/lib/lrc";
import type { Song } from "../src/lib/types";

const song: Song = { id:"local", title:"First Light", artist:"North Hill", duration:184, addedAt:0, plays:0 };
const mux = {
  track: { title: song.title, artist: song.artist, duration:184, album:"Test" },
  meta: { level:"line", source:{ name:"Fixture", id:"example" } },
  lines:[{start:0,text:"alpha"},{start:12780,text:"beta"},{start:61013,text:"gamma"}],
};
const lr = {
  id:7,trackName:song.title,artistName:song.artist,duration:184,plainLyrics:"alpha\nbeta\ngamma",
  syncedLyrics:"[00:00.00]alpha\n[00:12.78]beta\n[01:01.013]gamma",
};
const ovh = { lyrics: "Fictional fixture text for testing the plain lyrics service." };
let passed=0;
function check(ok: unknown, label: string) { assert(ok,label); passed++; console.log("PASS",label); }
const realFetch=globalThis.fetch;
const calls:URL[]=[];
function respond(sites: Record<string,unknown>) {
  calls.length=0;
  globalThis.fetch=async(input,options)=>{
    const url=new URL(String(input));
    calls.push(url);
    const response=sites[url.host];
    if (options?.signal?.aborted || response instanceof Error) throw Error("Network unavailable");
    if (response instanceof Response) return response.clone();
    return response===undefined ? new Response(null,{status:404}) : Response.json(response);
  };
}
const LR="lrclib.net", MUX="api.lrcmux.dev", OVH="api.lyrics.ovh";
const target=sources.defaultQuery(song);

async function main() {
  const hit=sources.muxItem(mux)[0];
  check(hit.source==="LRCMux · Fixture" && hit.provider==="LRCMux","display underlying LRCMux source");
  const parsed=lrc.parse(hit.synced)!;
  check(parsed.timed && parsed.lines[0].t===0 && parsed.lines[1].t===12.78 && parsed.lines[2].t===61.013,"millisecond timestamps, including zero");
  check(lrc.parse("[offset:250]\n"+hit.synced)?.lines[1].t===12.53,"embedded LRC offset");
  check(!sources.muxItem({...mux,meta:{level:"none"}})[0].synced,"plain lyrics stay untimed");
  check(!sources.muxItem({...mux,lines:[...mux.lines,{text:"missing time"}]})[0].synced,"missing times fall back to plain");
  check(!sources.muxItem({...mux,lines:[...mux.lines,{start:240000,text:"past end"}]})[0].synced,"timestamps beyond recording are rejected");
  check(!sources.muxItem({...mux,lines:[...mux.lines,{start:4000,text:"out of order"}]})[0].synced,"out-of-order timing becomes plain");
  check(!sources.muxItem({...mux,meta:{instrumental:true}}).length,"instrumental does not produce lyrics");
  check(!sources.muxItem({...mux,lines:[]}).length,"empty response has no match");
  respond({[LR]:[{...lr,duration:294},{...lr,id:10,artistName:"Someone Else"}],[MUX]:mux,[OVH]:ovh});
  const states:number[]=[];
  const full=await sources.searchLyrics(song,target,undefined,s=>states.push(s.waiting.length));
  check(full.hits[0].provider==="LRCMux" && full.hits.length===4,"close timed result wins over wrong artist or length");
  check(states.join()==="3,2,1,0","manual results arrive one provider at a time");
  check(calls.some(u=>u.host===OVH && u.pathname==="/v1/North%20Hill/First%20Light"),"artist and title sent to plain service");
  respond({});
  await sources.searchLyrics(song,"Café + 1 - 小雨");
  check(calls.some(u=>u.host===MUX&&u.searchParams.get("title")==="小雨"&&u.searchParams.get("artist")==="Café + 1"),"manual search handles corrected Unicode tags");
  respond({[LR]:[lr],[MUX]:new Error()});
  const partial=await sources.searchLyrics(song,target);
  check(partial.failed.join()==="LRCMux"&&partial.hits[0].source==="LRCLIB","one source failing does not discard other results");
  respond({[LR]:new Error(),[MUX]:mux});
  check((await sources.findFor(song))?.synced===hit.synced,"LRCMux auto fallback");
  respond({[LR]:lr,[MUX]:mux});
  check((await sources.findFor({...song,album:"Test"}))?.provider==="LRCLIB" && calls.length===1,"exact timed result needs no fallback");
  respond({[LR]:[lr],[MUX]:mux});
  check((await sources.findFor({...song,duration:undefined}))?.synced===undefined,"unknown recording length never auto-saves timestamps");
  respond({[LR]:[{...lr,trackName:"First Light (Live)"}],[MUX]:{...mux,track:{...mux.track,artist:"Wrong"}}});
  check(!await sources.findFor(song),"alternate version and wrong artist rejected");
  respond({[LR]:[{...lr,duration:190}]});
  const drift=await sources.findFor(song);
  check(!!drift?.plain&&!drift.synced,"six-second mismatch keeps only words");
  respond({[LR]:[],[MUX]:{},[OVH]:ovh});
  check((await sources.findFor(song))?.provider==="lyrics.ovh","malformed timed provider cannot block plain fallback");
  respond({[LR]:[],[OVH]:ovh});
  check(!await sources.findFor({...song,title:"First Light (Live)"})&&!calls.some(u=>u.host===OVH),"unverified plain fallback skipped on special versions");
  respond({[LR]:[lr]});
  check(!await sources.findFor({...song,artist:"Unknown Artist"})&&!calls.length,"unknown artist requires manual review");
  respond({[LR]:new Error(),[MUX]:new Error(),[OVH]:new Error()});
  await assert.rejects(sources.findFor(song));
  check(calls.length===3,"outage does not signal a permanent miss");

  // Use the actual state wrappers with a small in-memory store.
  let current={...song};
  const jobs:any[]=[];
  const deps:Record<string,unknown>={
    "./lrc":lrc, "./lyricSources":sources, react:{},
    "./jobs":{say(){},setJob(j:unknown){jobs.push(j)}},
    "./store":{getSong:()=>current,updateSong:(_:string,patch:Partial<Song>)=>{current={...current,...patch}},
      getState:()=>({songs:[current,{...song,id:"two"}]})},
  };
  function module(name:string) {
    const js=ts.transpileModule(readFileSync("src/lib/"+name+".ts","utf8"),{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS}}).outputText;
    const out:any={};
    new Function("exports","require",js)(out,(id:string)=>{assert(id in deps,id);return deps[id]});
    return out;
  }
  const lyrics=module("lyrics");
  deps["./lyrics"]=lyrics;
  respond({[LR]:[lr]});
  const first=lyrics.autoFind(song.id);
  check(first===lyrics.autoFind(song.id),"simultaneous auto requests coalesce");
  current.lyrics="My own words";
  await first;
  check(current.lyrics==="My own words","manual edit during search wins");
  current={...song,lyricsChecked:Date.now()};
  respond({[MUX]:mux});
  await lyrics.autoFind(song.id);
  check(calls.length===0,"recent misses skipped on ordinary playback");
  await lyrics.autoFind(song.id,true);
  check(current.lyricsFrom===hit.source && current.lyrics===hit.synced,"explicit rescan retries old misses and records source");
  current.lyricOffset=2;
  lyrics.saveFound(song.id,hit,true);
  check(current.lyricOffset===0&&current.lyrics===hit.plain,"words only choice resets previous timing");
  current={...song};
  respond({[LR]:new Error(),[MUX]:new Error(),[OVH]:new Error()});
  await lyrics.autoFind(song.id);
  check(!current.lyricsChecked,"outage can retry next play");
  const batch=module("lyricScan");
  respond({[LR]:[lr]});
  const work=batch.scanLyrics();
  await batch.scanLyrics();
  await work;
  check(jobs.some(j=>j?.label==="Stopping lyric search")&&jobs.at(-1)===null&&calls.length===2,"second tap stops scan after one track");
  respond({[MUX]:new Response("",{status:429,headers:{"Retry-After":"120"}}),[LR]:[lr]});
  await sources.searchLyrics(song,target);
  const second=await sources.searchLyrics(song,target);
  check(calls.filter(u=>u.host===MUX).length===1&&second.hits[0].source==="LRCLIB","rate limit pauses only the busy provider");
  console.log(passed,"iPhone lyrics checks passed");
}
main().catch(e=>{console.error(e);process.exitCode=1;}).finally(()=>{globalThis.fetch=realFetch;});
