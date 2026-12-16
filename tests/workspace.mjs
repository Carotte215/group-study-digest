// Synthetic data must stay outside the user's inbox, runs and exports.
import {mkdtempSync,realpathSync,rmSync} from 'node:fs'
import {tmpdir} from 'node:os'
import {dirname,join} from 'node:path'

export function testWorkspace(){
  const parent=realpathSync(tmpdir())
  const root=mkdtempSync(join(parent,'group-study-test-'))
  process.once('exit',()=>{
    if(dirname(root)!==parent||realpathSync(root)!==root)throw Error('Unexpected test directory')
    rmSync(root,{recursive:true,force:true,maxRetries:3})
  })
  return root
}
