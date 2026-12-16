// One explicit, local Windows batch. Test mode never invokes prepare.
import {spawn} from 'node:child_process';
import {createHash,randomBytes} from 'node:crypto';
import {existsSync,readFileSync} from 'node:fs';
import {dirname,isAbsolute,join,resolve} from 'node:path';
import {fileURLToPath} from 'node:url';
import {base,config} from './store.mjs';

const script=fileURLToPath(import.meta.url);
const scripts=dirname(script);
const read=f=>JSON.parse(readFileSync(f,'utf8').replace(/^\uFEFF/,''));
const key=x=>x.trim().toLowerCase();
export function workspace(){
  const local=join(scripts,'..','local.json');
  if(!existsSync(local))return {root:resolve(scripts,'../../..')};
  const options=read(local);
  if(!isAbsolute(options.root))throw Error('Expected an absolute project path');
  return options;
}
export function plan(options,action,target){
  if(!['check','collect','resume','plan'].includes(action)||typeof target!=='string'||!target.trim())throw Error('Expected check, collect, resume or plan and one target');
  const resume=action==='resume';
  if(resume)action='collect';
  const {root,aliases={}}=options;
  const data=base(root);
  if(existsSync(join(data,'STOP')))throw Error('Paused by STOP');
  const requested=key(target);
  const mapped=Object.entries(aliases).filter(([a])=>key(a)===requested).map(([,g])=>g);
  const all=config(data);
  const matches=all.filter(s=>s.platform==='wechat'&&(key(s.id)===requested||key(s.group)===requested||mapped.includes(s.group)));
  if(mapped.length>1||matches.length!==1||(mapped.length&&matches[0].group!==mapped[0]))throw Error('Unknown or ambiguous WeChat source');
  const s=matches[0];
  if(s.mode==='files'||(action==='collect'&&s.mode!=='both'))throw Error('Source not enabled for this action');
  const binding=createHash('sha256').update([s.id,s.platform,s.group,s.mode,s.pair===true?'1':'0'].join('\n')).digest('hex');
  const request=randomBytes(16).toString('hex');
  return {root,data,id:s.id,exe:join(root,'bin','QuietProbe.exe'),action,request,
    args:[action==='collect'?'--collect':'--check-24h','--source='+s.id,'--binding='+binding,'--request='+request,...(resume?['--resume']:[])]};
}
export function validate(job,report){
  const [r]=report.results||[];
  if(report.request!==job.request||report.mode!==(job.action==='collect'?'collect':'check24h')||
     report.results?.length!==1||r?.id!==job.id||r.platform!=='wechat'||report.interrupted||report.focusChanged||
     (job.action!=='collect'&&r.written!==false))throw Error('Batch interrupted or report mismatch');
  return r;
}
export function parallelPlan(options,action,targets){
  if(!['trial','check','collect','resume'].includes(action)||!Array.isArray(targets)||targets.length<2||targets.length>3)
    throw Error('Supply two or three explicit WeChat sources');
  const jobs=targets.map(target=>plan(options,action==='trial'?'check':action,target));
  const ids=jobs.map(j=>j.id);
  if(new Set(ids).size!==ids.length)throw Error('Duplicate WeChat source');
  const {exe,root,data,request}=jobs[0];
  const bindings=jobs.map(j=>j.id+':'+j.args[2].slice('--binding='.length));
  const mode=action==='trial'?'trial':jobs[0].action==='collect'?'collect':'check24h';
  const args=[mode==='trial'?'--trial':jobs[0].args[0],'--parallel='+bindings.join(','),'--request='+request];
  if(action==='resume')args.push('--resume');
  if(action==='collect'&&ids.some(id=>existsSync(join(data,'checkpoints',id+'.json'))))
    throw Error('Existing checkpoint. Resume that source first.');
  return {exe,root,data,request,ids,mode,args};
}
export function validateParallel(job,report){
  if(report.request!==job.request||report.parallel!==true||report.mode!==job.mode||
     report.interrupted!==false||report.focusChanged!==false||!Array.isArray(report.results)||
     report.results.length!==job.ids.length||report.results.some((r,i)=>r?.id!==job.ids[i]||
       r.platform!=='wechat'||typeof r.written!=='boolean'||(job.mode!=='collect'&&r.written)))
    throw Error('Parallel batch interrupted or report mismatch');
  if(job.mode!=='trial'&&!job.args.includes('--resume')&&
     new Set(report.results.map(r=>r.through).filter(Boolean)).size>1)throw Error('Inconsistent batch time');
  return report.results;
}
export async function executeParallel(job,runner=run,log=console.log){
  const {exe,args,root,data,request,ids,mode}=job;
  if(!existsSync(exe))throw Error('Build native/build.ps1 first');
  const file=join(data,'probe-'+request+'.json');
  const channels=ids.map(id=>({id,path:join(data,'progress-'+request+'-'+id+'.jsonl'),sent:0}));
  if(existsSync(file)||channels.some(c=>existsSync(c.path)))throw Error('Request already exists');
  log(JSON.stringify({ids,mode,request}));
  function flush(){
    for(const c of channels){
      if(!existsSync(c.path))continue;
      const lines=readFileSync(c.path,'utf8').split('\n').slice(0,-1);
      for(;c.sent<lines.length;c.sent++){
        const {page,total,earliest,elapsedMs,state,pausedMs}=JSON.parse(lines[c.sent]);
        log(JSON.stringify({id:c.id,page,total,earliest,elapsedMs,state,pausedMs}));
      }
    }
  }
  const timer=setInterval(()=>{try{flush()}catch{/* retried on completion */}},1500);
  try{await runner(exe,args,root,'ignore')}finally{clearInterval(timer)}
  flush();
  const report=read(file);
  const results=validateParallel(job,report);
  if(mode==='trial'){
    const completed=report.windows===ids.length&&results.every(r=>r.steps===3&&
      !r.pauses&&Number.isFinite(r.beginMs)&&Number.isFinite(r.endMs));
    const overlapMs=completed?Math.max(0,Math.min(...results.map(r=>r.endMs))-Math.max(...results.map(r=>r.beginMs))):null;
    const allMatched=completed&&results.every(r=>r.status==='trial_matched'&&r.matched&&r.returnedMatch);
    const allRestored=allMatched&&results.every(r=>r.restore==='position_verified');
    log(JSON.stringify({windows:report.windows,overlapMs,allMatched,allRestored,results}));
    return results;
  }
  for(const r of results){
    const reached=r.status==='crossed_start'&&!!r.earliest&&r.earliest<r.from&&
      ['full','verified'].includes(r.consistency)&&r.restore!=='interrupted';
    log(JSON.stringify({reached,coverage:'partial',result:r}));
    if(!r.written||r.restore==='interrupted')continue;
    if(!/^\d{8}-\d{6}-\d{3}$/.test(report.stamp)||!existsSync(join(data,'inbox',r.id,'batch-'+report.stamp+'.json')))throw Error('Missing batch');
    await runner(process.execPath,[join(scripts,'daily.mjs'),'prepare','--source',r.id,r.through,...(reached?[report.stamp]:[])],root,'inherit');
  }
  return results;
}
async function run(cmd,args,root,stdio){
  return new Promise((ok,fail)=>{
    const p=spawn(cmd,args,{cwd:root,windowsHide:true,shell:false,stdio});
    p.on('error',fail);
    p.on('close',code=>code===0?ok():fail(Error('Local batch stopped, exit '+code)));
  });
}
export async function execute(job,runner=run,log=console.log){
  const {exe,action,id,data,root,request}=job;
  if(action==='plan'){log(JSON.stringify({id,ready:existsSync(exe),hours:24,launched:false}));return;}
  if(!['check','collect'].includes(action)||!existsSync(exe))throw Error('Build native/build.ps1 first');
  const progress=join(data,'progress-'+request+'.jsonl');
  const file=join(data,'probe-'+request+'.json');
  if(existsSync(progress)||existsSync(file))throw Error('Request already exists');
  log(JSON.stringify({id,action,request}));
  let sent=0;
  function flush(){
    if(!existsSync(progress))return;
    const lines=readFileSync(progress,'utf8').split('\n').slice(0,-1);
    for(;sent<lines.length;sent++){
      const {page,total,earliest,overlap,rowsRead,elapsedMs,state,pausedMs}=JSON.parse(lines[sent]);
      log(JSON.stringify({page,total,earliest,overlap,rowsRead,elapsedMs,state,pausedMs}));
    }
  }
  const timer=setInterval(()=>{try{flush()}catch{/* retry after the atomic final report */}},1500);
  try{await runner(exe,job.args,root,'ignore')}finally{clearInterval(timer)}
  flush();
  const report=read(file);
  const r=validate(job,report);
  const reached=r.status==='crossed_start'&&!!r.earliest&&r.earliest<r.from&&
    ['full','verified'].includes(r.consistency)&&r.restore!=='interrupted';
  log(JSON.stringify({reached,coverage:'partial',result:r}));
  if(action!=='collect'||!r.written||r.restore==='interrupted')return r;
  if(!/^\d{8}-\d{6}-\d{3}$/.test(report.stamp)||!existsSync(join(data,'inbox',id,'batch-'+report.stamp+'.json')))throw Error('Missing batch');
  await runner(process.execPath,[join(scripts,'daily.mjs'),'prepare','--source',id,r.through,...(reached?[report.stamp]:[])],root,'inherit');
  return r;
}
if(process.argv[1]&&resolve(process.argv[1])===script){
  try{
    if(process.argv[2]==='parallel'){
      if(process.platform!=='win32')throw Error('Windows required');
      await executeParallel(parallelPlan(workspace(),process.argv[3],process.argv.slice(4)));
    }else{
      if(process.argv.length!==4)throw Error('Supply one action (plan, check, collect, resume) and one source');
      const job=plan(workspace(),...process.argv.slice(2));
      if(job.action!=='plan'&&process.platform!=='win32')throw Error('Windows required');
      await execute(job);
    }
  }catch(e){
    console.error(e instanceof SyntaxError?'Invalid local JSON':e.message);
    process.exitCode=1;
  }
}
