// Explicit one-shot CLI. Never called by npm test or installation.
import {spawnSync} from 'node:child_process';
import {resolve,join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {existsSync,readFileSync,readdirSync} from 'node:fs';
const root=fileURLToPath(new URL('../',import.meta.url));
const dir=join(root,'work','group-study');
const exe=join(root,'bin','QuietProbe.exe');
if(process.platform!=='win32'||!existsSync(exe))throw Error('Build native/build.ps1 on Windows first');
if(!existsSync(join(dir,'sources.json')))throw Error('Run npm run init and configure local sources first');
if(existsSync(join(dir,'STOP')))throw Error('Paused by STOP');
const names=()=>readdirSync(dir).filter(f=>/^probe-\d{8}-\d{6}-\d{3}\.json$/.test(f));
const old=new Set(names());
const r=spawnSync(exe,['--collect'],{cwd:root,windowsHide:true,stdio:'ignore'});
if(r.error||r.status!==0)throw Error('Batch stopped. Check the local status report. Exit '+r.status);
const added=names().filter(f=>!old.has(f));
if(added.length!==1)throw Error('Ambiguous or missing batch report');
const report=JSON.parse(readFileSync(join(dir,added[0]),'utf8'));
if(report.mode!=='collect'||report.interrupted||report.focusChanged)throw Error('Incomplete batch');
console.table(report.results.map(({id,status,eligible,older,undated,media,restore,written})=>({id,status,eligible,older,undated,media,restore,written})));
if(!report.results.some(s=>s.written)){
  console.error('No new batch file. For existing records run npm run digest:prepare.');
  process.exitCode=1;
}else{
  const out=spawnSync(process.execPath,[resolve(root,'skills/group-study-digest/scripts/daily.mjs'),'prepare'],{cwd:root,windowsHide:true,stdio:'inherit'});
  process.exitCode=out.status??1;
}
