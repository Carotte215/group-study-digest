"""Run the actual native main loop against a synthetic desktop and virtual time."""
import hashlib, json, pathlib, subprocess, tempfile, secrets, os, sys, shutil
from contextlib import contextmanager
P = pathlib.Path(__file__).resolve().parent
if not __debug__:
    raise RuntimeError("Run without -O so the test assertions execute")
repo = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv)>1 else P.parents[1]
native=repo/'native'
artifacts=tempfile.TemporaryDirectory(prefix='digest-synthetic-build-')
build=pathlib.Path(artifacts.name)
fixture=build/'fixture.exe'
# Keep the production loop, interruption logic, journal, date parsing and merge checks.
# Only the time source, the process gate and the Windows adapter are isolated.
for name in ('Program.cs','Resume.cs'):
    src=(native/name).read_text(encoding='utf-8-sig')
    assert 'DateTime.UtcNow' in src
    src=src.replace('DateTime.UtcNow','TestClock.UtcNow').replace('GroupStudyDigestBatch','GroupStudyDigestTests')
    (build/name).write_text(src,encoding='utf-8')
source=(native/'Desktop.cs').read_text(encoding='utf-8-sig')
(build/'Source.cs').write_text('using System.Collections.Generic;\n'+source[source.index('internal sealed class Source'):source.index('internal sealed class Target')],encoding='utf-8')
framework=pathlib.Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'
subprocess.run([str(framework/'csc.exe'),'/nologo','/platform:x64','/target:exe','/codepage:65001',
                '/optimize+','/warn:3','/out:'+str(fixture),'/r:'+str(framework/'System.Web.Extensions.dll'),
                *map(str,build.glob('*.cs')),*(str(native/name) for name in ('Pages.cs','Increment.cs','Selection.cs','BatchTests.cs','ParallelBatch.cs')),
                str(P/'FakeDesktop.cs')],check=True,cwd=build,creationflags=subprocess.CREATE_NO_WINDOW)
binding = hashlib.sha256(b'qa\nwechat\nExample room\nboth\n0').hexdigest()
results = []
def read(path): return json.loads(path.read_text(encoding='utf-8-sig'))
@contextmanager
def lab():
    with tempfile.TemporaryDirectory(prefix='digest-resume-') as path:
        root = pathlib.Path(path).resolve()
        folder = root / 'work/group-study'
        folder.mkdir(parents=True)
        (root/'bin').mkdir()
        shutil.copyfile(fixture,root/'bin/fixture.exe')
        (folder/'sources.json').write_text(json.dumps({'sources':[{'id':'qa','platform':'wechat','group':'Example room','mode':'both'}]}))
        yield folder
def run(folder,mode,action='collect',expected=0):
    track=secrets.token_hex(16)
    cmd = [str(folder.parents[1]/'bin/fixture.exe'), '--check-24h' if action=='check' else '--collect',
           '--source=qa','--binding='+binding,'--request='+track]
    if action=='resume': cmd.append('--resume')
    proc=subprocess.run(cmd,env=dict(os.environ,SCENARIO=mode),cwd=folder.parents[1],timeout=12,creationflags=subprocess.CREATE_NO_WINDOW)
    assert proc.returncode==expected,(mode,proc.returncode)
    path=folder/('probe-'+track+'.json')
    if expected==73:
        assert not path.exists()
        return
    report=read(path)
    assert report['request']==track
    assert report['interrupted']==(mode=='stop')
    r=report['results'][0]
    f=folder/('progress-'+track+'.jsonl')
    transitions=[v['state'] for v in map(json.loads,f.read_text(encoding='utf-8-sig').splitlines()) if 'state' in v] if f.is_file() else []
    events=(folder/'events.txt').read_text().splitlines() if (folder/'events.txt').exists() else []
    files=list(folder.glob('inbox/qa/batch-'+report['stamp']+'.json'))
    assert len(files)==int(r['written'])
    if action=='check':
        assert not list(folder.glob('inbox/qa/*.json')) and not (folder/'checkpoints').exists()
    if r['status']=='crossed_start':
        assert r['through']=='2026-12-31T23:59:30' and r['from']=='2026-12-30T23:59:30'
        count={'progress':15,'many':864,'final_progress':11}.get(mode,12)
        assert r['eligible']==count and r['media']==1 and r['undated']==0,(mode,r['eligible'])
        if files:
            rows=read(files[0])['rows']
            assert [row['text'] for row in rows]==['early-1','early-2','one','two','three','four','five','six','seven','eight','nine','ten']
            assert all(row['date']=='2026-12-31' for row in rows)
            assert not (folder/'checkpoints/qa.json').exists()
    item=dict(case=mode,action=action,events=events,states=transitions,**{key:r[key] for key in ['status','pauses','pausedMs','written','elapsedMs','through','from','eligible','continued','steps','pages','scanMs','idleMs','idleLimitMs']})
    print(json.dumps({k:v for k,v in item.items() if k!='events'}),flush=True)
    results.append(item)
    return item
