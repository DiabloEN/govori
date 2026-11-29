'use strict';
const $=id=>document.getElementById(id);
const strings={ru:{transcribeAgain:'▶  Распознать снова',transcribeQueue:'▶  Распознать очередь',update:'Обновить',closePlayer:'Закрыть плеер',deleteText:'Удалить текст',defaultInput:'Устройство по умолчанию macOS',removed:'Аудио удалено',microphone:'Микрофон ▾',brand:'ГОВОРИ!',tagline:'АУДИО И ВИДЕО В ТЕКСТ',title:'РАСШИФРОВКА',record:'●  Записать звук',stop:'■  Остановить запись',pause:'Ⅱ  Пауза',resume:'▶  Продолжить',drop:'Бросьте файлы сюда',browse:'или выберите на компьютере',auto:'Авто',russian:'Русский',key:'Ключ API',transcribe:'▶  Распознать',cancel:'Отмена',copy:'Копировать',export:'Сохранить TXT',recordings:'Записи',empty:'ЗАПИСЕЙ НЕТ',emptyHint:'Добавьте файл или запишите звук',queued:'В очереди',done:'Готово',view:'Расшифровка',ready:'ГОТОВ К РАБОТЕ',working:'РАСПОЗНАЮ',recording:'ИДЁТ ЗАПИСЬ',paused:'ЗАПИСЬ НА ПАУЗЕ',localNote:'Звук обрабатывается на этом Mac · Whisper base',cloudNote:'При распознавании аудио отправляется в OpenAI',remove:'Удалить из списка',play:'Воспроизвести / пауза',seek:'Позиция воспроизведения',noSpeech:'РЕЧЬ НЕ РАСПОЗНАНА'},en:{transcribeAgain:'▶  Transcribe again',transcribeQueue:'▶  Transcribe queue',update:'Update',closePlayer:'Close player',deleteText:'Delete transcript',defaultInput:'macOS default input',removed:'Audio removed',microphone:'Microphone ▾',brand:'SPEAK!',tagline:'AUDIO & VIDEO TO TEXT',title:'TRANSCRIPTION',record:'●  Record audio',stop:'■  Stop recording',pause:'Ⅱ  Pause',resume:'▶  Resume',drop:'Drop files here',browse:'or browse your computer',auto:'Auto',russian:'Russian',key:'API key',transcribe:'▶  Transcribe',cancel:'Cancel',copy:'Copy',export:'Save TXT',recordings:'Recordings',empty:'NO RECORDINGS',emptyHint:'Add a file or record audio',queued:'Queued',done:'Done',view:'Transcript',ready:'READY',working:'TRANSCRIBING',recording:'RECORDING',paused:'RECORDING PAUSED',localNote:'Audio stays on this Mac · Whisper base',cloudNote:'Transcription sends audio to OpenAI',remove:'Remove from list',play:'Play / pause',seek:'Playback position',noSpeech:'NO SPEECH RECOGNIZED'}};
let state={ui:'ru',entries:[],engine:'cloud',selected:'',busy:false,recording:false,paused:false,playerID:'',playing:false,position:0,duration:0,status:''}, viewedID='', viewedVersion='', librarySignature='';
const send=(action,data={})=>window.webkit?.messageHandlers.govori.postMessage({action,...data});
const t=k=>strings[state.ui][k]||k;
const time=s=>{s=Math.max(0,Math.floor(s||0));return `${Math.floor(s/60).toString().padStart(2,'0')}:${(s%60).toString().padStart(2,'0')}`;};
function el(tag,cls,text){const n=document.createElement(tag);if(cls)n.className=cls;if(text!==undefined)n.textContent=text;return n;}
function actionButton(label,title,action){const b=el('button','',label);b.title=title;b.setAttribute('aria-label',title);b.onclick=e=>{e.stopPropagation();action();};return b;}
window.receiveState=next=>{const newTop=next.entries[0]?.id!==state.entries[0]?.id;state=next;render();if(newTop)$('entries').scrollTop=0;};
window.setDragging=value=>document.body.classList.toggle('dragging',value);
function render(){
 document.documentElement.lang=state.ui;document.title=t('brand');$('brand').textContent=t('brand');$('uiLanguage').textContent=state.ui.toUpperCase()+' ▾';
 document.querySelectorAll('[data-i18n]').forEach(n=>n.textContent=t(n.dataset.i18n));
 $('record').textContent=t(state.recording?'stop':'record');$('record').disabled=state.busy||state.updateBusy;
 $('recordingPanel').hidden=!state.recording;$('dropzone').hidden=state.recording;$('recordingTime').textContent=time(state.recordSeconds);$('recordingStatus').textContent='● '+t(state.paused?'paused':'recording');$('microphone').disabled=state.recording||state.busy;$('pause').textContent=t(state.paused?'resume':'pause');
 $('dropzone').disabled=state.busy||state.recording||state.updateBusy;
 $('local').classList.toggle('lime',state.engine==='local');$('cloud').classList.toggle('lime',state.engine==='cloud');
 for(const id of ['local','cloud','model','language','apiKey'])$(id).disabled=state.busy||state.recording;
 $('model').hidden=state.engine==='local';$('localModel').hidden=state.engine!=='local';$('localModel').textContent='Whisper '+(state.localModel||'base')+' ▾';$('localModel').disabled=state.busy||state.recording;$('model').textContent=(state.model||'gpt-transcribe')+' ▾';$('language').textContent=(state.language==='ru'?t('russian'):state.language==='en'?'English':t('auto'))+' ▾';
 const selected=state.entries.find(e=>e.id===state.selected);$('transcribe').textContent=t(state.busy?'cancel':!selected?'transcribeQueue':selected.engine?'transcribeAgain':'transcribe');$('transcribe').disabled=state.updateBusy||!state.busy&&(!state.entries.length||state.recording||selected?.audioRemoved===true||(!selected&&!state.entries.some(e=>!e.engine&&!e.audioRemoved)));
 $('libraryTitle').textContent=t('recordings')+'  '+state.entries.length;$('status').textContent=state.status||'';$('status').title=state.status||'';
 $('update').hidden=!state.updateVersion;$('update').textContent=state.updateBusy?(state.updatePhase==='install'?(state.ui==='ru'?'Устанавливаем…':'Installing…'):(state.ui==='ru'?'Скачиваем ':'Downloading ')+(state.updatePercent||0)+'%'):t('update')+' '+(state.updateVersion||'').replace(/^macos-v/,'');$('update').disabled=state.busy||state.recording||state.updateBusy;
 $('engineNote').textContent=state.engine==='local'?(state.ui==='ru'?'Звук обрабатывается на этом Mac':'Audio stays on this Mac')+' · Whisper '+(state.localModel||'base'):t('cloudNote');$('recordTime').hidden=!state.recording;$('recordTime').textContent=time(state.recordSeconds);
 $('activity').textContent='● '+t(state.recording?(state.paused?'paused':'recording'):state.busy?'working':'ready');
 setCassetteState(state.recording?(state.paused?'paused':'recording'):state.busy?'transcribing':'idle');
 // Native dictionaries have no key ordering. Compare values so timer updates do not
 // replace buttons between pointer-down and pointer-up or interrupt slider drags.
 const entryValues=state.entries.map(e=>[e.id,e.name,e.path,e.text,e.engine,e.owned,e.audioRemoved,e.date,e.live,(e.transcripts||[]).map(v=>[v.id,v.text,v.engine])]);
 const signature=JSON.stringify([entryValues,state.selected,state.playerID,state.busy,state.recording,state.paused,state.ui]);
 if(signature!==librarySignature){librarySignature=signature;renderEntries();}
 const slider=$('seek');if(slider&&document.activeElement!==slider){slider.max=Math.max(1,state.duration);slider.value=state.position;slider.style.setProperty('--played',`${100*state.position/Math.max(1,state.duration)}%`);}
 if($('playTimes'))$('playTimes').textContent=time(state.position)+' / '+time(state.duration);
 if($('liveTime'))$('liveTime').textContent=time(state.recordSeconds);
 if($('playToggle'))$('playToggle').textContent=state.playing?'Ⅱ':'▶';
}

