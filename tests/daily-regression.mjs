import fs from 'node:fs'
import {spawnSync} from 'node:child_process'
import assert from 'node:assert/strict'
import {stamp} from '../skills/group-study-digest/scripts/store.mjs'
import {resolve} from 'node:path'
import {testWorkspace} from './workspace.mjs'
const cwd=testWorkspace()
const root=resolve(cwd,'work/group-study')+'/'
const script=resolve('skills/group-study-digest/scripts/daily.mjs')
fs.mkdirSync(root,{recursive:true})
const put=(path,obj)=>fs.writeFileSync(root+path,JSON.stringify(obj))
const run=(...args)=>{const res=spawnSync(process.execPath,[script,...args],{cwd,encoding:'utf8'}); if(res.status!==0)throw Error(res.stderr); return JSON.parse(res.stdout)}
const sources=[{id:'wx01',group:'模拟甲组',platform:'wechat',mode:'files'},{id:'qq01',group:'模拟乙组',platform:'qq',mode:'files'}]
put('sources.json',{sources});run('init')
const today=stamp().slice(0,10),yest=stamp(Date.now()-86400000).slice(0,10)
const mk=(id,text,reply_to,date=today,time='00:00')=>({id,text,reply_to,date,time,sender:'小试'})
const one={...sources[0],rows:[mk('p','怎样分开首轮耗时？',null,yest,'23:59'),mk('r','首轮单列，试验记录 https://example.org/log','p'),mk('a','收到'),mk('b','收到'),mk('f','这条缺时间',null,today,'')]}
const two={...sources[1],rows:[mk('p','需要统计几轮？',null,yest,'23:56'),mk('r','先试五轮','p'),mk('a','收到'),mk('x','只有回复','bad')]}
put('inbox/wx01/one.json',one);put('inbox/wx01/copy.json',one);put('inbox/qq01/two.json',two);put('inbox/wx01/wrong.json',two)
fs.writeFileSync(root+'inbox/qq01/t.txt','qq|模拟乙组\n'+today+' 00:00 小试：收到\n')
const a=run('prepare',today),b=run('prepare',today)
console.log(JSON.stringify([a,b],null,2))
const read=id=>JSON.parse(fs.readFileSync(root+'runs/'+id+'/input.json'))
const data=read(b.run)
assert.deepEqual(data.rows,read(a.run).rows)
assert.equal(a.rows,6);assert.equal(b.context,2)
assert(data.rows.filter(r=>r.text==='收到').length===3)
assert(b.sources[0].files.some(f=>f.status==='source_mismatch'))
assert(b.sources[1].missing===1)
for(const r of data.rows.filter(r=>r.parent&&r.parent!=='?'))assert(data.context.find(c=>c.id===r.parent&&r.id.slice(0,4)===c.id.slice(0,4)))
const wx=data.rows.find(r=>r.text.startsWith('首轮')),qq=data.rows.find(r=>r.text.startsWith('先试'))
const card={kind:'technology',level:'群内讨论',title:'首轮耗时如何记录？',finding:'一组提出单列首轮，另一组建议先试五轮。',exercise:'分组记录首轮和后续各轮时间。',refs:[wx.id,qq.id],links:[{origin:'group',title:'记录',url:'https://example.org/log'},{origin:'external',title:'示例',url:'https://example.org/ref'}]}
function publish(c){put('runs/'+b.run+'/draft.json',{cards:[c]});return run('publish',b.run)}
assert.throws(()=>publish({...card,refs:[data.context[0].id]}),/Missing current evidence/)
assert.throws(()=>publish({...card,refs:[qq.id]}),/Source link not present/)
assert.throws(()=>publish({...card,title:sources[0].group}),/sensitive/)
const out=publish(card);console.log(fs.readFileSync(out.path,'utf8'))
const brief=draft=>{
  put('runs/'+b.run+'/brief.json',draft)
  return run('publish-pdf',b.run)
}
const topic={title:'首轮怎么计时？',summary:'有人提出单列首轮。',refs:[wx.id]}
const view={text:'另一组建议先试五轮。',refs:[qq.id]}
const career={title:'实习一面',summary:'面试官追问了预热次数。',source:'面试亲历',refs:[qq.id]}
assert.throws(()=>brief({topics:[],careers:[]}),/Missing discussion/)
assert.throws(()=>brief({topics:[{...topic,views:[{...view,refs:[data.context[0].id]}]}]}),/Missing current evidence/)
assert.throws(()=>brief({topics:[{...topic,views:[{...view,text:sources[0].group}]}]}),/sensitive/)
assert.throws(()=>brief({topics:[{...topic,takeaway:'https:\/\/example.org/private'}]}),/sensitive/)
assert.throws(()=>brief({intro:'wxid_example',topics:[topic]}),/sensitive/)
assert.throws(()=>brief({careers:[{...career,source:'未分类'}]}),/career source/)
assert.throws(()=>brief({careers:[{...career,refs:[]}]}),/Missing current evidence/)
assert.throws(()=>brief({careers:[{...career,summary:'电话 13800000000'}]}),/sensitive/)
assert.throws(()=>brief({resources:[{...topic,refs:['unknown']}]}),/Missing current evidence/)
if(process.env.GROUP_STUDY_TEST_PDF==='1'){
  const pdf=brief({topics:[{...topic,views:[view]}],resources:[{...topic,title:'测试记录'}]})
  assert.equal(pdf.careers,0)
  assert.equal(fs.readFileSync(pdf.path).subarray(0,5).toString(),'%PDF-')
}
console.log('PASS')
