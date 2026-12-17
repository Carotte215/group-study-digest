import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {readFileSync, writeFileSync, readdirSync} from 'node:fs';
import {join, resolve} from 'node:path';
import {testWorkspace} from './workspace.mjs';

const cwd = testWorkspace();
const build = resolve('scripts/package-en.mjs');
const installed = join(cwd, 'dist/group-study-digest-en');
const entry = join(installed, 'scripts/daily.mjs');
const original = resolve('skills/group-study-digest/scripts/daily.mjs');
const data = join(cwd, 'work/group-study');
const put = (path, obj) => writeFileSync(path, JSON.stringify(obj));
function run(script, ...args) {
  const result = spawnSync(process.execPath, [script, ...args], {cwd, encoding:'utf8'});
  if (result.status !== 0) throw Error(result.stderr);
  return result.stdout.trim();
}
const cli = (...args) => JSON.parse(run(entry, ...args));

assert.equal(run(build), installed);
assert.equal(run(build), installed);
assert.deepEqual(readdirSync(installed).sort(), ['LICENSE','SKILL.md','agents','references','scripts']);
put(join(installed,'local.json'), {root:cwd});
assert.throws(() => run(build), /unexpected files/);
assert.equal(JSON.parse(readFileSync(join(installed,'local.json'))).root, cwd);

cli('init');
put(join(data,'sources.json'), {sources:[{id:'demo',platform:'qq',mode:'files',group:'Synthetic Room'}]});
cli('init');
writeFileSync(join(data,'inbox/demo/day.txt'), 'qq|Synthetic Room\n2026-04-08 09:15 Sam: 首轮包含编译时间。\n');
const {run:id,rows} = cli('prepare','2026-04-08');
assert.equal(rows,1);
const folder = join(data,'runs',id);
const refs = [JSON.parse(readFileSync(join(folder,'input.json'))).rows[0].id];
const topic = {title:'Does first-call latency include compilation?',summary:'The first measurement included compilation.',refs};
const career = {...topic,source:'Firsthand interview'};
function pdf(draft, script=entry) {
  put(join(folder,'brief.json'),draft);
  return JSON.parse(run(script,'publish-pdf',id));
}
assert.throws(() => pdf({language:'fr',topics:[topic]}), /Expected language/);
assert.throws(() => pdf({topics:[{...topic,summary:'首轮包含编译时间。'}]}), /Translate/);
assert.throws(() => pdf({topics:[{...topic,summary:'Synthetic Room'}]}), /sensitive/);
assert.throws(() => pdf({careers:[{...career,source:'面试亲历'}]}), /career source/);
assert.throws(() => pdf({careers:[career]},original), /career source/);
assert.throws(() => pdf({language:'en',topics:[{...topic,views:[{text:'Claim',refs:['invalid']}]}]},original), /Missing current evidence/);
if (process.env.GROUP_STUDY_TEST_PDF==='1') {
  const result=pdf({topics:[topic],careers:[career],resources:[topic]});
  assert.deepEqual([result.topics,result.careers,result.resources],[1,1,1]);
  assert.match(result.path,/group-study-digest-2026-04-08-.*\.pdf$/);
  assert.equal(readFileSync(result.path).subarray(0,5).toString(),'%PDF-');
}

const card={kind:'technology',level:'Discussion',title:topic.title,finding:topic.summary,refs};
put(join(folder,'draft.json'),{cards:[card]});
const md=readFileSync(cli('publish',id).path,'utf8');
assert.match(md,/Technical question/);
assert.match(md,/### Coverage/);
assert.doesNotMatch(md,/[\p{Script=Han}]|Synthetic Room/u);
const chinese=JSON.parse(run(original,'publish',id));
assert.match(readFileSync(chinese.path,'utf8'),/### 本次覆盖/);
console.log('PASS English packaging, language defaults, privacy, evidence and exports');
