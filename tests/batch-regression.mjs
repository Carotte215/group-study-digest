import assert from 'node:assert/strict';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {mkdtempSync,mkdirSync,existsSync,writeFileSync,readFileSync,rmSync} from 'node:fs';
import {spawnSync} from 'node:child_process';
import {plan,execute,validate,parallelPlan,executeParallel,validateParallel} from '../skills/group-study-digest/scripts/batch.mjs';
import {base,setup,prepare} from '../skills/group-study-digest/scripts/store.mjs';
const root=mkdtempSync(join(tmpdir(),'group-batch-'));
const data=base(root);
const options={root,aliases:{study:'Example & Study'}};
const json=(path,obj)=>writeFileSync(path,JSON.stringify(obj));
try{
  const sources=[
    {id:'wx01',platform:'wechat',group:'Unrelated',mode:'both'},
    {id:'wx02',platform:'wechat',group:'Example & Study',mode:'both',pair:true},
    {id:'wx03',platform:'wechat',group:'Paused',mode:'files'},
    {id:'qq01',platform:'qq',group:'QQ group',mode:'both'}
  ];
  mkdirSync(data,{recursive:true});
  json(join(data,'sources.json'),{sources});
  setup(data);
  mkdirSync(join(root,'bin'));writeFileSync(join(root,'bin','QuietProbe.exe'),'');
  for(const bad of ['','wx','*','all','wx03','qq01','unknown','study --collect'])assert.throws(()=>plan(options,'check',bad));
  assert.throws(()=>plan({...options,aliases:{wx01:'Example & Study'}},'check','wx01'));
  assert.throws(()=>plan(options,'other','wx01'));
  const check=plan(options,'check','STUDY');
  assert.equal(check.id,'wx02');assert.equal(check.args[0],'--check-24h');
  assert.equal(check.args[1],'--source=wx02');
  assert.ok(check.args.every(v=>!v.includes('Example')));
  const log=[];
  for(const group of [['wx01'],['wx01','wx03'],['wx02','study'],['wx01','qq01'],['wx01','wx02','wx03','wx04']])
    assert.throws(()=>parallelPlan(options,'trial',group));
  const trial=parallelPlan(options,'trial',['wx01','study']);
  assert.equal(trial.args[0],'--trial');
  assert.equal(trial.args.length,3);
  assert.ok(!trial.args.join('').includes('Example'));
  const parallelReport={parallel:true,mode:'trial',windows:2,focusChanged:false,interrupted:false,request:trial.request,
    results:trial.ids.map((id,i)=>({id,platform:'wechat',written:false,steps:3,matched:true,pauses:0,
      returnedMatch:true,restore:'position_verified',status:'trial_matched',beginMs:i*50,endMs:500+i*50}))};
  for(const change of [{request:'stale'},{interrupted:true},{results:[...parallelReport.results].reverse()},
    {results:parallelReport.results.map(r=>({...r,written:true}))}])
    assert.throws(()=>validateParallel(trial,{...parallelReport,...change}));
  let starts=0;
  await executeParallel(trial,async(cmd,args)=>{
    starts++;
    assert.equal(cmd,trial.exe);assert.deepEqual(args,trial.args);
    for(const id of trial.ids)writeFileSync(join(data,'progress-'+trial.request+'-'+id+'.jsonl'),'{"state":"paused"}\n');
    json(join(data,'probe-'+trial.request+'.json'),parallelReport);
  },s=>log.push(s));
  assert.equal(starts,1);
  const summary=JSON.parse(log.pop());
  assert.equal(summary.overlapMs,450);assert.ok(summary.allMatched&&summary.allRestored);
  assert.deepEqual(log.map(s=>JSON.parse(s)).filter(e=>e.state).map(e=>e.id),trial.ids);
  await assert.rejects(executeParallel(trial,()=>assert.fail()),/already exists/);
  const multiResume=parallelPlan(options,'resume',['wx01','wx02']);
  assert.equal(multiResume.args[0],'--collect');assert.ok(multiResume.args.includes('--resume'));
  const mismatch=parallelPlan(options,'trial',['wx01','wx02']);
  await executeParallel(mismatch,async()=>{
    const results=parallelReport.results.map(r=>r.id==='wx01'?{...r,status:'anchor_mismatch',matched:false}:r);
    json(join(data,'probe-'+mismatch.request+'.json'),{...parallelReport,request:mismatch.request,results});
  },s=>log.push(s));
  const partial=JSON.parse(log.pop());
  assert.equal(partial.overlapMs,450);assert.equal(partial.allMatched,false);assert.equal(partial.allRestored,false);
  await execute(plan(options,'plan','wx02'),()=>assert.fail(),s=>log.push(s));
  assert.equal(JSON.parse(log.pop()).launched,false);
  const now='2026-05-04T12:31:30',stamp='20260504-123130-100';
  const gen=(job,save)=>({mode:save?'collect':'check24h',stamp,request:job.request,results:[{
    platform:'wechat',id:job.id,written:save,through:now,status:'time_limit',consistency:'verified'
  }]});
  assert.throws(()=>validate(check,gen(check,true)));
  assert.throws(()=>validate(check,{...gen(check,false),request:'stale'}));
  assert.throws(()=>validate(check,{...gen(check,false),results:[{id:'wx01'}]}));
  assert.throws(()=>validate(check,{...gen(check,false),interrupted:true}));
  const reply=(job,save)=>json(join(data,'probe-'+job.request+'.json'),gen(job,save));
  await execute(check,async(cmd,args)=>{assert.equal(cmd,check.exe);assert.deepEqual(args,check.args);reply(check,false)},s=>log.push(s));
  assert.equal(JSON.parse(log.pop()).reached,false);
  assert.equal(existsSync(join(data,'study.sqlite')),false);
  await assert.rejects(execute(check,()=>assert.fail(),()=>{}));
  const resumed=plan(options,'resume','study');
  assert.equal(resumed.action,'collect');
  assert.equal(resumed.id,'wx02');
  assert.ok(resumed.args.includes('--resume'));
  assert.throws(()=>plan(options,'resume','qq01'));
  assert.throws(()=>plan(options,'resume','wx03'));
  await execute(resumed,async()=>{
    writeFileSync(join(data,'progress-'+resumed.request+'.jsonl'),['paused','checking','resumed'].map(state=>JSON.stringify({state,pausedMs:3000})).join('\n')+'\n');
    const r=gen(resumed,true);
    r.results[0].written=false;
    json(join(data,'probe-'+resumed.request+'.json'),r);
  },s=>log.push(s));
  assert.deepEqual(log.slice(-4,-1).map(s=>JSON.parse(s).state),['paused','checking','resumed']);
  const collect=plan(options,'collect','Example & Study');
  assert.ok(!collect.args.includes('--resume'));
  for(const s of sources.slice(0,2))json(join(data,'inbox',s.id,'batch-'+stamp+'.json'),{
    group:s.group,platform:s.platform,rows:[{date:'2026-05-04',time:'12:30',text:'private-'+s.id}]
  });
  let prepared;
  await execute(collect,async(cmd,args,cwd)=>{
    if(cmd===collect.exe){assert.equal(args[0],'--collect');reply(collect,true);return;}
    assert.equal(cmd,process.execPath);assert.deepEqual(args.slice(1),['prepare','--source','wx02',now]);
    const out=spawnSync(cmd,args,{cwd,encoding:'utf8'});
    assert.equal(out.status,0,out.stderr);
    prepared=JSON.parse(out.stdout);
  },s=>log.push(s));
  assert.equal(prepared.rows,1);assert.deepEqual(prepared.sources.map(s=>s.id),['wx02']);
  const content=readFileSync(join(data,'runs',prepared.run,'input.json'),'utf8');
  assert.ok(content.includes('private-wx02')&&!content.includes('private-wx01'));
  assert.ok(!readFileSync(join(data,'study.sqlite')).includes('private-wx01'));
  // A later single-window snapshot moves a separator by one minute.
  // Exclude the stale slice while retaining deliberate repetitions in the new one.
  const capturedAt=Date.parse(now+'+08:00');
  const fresh='20260504-123130-200';
  const sample={group:sources[1].group,platform:'wechat',capture:{mode:'window_text',status:'crossed_start',observedAt:now},
    rows:['earlier','private-wx02','private-wx02'].map((text,i)=>({date:'2026-05-04',time:i?'12:29':'07:00',text}))};
  json(join(data,'inbox','wx02','batch-'+fresh+'.json'),sample);
  const full=prepare(data,null,capturedAt,'wx02',fresh);
  assert.deepEqual(full.rows.map(r=>r.text),['earlier','private-wx02','private-wx02']);
  assert.equal(new Set(full.rows.map(r=>r.id)).size,3);
  assert.throws(()=>prepare(data,null,capturedAt+1000,'wx02',fresh),/does not match/);
  assert.throws(()=>prepare(data,null,capturedAt,'wx02','../batch'),/Invalid full batch/);
  assert.throws(()=>prepare(data,null,capturedAt,'wx02',stamp),/does not match/);
  const single=plan(options,'collect','wx02');
  await execute(single,async(cmd,args,cwd)=>{
    if(cmd===single.exe){
      const result=gen(single,true);
      result.stamp=fresh;
      Object.assign(result.results[0],{status:'crossed_start',from:'2026-05-03T12:31:30',earliest:'2026-05-03T12:00:00',consistency:'full'});
      json(join(data,'probe-'+single.request+'.json'),result);
      return;
    }
    assert.deepEqual(args.slice(1),['prepare','--source','wx02',now,fresh]);
    const res=spawnSync(cmd,args,{cwd,encoding:'utf8'});
    assert.equal(res.status,0,res.stderr);
    assert.equal(JSON.parse(res.stdout).rows,3);
  },s=>log.push(s));
  assert.throws(()=>prepare(data,null,Date.now(),'missing'));
  assert.ok(!log.join('').includes('private-'));
  writeFileSync(join(data,'STOP'),'');
  assert.throws(()=>plan(options,'check','study'),/STOP/);
  console.log('Single and parallel checks, scoped prepare, isolation, aliases, STOP and stale reports passed');
}finally{rmSync(root,{recursive:true,force:true})}