function icon(kind){const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 18 18');svg.setAttribute('aria-hidden','true');const path=document.createElementNS(svg.namespaceURI,'path');path.setAttribute('d',kind==='trash'?'M2 4H15 M6 4V2H11V4 M4 5L5 15H12L13 5 M7 7V12 M10 7V12':kind==='document'?'M2 1H9L13 5V15H2Z M9 1V5H13 M5 8H10 M5 11H10':'M2 8V10 M5 5V13 M8 2V16 M11 4V14 M14 8V10');svg.append(path);return svg;}
function trashButton(title,action){const button=actionButton('',title,action);button.append(icon('trash'));return button;}
function renderEntries(){
 const parent=$('entries');parent.replaceChildren();
 if(!state.entries.length){const empty=el('div','empty');empty.append(el('b','',t('empty')),el('span','',t('emptyHint')));parent.append(empty);return;}
 for(const item of state.entries){
  const open=item.id===state.playerID,row=el('div','entry'+(item.id===state.selected?' selected':'')+(open?' has-player':''));row.onclick=()=>send('select',{id:item.id});
  const top=el('div','entry-top'),name=el('div','entry-name');name.title=item.path;
  name.append(el('span','',item.owned?item.name.split(' · ')[0]:item.name));if(item.owned)name.append(el('small','record-date',item.date));
  const badge=el('span','entry-icon'+(item.live?' live':''));if(item.live)badge.append(el('i'));else badge.append(icon('wave'));
  top.append(badge,name);
  if(open){const player=el('div','player'),toggle=actionButton(state.playing?'Ⅱ':'▶',t('play'),()=>send('play',{id:item.id}));toggle.id='playToggle';toggle.className='lime';
   const timeline=el('div','timeline'),seek=el('input');seek.id='seek';seek.type='range';seek.min=0;seek.max=Math.max(1,state.duration);seek.step=.1;seek.value=state.position;seek.setAttribute('aria-label',t('seek'));seek.onchange=()=>send('seek',{seconds:Number(seek.value)});seek.onclick=e=>e.stopPropagation();seek.oninput=()=>{seek.style.setProperty('--played',`${100*seek.value/Math.max(1,state.duration)}%`);};
   const preview=el('span','time-preview');preview.hidden=true;seek.onpointermove=e=>{const r=seek.getBoundingClientRect();preview.textContent=time(Math.max(0,Math.min(1,(e.clientX-r.left)/r.width))*state.duration);preview.style.left=Math.max(0,Math.min(r.width-78,e.clientX-r.left-39))+'px';preview.hidden=false;};seek.onpointerleave=()=>preview.hidden=true;timeline.append(seek,preview);
   const label=el('time','',time(state.position)+' / '+time(state.duration));label.id='playTimes';player.append(toggle,timeline,label);top.append(player);
  }else{const meta=el('span','entry-meta',item.live?t(state.paused?'paused':'recording'):item.audioRemoved?t('removed'):item.engine?t('done'):t('queued'));if(item.live){const clock=el('time','',time(state.recordSeconds));clock.id='liveTime';meta.append(document.createTextNode(' · '),clock);}top.append(meta);}
  if(!item.live&&!item.audioRemoved){const play=actionButton(open?'×':'▶',open?t('closePlayer'):t('play'),()=>send(open?'closePlayer':'play',{id:item.id}));play.disabled=state.recording;top.append(play);}
  const remove=trashButton(t('remove'),()=>send('remove',{id:item.id}));remove.disabled=state.busy||state.recording;remove.hidden=item.audioRemoved===true;top.append(remove);row.append(top);
  const versions=item.transcripts||[];
  if(versions.length){const branch=el('div','transcript-branch');for(const result of versions){const text=el('div','entry-transcript');const view=actionButton('',t('view'),()=>showTranscript(item,result.id));view.className='transcript-link';view.append(icon('document'),el('span','',t('view')));text.append(view,el('span','transcript-detail',result.engine+(result.text?'':' · '+t('noSpeech'))));const remove=trashButton(t('deleteText'),()=>send('deleteTranscript',{id:item.id,version:result.id}));remove.disabled=state.busy||state.recording;text.append(remove);branch.append(text);}row.append(branch);}
  parent.append(row);
 }
}
function showTranscript(item,version){viewedID=item.id;viewedVersion=version;const result=item.transcripts.find(x=>x.id===version);$('transcriptName').textContent=item.name;$('transcript').value=result.text||t('noSpeech');$('version').textContent=result.engine+' ▾';if(!$('transcriptDialog').open){$('transcriptDialog').showModal();send('modal');}}
let activeMenu=null,activeTrigger=null;
function closeMenu(){if(activeMenu)activeMenu.remove();if(activeTrigger)activeTrigger.setAttribute('aria-expanded','false');activeMenu=null;activeTrigger=null;}
function openMenu(trigger,items,selected,onSelect){
 if(activeTrigger===trigger){closeMenu();return;}closeMenu();closeLanguageMenu();
 const menu=el('div','choice-menu');menu.setAttribute('role','menu');
 items.forEach(item=>{const option=el('button','choice-option');option.setAttribute('role','menuitemradio');option.setAttribute('aria-checked',String(item.code===selected));option.append(el('span','choice-check',item.code===selected?'✓':''),el('span','',item.label));option.onclick=e=>{e.stopPropagation();closeMenu();onSelect(item.code);trigger.focus();};menu.append(option);});
 trigger.parentElement.append(menu);trigger.setAttribute('aria-expanded','true');activeMenu=menu;activeTrigger=trigger;
 const r=menu.getBoundingClientRect();if(r.right>innerWidth-12){menu.style.left='auto';menu.style.right='0';}
 menu.querySelector('[aria-checked="true"]')?.focus();
}
document.addEventListener('pointerdown',e=>{if(activeMenu&&!activeMenu.contains(e.target)&&e.target!==activeTrigger)closeMenu();});
document.addEventListener('keydown',e=>{if(!activeMenu)return;const items=[...activeMenu.querySelectorAll('button')],index=items.indexOf(document.activeElement);if(e.key==='Escape'){const trigger=activeTrigger;closeMenu();trigger.focus();}if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();items[(index+(e.key==='ArrowDown'?1:items.length-1))%items.length].focus();}});
window.receiveMicrophones=payload=>openMenu($('microphone'),[{code:'',label:t('defaultInput')},...payload.devices],payload.selected,code=>send('microphone',{value:code}));
const interfaceLanguages=[{code:'ru',label:'Русский'},{code:'en',label:'English'}];
function closeLanguageMenu(){ $('uiLanguageMenu').hidden=true;$('uiLanguage').setAttribute('aria-expanded','false'); }
$('entries').onclick=e=>{if(e.target===$('entries'))send('select',{id:''});};$('dropzone').onclick=()=>send('choose');
$('uiLanguage').onclick=()=>{
 closeMenu();const menu=$('uiLanguageMenu');if(!menu.hidden){closeLanguageMenu();return;}
 menu.replaceChildren();
 for(const language of interfaceLanguages){const item=el('button','language-option',(state.ui===language.code?'✓  ':'    ')+language.label);item.setAttribute('role','menuitemradio');item.setAttribute('aria-checked',String(state.ui===language.code));item.onclick=()=>{closeLanguageMenu();send('ui',{value:language.code});$('uiLanguage').focus();};menu.append(item);}
 menu.hidden=false;$('uiLanguage').setAttribute('aria-expanded','true');menu.querySelector('button').focus();
};
document.addEventListener('pointerdown',e=>{if(!e.target.closest('.ui-language'))closeLanguageMenu();});
document.addEventListener('keydown',e=>{if($('uiLanguageMenu').hidden)return;const items=[...$('uiLanguageMenu').querySelectorAll('button')],index=items.indexOf(document.activeElement);if(e.key==='Escape'){closeLanguageMenu();$('uiLanguage').focus();}if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();items[(index+(e.key==='ArrowDown'?1:items.length-1))%items.length].focus();}});
$('update').onclick=()=>send('update');$('localModel').onclick=()=>openMenu($('localModel'),state.localModels||[],state.localModel,code=>send('localModel',{value:code}));
$('local').onclick=()=>send('engine',{value:'local'});$('cloud').onclick=()=>send('engine',{value:'cloud'});
$('model').onclick=()=>openMenu($('model'),(state.models||['gpt-transcribe','gpt-4o-mini-transcribe','gpt-4o-transcribe','whisper-1']).map(code=>({code,label:code})),state.model,code=>send('model',{value:code}));
$('language').onclick=()=>openMenu($('language'),[{code:'auto',label:t('auto')},{code:'ru',label:t('russian')},{code:'en',label:'English'}],state.language,code=>send('language',{value:code}));
$('version').onclick=()=>{const item=state.entries.find(x=>x.id===viewedID);openMenu($('version'),item.transcripts.map((v,i)=>({code:v.id,label:(item.transcripts.length-i)+' · '+v.engine})),viewedVersion,code=>showTranscript(item,code));};
$('apiKey').onclick=()=>send('key');$('record').onclick=()=>send('record');$('pause').onclick=()=>send('pause');$('stopRecording').onclick=()=>send('record');$('microphone').onclick=()=>send('microphones');$('transcribe').onclick=()=>send(state.busy?'cancel':'transcribe');
$('transcriptDialog').addEventListener('close',()=>send('modal'));$('closeTranscript').onclick=()=>{closeMenu();$('transcriptDialog').close();};$('deleteTranscript').onclick=()=>send('deleteTranscript',{id:viewedID,version:viewedVersion});$('copy').onclick=()=>send('copy',{id:viewedID,version:viewedVersion});$('export').onclick=()=>send('export',{id:viewedID,version:viewedVersion});
document.addEventListener('dragover',e=>e.preventDefault());document.addEventListener('drop',e=>e.preventDefault());
render();send('ready');
