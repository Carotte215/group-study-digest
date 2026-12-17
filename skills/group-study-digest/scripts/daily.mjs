import {base,setup,config,prepare,redact,stamp} from './store.mjs';
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {join} from 'node:path';
import {createHash,randomUUID} from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import defaults from './defaults.json' with {type:'json'};
const root=base();
const [action,arg]=process.argv.slice(2);
const json=f=>JSON.parse(readFileSync(f,'utf8').replace(/^\uFEFF/,''));
const write=(f,s)=>writeFileSync(f,s,{flag:'wx',encoding:'utf8'});
const sha=s=>createHash('sha256').update(s).digest('hex');
const md=s=>s.replace(/([\\_*[\]<>|`#])/g,'\\$1').replace(/\s+/g,' ').trim();
const show=x=>console.log(JSON.stringify(x,null,2));
if(action==='init') show(setup(root));
else if(action==='prepare'){
  const scoped=arg==='--source';
  if(scoped&&(!process.argv[4]||process.argv.length>7))throw Error('Expected source ID, optional observation time and full batch stamp');
  if(!scoped&&process.argv.length>4)throw Error('Unexpected argument');
  const now=scoped&&process.argv[5]?Date.parse(process.argv[5]+'+08:00'):Date.now();
  if(!Number.isFinite(now))throw Error('Invalid observation time');
  if(!scoped)setup(root);
  const report=prepare(root,scoped?undefined:arg,now,scoped?process.argv[4]:undefined,process.argv[6]);
  const data=JSON.stringify(report,null,2);
  const id=sha(data).slice(0,20);
  const folder=join(root,'runs',id+'-'+randomUUID().slice(0,8));
  mkdirSync(folder,{recursive:true});
  write(join(folder,'input.json'),data);
  show({run:folder.split(/[\\/]/).pop(),from:report.from,through:report.through,sources:report.sources,rows:report.rows.length,context:report.context.length});
}else if(action==='publish'||action==='publish-pdf'){
  if(!/^[a-f0-9]{20}-[a-f0-9]{8}$/.test(arg||''))throw Error('Bad run id');
  const folder=join(root,'runs',arg);
  const data=readFileSync(join(folder,'input.json'),'utf8');
  if(!arg.startsWith(sha(data).slice(0,20)+'-'))throw Error('Run source changed');
  const src=JSON.parse(data);
  const draft=json(join(folder,action==='publish-pdf'?'brief.json':'draft.json'));
  const language=draft.language??defaults.language;
  if(!['zh','en'].includes(language))throw Error('Expected language en or zh');
  const english=language==='en';
  const refs=new Map(src.rows.map(r=>[r.id,r]));
  const original=config(root).map(s=>s.group);
  function check(s){
    if(typeof s!=='string'||!s.trim()||original.some(v=>s.includes(v))||s!==redact(s)||/\b(?:qq|wx)\d+-[a-f0-9]{24}\b/i.test(s)||/https?:\/\/|file:|[a-z]:\\|!\[|\]\(|<[^>]*>/i.test(s))throw Error('Check empty or sensitive text, links, or identity');
    return md(s);
  }
  if(action==='publish-pdf'){
    const careerSources=english
      ? ['Firsthand interview','Firsthand job search','Secondhand account','Job posting','Recruiter Q&A']
      : ['面试亲历','求职亲历','群内转述','招聘信息','招聘方答疑'];
    const plain=(v,zhLimit,enLimit)=>{
      check(v);
      const limit=english?enLimit:zhLimit;
      if(english&&/\p{Script=Han}/u.test(v))throw Error('Translate the brief into English before publication');
      if(!v.trim()||v.length>limit||/[\x00-\x1F\x7F]/.test(v))throw Error('Invalid brief field');
      return v.trim();
    };
    const evidence=item=>{
      if(!Array.isArray(item?.refs)||!item.refs.length||item.refs.some(k=>!refs.has(k)))
        throw Error('Missing current evidence');
    };
    const list=(v=[])=>{
      if(!Array.isArray(v))throw Error('Expected a list of brief items');
      return v;
    };
    const entry=item=>{
      evidence(item);
      return {title:plain(item.title,48,96),summary:plain(item.summary,260,520)};
    };
    const discussion=item=>{
      const result=entry(item);
      const views=list(item.views);
      if(views.length>4)throw Error('Group related views before publication');
      result.views=views.map(view=>{
        evidence(view);
        return plain(view.text,140,280);
      });
      if(item.takeaway!==undefined)result.takeaway=plain(item.takeaway,130,260);
      return result;
    };
    const topics=list(draft.topics).map(discussion);
    const careers=list(draft.careers).map(item=>{
      if(!careerSources.includes(item?.source))
        throw Error('Missing or unknown career source');
      return {...discussion(item),source:item.source};
    });
    const resources=list(draft.resources).map(entry);
    if(!topics.length&&!careers.length&&!resources.length)throw Error('Missing discussion topics');
    const first=src.rows[0];
    const observed=first&&src.rows.every(r=>r.at===first.at&&[2,3].includes(r.inferred));
    const captured=src.sources.length===1&&src.sources[0].files?.length===1&&
      src.sources[0].files[0].capture?.status==='crossed_start'&&src.sources[0].files[0].accepted===src.rows.length;
    const count=src.rows.length+(src.rows.length===1?' message':' messages');
    const note=english?(
      captured?src.from.slice(5)+' to '+src.through.slice(5)+' (UTC+8)  ·  '+count+' by chat time marker':
      observed?count+' visible at '+first.at.slice(11)+' (UTC+8)  ·  Partial day':
      count+' available  ·  Some messages may be missing'
    ):captured?'北京时间 '+src.from.slice(5)+' 至 '+src.through.slice(5)+'  ·  '+src.rows.length+' 条文字，按聊天时间标签整理。':
      observed?'根据 '+first.at.slice(11)+' 看到的 '+src.rows.length+' 条文字整理，未覆盖全天。':
      '根据本次可读的 '+src.rows.length+' 条文字整理，可能有遗漏。';
    const title=plain(draft.title??(english?'Group Study Digest':'群聊日报'),28,52);
    const spec={language,title,date:src.through.slice(0,10),topics,careers,resources,note};
    if(draft.intro!==undefined)spec.intro=plain(draft.intro,140,280);
    const app=fileURLToPath(new URL('./brief.py',import.meta.url));
    const run=spawnSync(process.env.GROUP_STUDY_PYTHON||'python',[app],{
      input:Buffer.from(JSON.stringify(spec)),windowsHide:true,maxBuffer:16000000
    });
    if(run.error||run.status!==0||run.stdout.subarray(0,5).toString()!=='%PDF-')
      throw Error('PDF export failed. Check Python, ReportLab and the fonts in brief.py.');
    const dir=join(process.cwd(),'outputs');
    mkdirSync(dir,{recursive:true});
    const path=join(dir,(english?'group-study-digest-':'群聊日报-')+spec.date+'-'+arg.slice(-8)+'.pdf');
    writeFileSync(path,run.stdout,{flag:'wx'});
    show({path,topics:topics.length,careers:careers.length,resources:resources.length});
  }else{
  if(!Array.isArray(draft.cards))throw Error('Missing cards');
  const label=english
    ? {technology:'Technical question',term:'Key term',interview:'Interview',job:'Job lead',reading:'Reading'}
    : {technology:'技术问题',term:'一词深挖',interview:'面经',job:'求职线索',reading:'资料导读'};
  const allowed=new Set(Object.keys(label));
  const result=english
    ? ['# Group Study Digest · '+src.through.slice(0,10),'',src.from+' to '+src.through+' (UTC+8). See coverage below for file and window sources.','']
    : ['# 群聊学习日报 · '+src.through.slice(0,10),'','北京时间 '+src.from+' 至 '+src.through+'。按文件时间与窗口观测整理，覆盖情况见文末。',''];
  if(!draft.cards.length)result.push(english
    ? (src.rows.length?'No new items could be verified.':'No usable material was available.')
    : (src.rows.length?'本次材料里没有可核实的新条目。':'本次没有取得可用材料。'),'');
  for(const [i,c] of draft.cards.entries()){
    if(!allowed.has(c.kind)||!Array.isArray(c.refs)||!c.refs.length||c.refs.some(k=>!refs.has(k)))throw Error('Missing current evidence on card '+(i+1));
    result.push('## '+(i+1)+(english?'. ':'　')+check(c.title),'', '**'+label[c.kind]+' · '+check(c.level)+'**','',check(c.finding),'');
    if(c.explain)result.push((english?'**Background** ':'**知识补充**　')+check(c.explain),'');
    if(c.exercise)result.push((english?'**Try it** ':'**自测或行动**　')+check(c.exercise),'');
    if(c.kind==='job')result.push((english?'**Deadline** ':'**截止日期**　')+check(c.deadline||(english?'Unconfirmed':'待核实')),'');
    for(const link of c.links||[]){
      if(!/^https?:\/\/[a-z0-9.-]+(?:[/?#][^\s<>\\]*)?$/i.test(link.url)||redact(link.url)!==link.url||!['group','external'].includes(link.origin))throw Error('Check URL');
      const u=new URL(link.url);
      if(!u.hostname.includes('.')||/(\.local|\.lan|\.internal|\.test|\.home|\.invalid)$/.test(u.hostname)||/^\d+(\.\d+)*$/.test(u.hostname)||u.username||u.password)throw Error('No internal URLs');
      if(link.origin==='group'&&!c.refs.some(k=>(refs.get(k).text.match(/https?:\/\/[^\s<>"，。！？]+/gi)||[]).includes(link.url)))throw Error('Source link not present');
      const linkType=link.origin==='external'?(english?'Further reading':'延伸阅读'):(english?'Shared in chat':'群内资料');
      result.push('- '+linkType+' · ['+check(link.title)+'](<'+link.url+'>)');
    }
    const sources=[...new Set(c.refs.map(k=>k.slice(0,-25).toUpperCase()))];
    const approx=c.refs.some(k=>[2,3].includes(refs.get(k).inferred));
    result.push('',english
      ? 'Sources  '+sources.join(', ')+(approx?' · Includes messages dated by observation time':'')
      : '来源　'+sources.join('、')+(approx?' · 含按观察时间归入的片段':''),'','---','');
  }
  result.push(english?'### Coverage':'### 本次覆盖','');
  for(const s of src.sources){
    const invalid=s.files.filter(f=>!['empty_inbox','file'].includes(f.status)).length;
    const flags=[];
    if(invalid)flags.push(invalid+(english?' files to review':' 份文件待核对'));
    if(s.missing)flags.push(s.missing+(english?' missing references':' 条引用缺原文'));
    if(s.gaps)flags.push(s.gaps+(english?' possible gaps between windows':' 次窗口衔接待核对'));
    if(s.inferred)flags.push(s.inferred+(english?' timestamps from observations or labels':' 条时间来自观察或界面标签'));
    const skipped=s.files.reduce((n,f)=>n+(f.skipped||0),0)+(s.window?.skipped||0);
    if(skipped)flags.push(skipped+(english?' unparsed entries':' 个文件行或最近窗口条目未解析'));
    if(s.window?.status)flags.push(english?s.window.status.replaceAll('_',' '):({minimized:'已最小化',not_open:'未找到独立窗口',ambiguous:'同名窗口待确认',overlap_window:'片段已衔接',first_slice:'首次观察',gap_window:'未找到衔接',shifted_window:'窗口位置变化',partial_window:'历史窗口片段',no_text:'无可读文字',unknown_list:'列表格式待核对'})[s.window.status]||'窗口状态待核对');
    const coverage=english?(s.count?s.count+' candidate messages, partial coverage':'No material available'):(s.count?s.count+' 条候选文字，局部覆盖':'未取得本期材料');
    result.push('- '+s.id.toUpperCase()+(english?' · ':'　')+[coverage,...flags].join(english?', ':'，'));
  }
  result.push('',english?'Client visibility varies. Gaps can hide activity.':'窗口可见范围会随客户端变化。缺少材料的时段不代表无人发言。','');
  const out=join(process.cwd(),'outputs');
  mkdirSync(out,{recursive:true});
  const path=join(out,(english?'group-study-digest-':'群聊学习日报-')+src.through.replace(/[: ]/g,'-')+'-'+arg.slice(-8)+'.md');
  write(path,result.join('\n'));
  show({path,cards:draft.cards.length});
  }
}else throw Error('Use init, prepare [YYYY-MM-DD], publish-pdf RUN_ID, or publish RUN_ID');
