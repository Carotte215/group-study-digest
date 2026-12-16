import {createHash} from 'node:crypto';
import {DatabaseSync} from 'node:sqlite';
import {resolve,join} from 'node:path';
import {mkdirSync,readFileSync,existsSync,lstatSync,writeFileSync,readdirSync} from 'node:fs';
import {observe} from './window.mjs';

const hash=(...parts)=>createHash('sha256').update(JSON.stringify(parts)).digest('hex');
export const stamp=(ms=Date.now())=>new Date(ms+8*3600000).toISOString().slice(0,16).replace('T',' ');
export const validDay=d=>typeof d==='string' && /^\d{4}-\d\d-\d\d$/.test(d)&&Number.isFinite(Date.parse(d))&&new Date(d).toISOString().slice(0,10)===d;
export const base=(cwd=process.cwd())=>resolve(cwd,'work','group-study');
const read=f=>JSON.parse(readFileSync(f,'utf8').replace(/^\uFEFF/,''));
export function config(root){
  const {sources}=read(join(root,'sources.json'));
  if(!Array.isArray(sources))throw Error('Invalid sources');
  const ids=new Set(),groups=new Set();
  for(const s of sources){
    if(!s||typeof s.id!=='string'||!/^[a-z][a-z0-9_-]{1,25}$/.test(s.id)||!['wechat','qq'].includes(s.platform)||
      !['files','window','both'].includes(s.mode)||typeof s.group!=='string'||!s.group.trim()||s.group!==s.group.trim()||/[\r\n\0]/.test(s.group))throw Error('Invalid source');
    const h=hash(s.platform,s.group);
    if(ids.has(s.id)||groups.has(h))throw Error('Duplicate channel');
    ids.add(s.id);groups.add(h);
  }
  return sources;
}
export function setup(root){
  mkdirSync(root,{recursive:true});
  const f=join(root,'sources.json');
  if(!existsSync(f))writeFileSync(f,'{"sources":[]}\n',{flag:'wx'});
  const src=config(root);
  for(const s of src)if(s.mode!=='window')mkdirSync(join(root,'inbox',s.id),{recursive:true});
  return src.map(s=>({id:s.id,platform:s.platform,mode:s.mode}));
}
export function redact(input){
  return input.replace(/\b(?:[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}|wxid_[\w-]+)\b/g,'[联系信息]')
    .replace(/(?<!\d)1[3-9]\d{9}(?!\d)/g,'[手机]')
    .replace(/(?:微信号|QQ号|入群码|邀请码|会议口令|密码|passcode|api[_-]?key|access[_-]?token)\s*[:=：]?\s*[A-Za-z0-9_.-]{4,}/ig,'[私密信息]')
    .replace(/https?:\/\/[^\s<>"，。！？]+/ig,x=>/meeting\.tencent|zoom\.us\/j|(?:[?&])(?:sign(?:ature)?|auth|token|ticket|access_token|secret|key|invite|password|pwd|rkey)=/i.test(x)?'[私密链接]':x);
}
function dbOpen(root,src){
  const db=new DatabaseSync(join(root,'study.sqlite'));
  db.exec('PRAGMA busy_timeout=3000; CREATE TABLE IF NOT EXISTS channels (id TEXT PRIMARY KEY, binding TEXT NOT NULL); CREATE TABLE IF NOT EXISTS messages (mid TEXT PRIMARY KEY, ch TEXT, at TEXT, body TEXT, parent TEXT, inferred INTEGER, origin TEXT); CREATE INDEX IF NOT EXISTS by_time ON messages(ch,at); CREATE TABLE IF NOT EXISTS scans (ch TEXT, seen TEXT, method TEXT, status TEXT, total INTEGER, added INTEGER, skipped INTEGER, tail TEXT);');
  for(const s of src){
    const binding=hash(s.platform,s.group);
    db.prepare('INSERT OR IGNORE INTO channels VALUES(?,?)').run(s.id,binding);
    if(db.prepare('SELECT binding FROM channels WHERE id=?').get(s.id).binding!==binding){db.close();throw Error('Source changed. Give the new group a new id.')}
  }
  return db;
}
export function parseFile(filename,source,requirePlatform=false){
  const data=readFileSync(filename,'utf8').replace(/^\uFEFF/,'');
  if(filename.toLowerCase().endsWith('.json')){
    const doc=JSON.parse(data);
    if(doc.group!==source.group||(requirePlatform||doc.platform!==undefined)&&doc.platform!==source.platform||!Array.isArray(doc.rows)||
      (doc.capture?.group!==undefined&&doc.capture.group!==source.group)||
      doc.rows.some(r=>!r||typeof r!=='object'||r.group!==undefined&&r.group!==source.group||r.platform!==undefined&&r.platform!==source.platform))throw Error('source_mismatch');
    if(doc.capture?.rowsDigest){
      const sort=v=>Array.isArray(v)?v.map(sort):v&&typeof v==='object'?Object.fromEntries(Object.keys(v).sort().map(k=>[k,sort(v[k])])):v;
      if(createHash('sha256').update(JSON.stringify(sort(doc.rows))).digest('hex')!==doc.capture.rowsDigest)throw Error('checksum_mismatch');
    }
    const native=['window_text','window_ocr'].includes(doc.capture?.mode);
    const evidence=native?{mode:doc.capture.mode,observedAt:doc.capture.observedAt,status:doc.capture.status,undated:doc.capture.undated,media:doc.capture.media}:null;
    return {rows:doc.rows,status:'file',skipped:0,native,evidence};
  }
  const lines=data.split(/\r?\n/);
  // A compulsory header prevents dragging one group's plain text into another.
  if(lines.shift()?.trim()!==source.platform+'|'+source.group)throw Error('source_mismatch');
  let skipped=0;
  const rows=[];
  for(const line of lines){
    if(!line.trim())continue;
    const m=line.match(/^\[?(\d{4}-\d\d-\d\d)[ T](\d\d?:\d\d(?::\d\d)?)\]?\s+([^:：\t]{1,100})[:：\t]\s*(.+)$/);
    if(!m){skipped++;continue}
    rows.push({date:m[1],time:m[2],sender:m[3].trim(),text:m[4]});
  }
  return {rows,status:'file',skipped};
}
function norm(batch,s){
  const ids=new Map(),mult=new Map(),out=[];
  let skip=batch.skipped||0;
  for(const r of batch.rows){
    if(!validDay(r.date)||typeof r.text!=='string'||!r.text.trim()||typeof r.time!=='string'||!/^([01]?\d|2[0-3]):[0-5]\d(?::[0-5]\d)?$/.test(r.time)){skip++;continue}
    const when=r.date+' '+r.time.replace(/^(\d):/,'0$1:').slice(0,5);
    const content=r.text.trim().replace(/\r\n/g,'\n');
    const sig=hash(s.id,when,String(r.sender??'').trim(),content);
    const n=1+(mult.get(sig)??0);mult.set(sig,n);
    const mid=s.id+'-'+hash(sig,n).slice(0,24);
    if(r.id!=null){if(ids.has(String(r.id)))throw Error('duplicate_id');ids.set(String(r.id),mid)}
    out.push({mid,when,text:redact(content),reply:r.reply_to,inferred:batch.native?4:r.inferred===true});
  }
  for(const r of out)r.parent=r.reply==null?null:(ids.get(String(r.reply))??'?');
  return {out,skip};
}
function liveRows(db,s,batch,now){
  const prev=db.prepare("SELECT tail FROM scans WHERE ch=? AND method='chat' AND total>0 ORDER BY rowid DESC LIMIT 1").get(s.id);
  const past=prev?JSON.parse(prev.tail):[];
  const keys=batch.rows.map(r=>hash(s.id,r.sender,r.text));
  // Use the longest unique suffix, preserving repeats within the same minute.
  let n=0,offset=-1;
  const eq=(arr,i,seq)=>seq.every((v,j)=>v===arr[i+j]);
  const old=past.map(r=>r[0]);
  if(old.length&&old.length===keys.length&&eq(keys,0,old)){offset=0;n=keys.length}
  else for(let i=Math.min(old.length,keys.length);i>=2;i--){
    const seq=old.slice(-i);
    if(new Set(seq).size<2)continue;
    const starts=keys.map((_,k)=>k).filter(k=>eq(keys,k,seq));
    if(starts.length===1&&old.filter((_,k)=>eq(old,k,seq)).length===1){
      n=i;offset=starts[0];break;
    }
  }
  const status=!keys.length?batch.status:!past.length?'first_slice':!n?'gap_window':offset>0?'shifted_window':'overlap_window';
  const ticket=db.prepare('SELECT coalesce(max(rowid),0)+1 v FROM scans').get().v;
  const out=batch.rows.map((r,i)=>{
    const saved=n&&i>=offset&&i<offset+n?past[old.length-n+i-offset]:null;
    const mid=saved?saved[1]:s.id+'-'+hash('chat',keys[i],ticket,i,now).slice(0,24);
    const m=r.marker;
    const valid=m&&validDay(m.date)&&(m.date+' '+m.time)<=now;
    const when=valid?m.date+' '+m.time:now;
    return {mid,when,text:redact(r.text),parent:null,inferred:valid?4:n&&i>=offset+n?3:2};
  });
  return {out,skip:batch.skipped,status,tail:out.map((r,i)=>[keys[i],r.mid])};
}
function ingest(db,s,batch,origin,now){
  const chat=batch.kind==='chat';
  if(chat)origin='chat';
  const normed=chat?liveRows(db,s,batch,now):norm(batch,s);
  const {out,skip}=normed;
  let added=0;
  const prev=origin==='window'?db.prepare("SELECT tail FROM scans WHERE ch=? AND method='window' AND total>0 ORDER BY rowid DESC LIMIT 1").get(s.id):null;
  const tail=prev?JSON.parse(prev.tail):[];
  const mids=out.map(r=>r.mid);
  const matches=tail.length?mids.filter((_,i)=>tail.every((v,j)=>v===mids[i+j])).length:0;
  const status=chat?normed.status:origin==='window'&&tail.length&&out.length?(matches===1&&tail.length>=2?'overlap_window':'gap_window'):batch.status;
  db.exec('BEGIN IMMEDIATE');
  try{
    const insert=db.prepare('INSERT OR IGNORE INTO messages VALUES(?,?,?,?,?,?,?)');
    for(const m of out){
      added+=Number(insert.run(m.mid,s.id,m.when,m.text,m.parent,+m.inferred,origin).changes);
      if(m.parent&&m.parent!=='?')db.prepare("UPDATE messages SET parent=? WHERE mid=? AND (parent IS NULL OR parent='?')").run(m.parent,m.mid);
      if(!m.inferred)db.prepare('UPDATE messages SET inferred=0 WHERE mid=? AND inferred=1').run(m.mid);
    }
    db.prepare('INSERT INTO scans VALUES(?,?,?,?,?,?,?,?)').run(s.id,now,origin,status,out.length,added,skip,JSON.stringify(normed.tail??mids.slice(-3)));
    db.exec('COMMIT');
  }catch(e){db.exec('ROLLBACK');throw e}
  return {id:s.id,origin,status,accepted:out.length,added,skipped:skip,...(batch.evidence?{capture:batch.evidence}:{})};
}
function selected(all,id){
  if(id===undefined)return all;
  const subset=all.filter(s=>s.id===id);
  if(subset.length!==1)throw Error('Unknown source');
  return subset;
}
export function files(root,onlyId){
  const all=config(root),src=selected(all,onlyId),db=dbOpen(root,src),result=[];
  try{
    for(const s of src.filter(s=>s.mode!=='window')){
      const folder=join(root,'inbox',s.id);
      if(!existsSync(folder)){result.push({id:s.id,status:'missing_inbox'});continue}
      if(lstatSync(folder).isSymbolicLink()||lstatSync(join(root,'inbox')).isSymbolicLink())throw Error('Linked inbox');
      const list=readdirSync(folder,{withFileTypes:true}).filter(f=>f.isFile()&&/\.(txt|json)$/i.test(f.name));
      if(!list.length)result.push({id:s.id,status:'empty_inbox'});
      for(const [index,f] of list.entries()){
        try{result.push({...ingest(db,s,parseFile(join(folder,f.name),s,all.some(other=>other.id!==s.id&&other.group===s.group)),'file',stamp()),index:index+1})}
        catch(e){
          const status=['source_mismatch','duplicate_id','checksum_mismatch'].includes(e.message)?e.message:'invalid_file';
          result.push({id:s.id,status,index:index+1});
        }
      }
    }
    return result;
  }finally{db.close()}
}
export async function windows(sky,root,ids,{save=false}={}){
  if(!Array.isArray(ids)||!ids.length||typeof save!=='boolean')throw Error('Explicit source ids required');
  const src=config(root),subset=src.filter(s=>ids.includes(s.id)&&s.mode!=='files');
  if(subset.length!==ids.length)throw Error('Unknown, duplicated or disabled source');
  const db=save?dbOpen(root,subset):null,result=[];
  try{
    for(const s of subset){
      const day=stamp().slice(0,10);
      let batch;
      try { batch=await observe(sky,s,day) }
      catch(e) {
        if(!/window is minimized/i.test(e.message)) throw e;
        batch={status:'minimized',rows:[],skipped:0};
      }
      if(stamp().slice(0,10)!==day)throw Error('Date changed, retry after midnight');
      if(save)result.push(ingest(db,s,batch,'window',stamp()));
      else result.push({id:s.id,status:batch.status,rows:batch.rows.length,skipped:batch.skipped,markers:batch.rows.filter(r=>r.marker).length,matched:batch.rows.filter(r=>r.matchedTime).length});
    }
    return result;
  }finally{db?.close()}
}
export function prepare(root,date,now=Date.now(),onlyId,fullBatch){
  const src=selected(config(root),onlyId);
  if(date&&!validDay(date))throw Error('Bad date');
  const cutoff=stamp(now),from=date?date+' 00:00':stamp(now-86400000);
  const to=date?date+' 23:59':cutoff;
  if(from>cutoff)throw Error('Future date');
  const through=to<cutoff?to:cutoff;
  const report={from,through,sources:[],rows:[],context:[]};
  // A verified 24-hour capture is a single ordered snapshot. Reloading older
  // partial captures can shift the same text to different separator minutes.
  // Keep the history intact, but use this batch alone for the live report.
  if(fullBatch!==undefined){
    if(!onlyId||date||src.length!==1||src[0].platform!=='wechat'||src[0].mode!=='both'||
       !/^\d{8}-\d{6}-\d{3}$/.test(fullBatch))throw Error('Invalid full batch');
    const s=src[0],inbox=join(root,'inbox'),folder=join(inbox,s.id),path=join(folder,'batch-'+fullBatch+'.json');
    if([inbox,folder,path].some(p=>lstatSync(p).isSymbolicLink())||!lstatSync(path).isFile())throw Error('Invalid batch path');
    const batch=parseFile(path,s,true);
    if(batch.evidence?.mode!=='window_text'||batch.evidence.status!=='crossed_start'||
       Date.parse(batch.evidence.observedAt+'+08:00')!==now)throw Error('Capture does not match request');
    const {out,skip}=norm(batch,s);
    if(skip||!out.length||out.some((r,i)=>r.when<from||r.when>through||(i>0&&r.when<out[i-1].when)))
      throw Error('Invalid capture times or rows');
    const db=dbOpen(root,src);
    let file;
    try{file=ingest(db,s,batch,'file',stamp())}finally{db.close()}
    report.rows=out.map(r=>({id:r.mid,at:r.when,text:r.text,parent:r.parent,inferred:r.inferred,origin:'file'}));
    report.sources.push({id:s.id,platform:s.platform,count:out.length,first:out[0].when,last:out.at(-1).when,
      coverage:'partial',missing:0,inferred:out.length,window:null,gaps:0,files:[file]});
    return report;
  }
  const imported=files(root,onlyId),db=dbOpen(root,src);
  try{
    const context=new Map();
    for(const s of src){
      const rows=db.prepare('SELECT mid id,at,body text,parent,inferred,origin FROM messages WHERE ch=? AND at>=? AND at<=? ORDER BY at,rowid').all(s.id,from,through);
      const current=new Map(rows.map(r=>[r.id,r]));
      const parentQuery=db.prepare('SELECT mid id,at,body text,parent,inferred,origin FROM messages WHERE ch=? AND mid=? AND at<?');
      let missing=0;
      for(const r of rows){
        if(!r.parent)continue;
        let item=r;
        const visited=new Set([r.id]);
        while(item.parent){
          const key=item.parent;
          const parent=current.get(key)||context.get(key)||parentQuery.get(s.id,key,from);
          if(visited.size>8||visited.has(key)||!parent||parent.at>item.at){
            missing++;r.incompleteThread=true;
            if(item===r)r.parent='?';
            break;
          }
          visited.add(key);
          if(!current.has(key))context.set(key,parent);
          item=parent;
        }
      }
      const win=db.prepare("SELECT seen,status,total,skipped,added FROM scans WHERE ch=? AND method IN ('window','chat') AND seen>=? AND seen<=? ORDER BY rowid DESC LIMIT 1").get(s.id,from,through);
      const gaps=db.prepare("SELECT count(*) n FROM scans WHERE ch=? AND status IN ('gap_window','shifted_window') AND seen>=? AND seen<=?").get(s.id,from,through).n;
      const inputs=imported.filter(r=>r.id===s.id);
      report.sources.push({id:s.id,platform:s.platform,count:rows.length,first:rows[0]?.at,last:rows.at(-1)?.at,coverage:rows.length?'partial':'no_material',missing,inferred:rows.filter(r=>r.inferred).length,window:win||null,gaps,files:inputs});
      report.rows.push(...rows);
    }
    report.context=[...context.values()];
    report.rows.sort((a,b)=>a.at.localeCompare(b.at));
    return report;
  } finally {db.close()}
}