ok='crossed_start'
for mode,wait in [('startup',7000),('bounce',7500),('midnight',5000),('long_wait',423000),('twice',10000)]:
    with lab() as folder:
        item=run(folder,mode)
        assert item['status']==ok and item['written'] and item['pausedMs']==wait,mode
        assert item['states']==['paused','checking','resumed']*(2 if mode=='twice' else 1)
        assert item['events'].count(str(wait+(30000 if mode=='midnight' else 0))+' select')==1
with lab() as folder:
    item=run(folder,'bounce','check')
    assert item['status']==ok and item['pausedMs']==7500 and not item['written']
for mode,expected in [('changed','window_changed'),('minimized','minimized'),('stop','stopped')]:
    with lab() as folder:
        item=run(folder,mode)
        assert item['status']==expected and not item['written']
with lab() as folder:
    item=run(folder,'idle')
    assert item['status']=='idle_timeout' and item['idleMs']==item['idleLimitMs']==120000
    assert item['steps']==4 and item['written'] and item['eligible']==10
    assert (folder/'checkpoints/qa.json').exists()
    assert run(folder,'resume','resume')['status']==ok
    assert len(list(folder.glob('inbox/qa/*.json')))==2
with lab() as folder:
    item=run(folder,'flat','check')
    assert item['status']=='idle_timeout' and 120000<=item['idleMs']<122000
    assert item['steps']>21 and sum(e.endswith(' more') for e in item['events'])==1
with lab() as folder:
    item=run(folder,'late','check')
    assert item['status']==ok and item['steps']==25 and item['idleMs']==0
for mode in ('progress','many','final_progress'):
    with lab() as folder:
        item=run(folder,mode,'check')
        # The last page of final_progress supplies only a boundary clock.
        assert item['status']==ok and item['idleMs']==(2000 if mode=='final_progress' else 0)
        if mode=='progress':assert item['scanMs']==450000
        if mode=='many':assert item['pages']==855 and item['scanMs']>360000
        if mode=='final_progress':assert item['pages']==3
with lab() as folder:
    assert run(folder,'unavailable','resume')['status']=='no_checkpoint'
with lab() as folder:
    run(folder,'before_first',expected=73)
    assert run(folder,'before_first','resume')['status']=='no_checkpoint'
with lab() as folder:
    item=run(folder,'budget')
    assert item['pausedMs']==5000 and item['status']=='idle_timeout'
    assert item['elapsedMs']==125000 and item['idleMs']==120000 and item['steps']==2
for mode in ['mismatch','dupe','label','resume']:
    with lab() as folder:
        run(folder,'crash',expected=73)
        saved=folder/'checkpoints/qa.json'
        assert saved.exists() and not list(folder.glob('inbox/qa/*.json'))
        assert read(saved)['binding']==binding and len(read(saved)['labels'])==13
        digest=hashlib.sha256(saved.read_bytes()).hexdigest()
        item=run(folder,mode,'resume')
        if mode=='resume':
            assert item['status']==ok and item['written'] and item['continued'] and not saved.exists()
        else:
            assert item['status']=='resume_mismatch' and not item['written']
            assert hashlib.sha256(saved.read_bytes()).hexdigest()==digest
print('PASS',len(results),'integration scenarios')
groups=['qa','qb','qc']
def parallel(folder,scenario,action='trial',code=0):
    track=secrets.token_hex(16)
    sources=[dict(id=g,group='Room '+g,platform='wechat',mode='both') for g in groups]
    (folder/'sources.json').write_text(json.dumps(dict(sources=sources)))
    keys=[g+':'+hashlib.sha256((g+'\nwechat\nRoom '+g+'\nboth\n0').encode()).hexdigest() for g in groups]
    cmd=[str(folder.parents[1]/'bin/fixture.exe'),{'trial':'--trial','check':'--check-24h'}.get(action,'--collect'),
         '--parallel='+','.join(keys),'--request='+track]
    if action=='resume':cmd.append('--resume')
    result=subprocess.run(cmd,env=dict(os.environ,SCENARIO='parallel'+scenario),cwd=folder.parents[1],
                          timeout=15,creationflags=subprocess.CREATE_NO_WINDOW)
    assert result.returncode==code,(scenario,result.returncode)
    path=folder/('probe-'+track+'.json')
    if code:
        assert not path.exists()
        return
    report=read(path)
    rows=report['results']
    assert report['parallel'] and report['request']==track and [r['id'] for r in rows]==groups
    if action=='check':
        assert report['windows']==3 and len(report['crossCheck'])==3
        counts=[p['shared'] for p in report['crossCheck']]
        if scenario=='SharedCheck':assert counts==[1,0,0],counts
        if scenario=='Pause':assert counts==[0,0,0],counts
    assert 'private-' not in path.read_text()
    for g in groups:
        trace=folder/('progress-'+track+'-'+g+'.jsonl')
        if trace.exists():
            assert 'private-' not in trace.read_text()
        if scenario=='Pause':
            states=[x['state'] for x in map(json.loads,trace.read_text().splitlines()) if 'state' in x]
            assert [v for v in states if v in ('paused','checking','resumed')]==['paused','checking','resumed'],states
    if action in ('trial','check'):
        assert not (folder/'checkpoints').exists() and not (folder/'inbox').exists()
        assert not any(r['written'] for r in rows)
    print('parallel',scenario,[r['status'] for r in rows],flush=True)
    return rows
