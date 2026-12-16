// Passive adapter. Only three observer calls. No screenshot path or UI actions.
const app = {
  wechat: /(?:^|[\\/:])(?:wechat|weixin)\.exe$/i,
  qq: /(?:^|[\\/:])qq\.exe$/i
};
function titleMatches(title, group) {
  if (!group || /^(?:微信|WeChat|Weixin|聊天记录|QQ|腾讯QQ|文件传输助手|消息管理器)$/i.test(group)) return false;
  return title === group || (title?.startsWith(group) && /^\s*[(（]\d+[)）]$/.test(title.slice(group.length)));
}
const fits = (w,s)=>!!w && app[s.platform]?.test(w.app) && titleMatches(w.title,s.group);
export function parseWindow(tree, s, day) {
  const lines=tree.split(/\r?\n/).map(x=>x.trim());
  const heads=lines.map((x,i)=>/^\d+ list \(列表\) (全部|消息|消息列表|聊天消息)$/.test(x)?i:-1).filter(i=>i>=0);
  const empty=(status)=>({status,rows:[],skipped:0});
  if(heads.length!==1) return empty('unknown_list');
  const pre=lines.slice(0,heads[0]);
  if(!pre.some(x=>/^\d+ text \(文本\) /.test(x) && titleMatches(x.replace(/^\d+ text \(文本\) /,''),s.group))) return empty('unverified_header');
  if(pre.some(x=>/text field \(编辑\).*搜索/.test(x) && !/ 搜索$/.test(x)))return empty('filtered');
  if(pre.some(x=>/tab item .*\(selected[,)]/.test(x)&&!/ 全部$/.test(x)))return empty('filtered');
  const history=lines[heads[0]].endsWith(' 全部');
  const blocks=[];
  for(const x of lines.slice(heads[0]+1)){
    if(/^(?:\d+ (?:toolbar |list \(|text field \(|button \(按钮\) (?:聊天记录|截图|表情|发送\())|The focused UI element)/.test(x)) break;
    if(/^\d+ list item \(列表项目\)/.test(x)){
      blocks.push({label:x.replace(/^\d+ list item \(列表项目\)(?: \((?:selectable|selected|selectable, selected)\))?\s*/,''),text:[],plain:/\(selectable\)(?: |$)/.test(x)});
    }else if(blocks.length && /^\d+ text \(文本\) /.test(x))blocks.at(-1).text.push(x.replace(/^\d+ text \(文本\) /,''));
  }
  if(!history&&s.platform==='wechat')return parseMessages(blocks,day);
  const rows=[];
  let skipped=0;
  for(const b of blocks){
    const match=b.text[1]?.match(/^(?:(今天|昨天|\d{4}[-/.]\d{1,2}[-/.]\d{1,2})\s+)?([01]?\d|2[0-3]):([0-5]\d)$/);
    if(!match||!b.text[0]||b.text.length<3){
      if(!/^(?:以下为新消息|(?:今天 |昨天 )?\d{1,2}:\d{2})$/.test(b.label))skipped++;
      continue;
    }
    // A time without date is a local "today" inference on the WeChat history surface only.
    if(!match[1]&&(!history||s.platform!=='wechat')){skipped++;continue}
    let d=day;
    if(match[1]==='昨天') d=new Date(Date.parse(day+'T00:00Z')-86400000).toISOString().slice(0,10);
    else if(match[1]&&match[1]!=='今天')d=match[1].split(/[-/.]/).map(x=>x.padStart(2,'0')).join('-');
    rows.push({date:d,time:match[2].padStart(2,'0')+':'+match[3],sender:b.text[0],text:b.text.slice(2).join('\n'),inferred:!match[1]});
  }
  return {kind:'history',status:rows.length?'partial_window':'no_dated_rows',rows,skipped};
}

function parseMessages(blocks,day){
  const rows=[];
  let skipped=0,marker=null;
  for(const b of blocks){
    const t=b.label.trim();
    if(t==='以下为新消息')continue;
    const m=t.match(/^(?:(今天|昨天|\d{4}[-/.]\d{1,2}[-/.]\d{1,2})\s+)?([01]?\d|2[0-3]):([0-5]\d)$/);
    if(m&&b.text.length<=1){
      const d=m[1]==='昨天'?new Date(Date.parse(day+'T00:00Z')-86400000).toISOString().slice(0,10):
        !m[1]||m[1]==='今天'?day:m[1].split(/[-/.]/).map(x=>x.padStart(2,'0')).join('-');
      marker={date:d,time:m[2].padStart(2,'0')+':'+m[3]};continue;
    }
    if(!b.plain||!t||!b.text.length||/^\[(?:图片|视频|动画表情|语音|表情|文件|链接|聊天记录|小程序|视频号|位置|红包|转账|合并转发|音乐|名片).*?\]$/.test(t)){
      skipped++;continue;
    }
    // Never treat a time separator as a per-message timestamp.
    rows.push({sender:b.text.length>1?b.text[0]:'',text:t,marker,observed:true});
  }
  return {kind:'chat',status:rows.length?'live_slice':'no_text',rows,skipped};
}

async function readOne(sky,s,day,match) {
  const {id,app}=match;
  const win=await sky.get_window({id,app});
  if(!fits(win,s)||win.id!==id||win.app!==app)return {status:'changed',rows:[],skipped:0};
  const state=await sky.get_window_state({window:win,include_screenshot:false,include_text:true});
  if(!fits(state.window,s)||state.window.id!==id||state.window.app!==app)return {status:'changed',rows:[],skipped:0};
  if(!state.accessibility?.tree)return {status:'no_text',rows:[],skipped:0};
  return parseWindow(state.accessibility.tree,s,day);
}
export async function observe(sky,s,day) {
  const empty=status=>({status,rows:[],skipped:0});
  if(!['window','both'].includes(s.mode))return empty('not_enabled');
  const all=await sky.list_windows();
  if(all.some(w=>/(?:^|[\\/:])LockApp\.exe$/i.test(w.app)))throw Error('Desktop locked');
  const windows=all.filter(w=>fits(w,s));
  if(!windows.length)return empty('not_open');
  if(windows.length>1&&!(s.platform==='wechat'&&s.pair===true&&windows.length===2))return empty('ambiguous');
  const list=[];
  for(const w of windows)list.push(await readOne(sky,s,day,w));
  if(list.length===1)return list[0];
  const chat=list.find(r=>r.kind==='chat'),hist=list.find(r=>r.kind==='history');
  if(!chat||!hist)return empty('ambiguous');
  // Two different views of the same confirmed group. Only import the live list.
  for(const h of hist.rows){
    const matches=chat.rows.filter(r=>r.sender===h.sender&&r.text===h.text);
    if(matches.length===1&&hist.rows.filter(r=>r.sender===h.sender&&r.text===h.text).length===1)
      matches[0].matchedTime=h.time;
  }
  return chat;
}