for name in ['Normal','Incoming','Burst','Transient','Swap','Unknown','Same','Collision','Missing','Offset']:
    with lab() as folder:
        rows=parallel(folder,name)
        if name in ['Normal','Incoming','Burst','Transient']:
            if name=='Burst':
                assert all(r['movedCheck']['expanded'] and r['movedCheck']['newerRows']==10 for r in rows)
            if name=='Transient':assert rows[1]['bindRetries']==1
            assert all(r['matched'] and r['returnedMatch'] and r['restore']=='position_verified' and r['steps']==3 and
                       r['shiftPx']==270 and r['returnPx']==0 for r in rows)
            assert max(r['beginMs'] for r in rows)<min(r['endMs'] for r in rows)
        elif name in ['Swap','Unknown']:
            assert [r['status'] for r in rows]==['trial_matched','anchor_mismatch','trial_matched']
            assert rows[1]['restore']=='interrupted'
            assert rows[1]['movedCheck']['reason']==('foreign_anchor' if name=='Swap' else 'missing_anchor')
            assert rows[1]['movedCheck']['expanded']==(name=='Unknown')
        elif name=='Offset':
            assert rows[0]['restore']=='position_offset' and rows[0]['returnPx']==-90
        else:
            assert all(r['steps']==0 for r in rows)
for scenario in ('SwapCheck','GrowthCheck','SharedCheck'):
    with lab() as folder:
        rows=parallel(folder,scenario,'check')
        if scenario=='SwapCheck':
            assert rows[1]['status']=='foreign_anchor' and rows[1]['audit']['otherSource']=='qa'
            assert rows[0]['status']==rows[2]['status']==ok
        else:
            assert all(r['status']==ok and r['audit']['matchedLists']==r['audit']['fullLists']>=2 for r in rows)
            if scenario=='GrowthCheck':
                assert all(r['audit']['first']['newerRows']==10 and not r['audit']['first']['inside16'] for r in rows)
with lab() as folder:
    rows=parallel(folder,'IdleCheck','check')
    assert [r['status'] for r in rows]==['idle_timeout',ok,ok]
    assert rows[0]['steps']==2 and rows[0]['idleMs']>=120000
    assert all(r['idleMs']<1000 for r in rows[1:])
with lab() as folder:
    rows=parallel(folder,'Pause','check')
    assert all(r['status']==ok and r['pauses']==1 and r['pausedMs']>=3000 for r in rows)
    assert len(set(r['through'] for r in rows))==1
with lab() as folder:
    parallel(folder,'Crash','collect',73)
    files=[folder/'checkpoints'/(g+'.json') for g in groups]
    saved=[f.read_bytes() for f in files]
    assert all((g+'-private-').encode() in data for g,data in zip(groups,saved))
    parallel(folder,'Normal','collect',11)
    assert saved==[f.read_bytes() for f in files]
    files[0].write_bytes(saved[1])
    rows=parallel(folder,'Resume','resume')
    assert rows[0]['status']=='invalid_checkpoint' and not rows[0]['written']
    assert files[0].read_bytes()==saved[1] and not any(f.exists() for f in files[1:])
    for g in groups[1:]:
        batch=read(next((folder/'inbox'/g).glob('batch-*.json')))
        assert [x['text'] for x in batch['rows']]==[g+'-early']+[g+'-private-'+str(i) for i in range(10)]
with lab() as folder:
    parallel(folder,'Crash','collect',73)
    rows=parallel(folder,'Resume','resume')
    assert all(r['status']==ok and r['continued'] and r['written'] for r in rows)
    assert not list((folder/'checkpoints').glob('*.json'))
artifacts.cleanup()
print('PASS parallel trials, pause and recovery')
