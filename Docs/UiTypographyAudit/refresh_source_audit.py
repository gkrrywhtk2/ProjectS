from pathlib import Path
import re,json,collections
ROOT=Path(__file__).resolve().parents[2]
def field(s,k,default=''):
 m=re.search(r'^  '+re.escape(k)+r':[ \t]*([^\n]*)',s,re.M)
 return m[1] if m else default
GUID={}
for p in (ROOT/'Assets').rglob('*.meta'):
 try:
  m=re.search(r'^guid: ([0-9a-f]+)',p.read_text(),re.M)
  if m:GUID[m[1]]=str(p.relative_to(ROOT))[:-5]
 except:pass
STYLE='39444200e7924c51ae2539b98af8a4ab'
IGNORE='8e5e30a89aef49719794c8e87da65140'
DAMAGE_OWNERS={'1c2e4388f92594558ba82fb9b12f6901','3fd5bf52d64804d7abac8e4e3cf01bbe'}
RUNTIME_LEVEL_OWNER='8f3a84cfea0714ceea7db9147cd0b660'
WAVE_SLIDER_OWNER='1db52edc8588d481a8f122ae8b8819ff'
REWARD_COUNT_OWNER='8d304129592f349d59ad50427c968828'
HEALTH_OWNER='d36c1f99bfb574669983135ff60d5140'
BOSS_REWARD_RANK_OWNER='45f4eae90cfdd47a2bac4c5c51bbc9d7'
SKILL_FRAME_OWNER='5cc0a1de0b0324e13860765d81adcb03'
UGUI='f4688fdb7df04437aeb418b961361dc5';WORLD='9541d86e2fd84c1d9990edf0852d74ab';LEGACY='5f7201a12d95ffc409449d95f23cf332'
roles=['Unassigned','Title','SectionTitle','Body','Action','Label','Numeric','Caption','Display','Timer','CombatNumeric']
roots=set(re.findall(r'path: (Assets/.*\.unity)',(ROOT/'ProjectSettings/EditorBuildSettings.asset').read_text()))
for folder in ['Assets/Scripts','Assets/Prefabs','Assets/Resources','Assets/Scenes']:
 roots.update(str(p.relative_to(ROOT)) for p in (ROOT/folder).rglob('*.prefab'))
queue=list(roots);seen=set();texts=[];assets=[];legacy=[]
while queue:
 path=queue.pop()
 if path in seen:continue
 seen.add(path);p=ROOT/path
 if not p.exists():continue
 if p.suffix not in ['.prefab','.unity','.asset']:continue
 if p.suffix=='.asset' and p.stat().st_size>4_000_000:continue
 s=p.read_text(errors='replace')
 for g in set(re.findall(r'guid: ([0-9a-f]{32})',s)):
  other=GUID.get(g,'')
  if other.endswith(('.prefab','.unity')) or (other.endswith('.asset') and other.startswith(('Assets/Resources','Assets/Scripts'))):queue.append(other)
 if p.suffix=='.asset':continue
 blocks={m[2]:(m[1],m[3]) for m in re.finditer(r'^--- !u!(\d+) &(-?\d+)(?: stripped)?\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
 canvases={re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}',b,re.M)[1] for i,(c,b) in blocks.items() if c=='223' and re.search(r'^  m_GameObject:',b,re.M)}
 names={i:field(b,'m_Name') for i,(c,b) in blocks.items() if c=='1'}
 trans={};go_trans={};style_go={};ignored_go=set();damage_go=set();runtime_level_texts=set();reward_count_texts=set();health_texts=set();boss_reward_rank_texts=set();skill_frame_values=set()
 wave_count_texts=set()
 for i,(c,b) in blocks.items():
  gm=re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}',b,re.M)
  go=gm[1] if gm else ''
  if c in ['4','224']:
   parent=re.search(r'^  m_Father: \{fileID: (-?\d+)\}',b,re.M)
   trans[i]=(go,parent[1] if parent else '0',b);go_trans[go]=i
  if f'guid: {STYLE}' in b:style_go[go]=(i,b)
  if f'guid: {IGNORE}' in b:ignored_go.add(go)
  if any(f'guid: {g}' in b for g in DAMAGE_OWNERS):damage_go.add(go)
  if f'guid: {RUNTIME_LEVEL_OWNER}' in b:
   runtime_level_texts.update(re.findall(r'^  lv: \{fileID: (-?\d+)\}',b,re.M))
  if f'guid: {WAVE_SLIDER_OWNER}' in b:
   wave_count_texts.update(re.findall(r'^  count: \{fileID: (-?\d+)\}',b,re.M))
  if f'guid: {REWARD_COUNT_OWNER}' in b:
   reward_count_texts.update(re.findall(r'^  count: \{fileID: (-?\d+)\}',b,re.M))
  if f'guid: {BOSS_REWARD_RANK_OWNER}' in b:
   boss_reward_rank_texts.update(re.findall(r'^  rankLabel: \{fileID: (-?\d+)\}',b,re.M))
  if f'guid: {SKILL_FRAME_OWNER}' in b:
   skill_frame_values.update(re.findall(r'^  (?:lv_Text|slider_Text): \{fileID: (-?\d+)\}',b,re.M))
  if f'guid: {HEALTH_OWNER}' in b:
   health_texts.update(re.findall(r'^  healthText: \{fileID: (-?\d+)\}',b,re.M))
 def pathof(go,visited=None):
  visited=set() if visited is None else visited
  if go in visited:return names.get(go,'?')
  visited.add(go);tr=trans.get(go_trans.get(go,''));n=names.get(go,'?')
  if not tr or tr[1]=='0':return '/'+n
  pt=trans.get(tr[1]);return (pathof(pt[0],visited) if pt else '')+'/'+n
 def scaleof(go):
  total=1.0;visited=set()
  while go not in canvases and go not in visited:
   visited.add(go); t=trans.get(go_trans.get(go,''))
   if not t:break
   m=re.search(r'm_LocalScale: \{x: ([-.\d]+)',t[2])
   if m:total*=abs(float(m[1]))
   t=trans.get(t[1]);go=t[0] if t else ''
  return max(.001,total)
 count=0
 for i,(c,b) in blocks.items():
  native=c=='102'
  legacy_script=c=='114' and f'guid: {LEGACY}' in b
  if not native and not legacy_script and (c!='114' or not re.search(r'^  m_fontSize:',b,re.M) or not any(f'guid: {g}' in b for g in [UGUI,WORLD])):continue
  gm=re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}',b,re.M);go=gm[1]
  st=style_go.get(go);role=field(st[1],'role','0') if st else '0'
  role=roles[int(role)] if role.isdigit() and int(role)<len(roles) else role
  tr=trans.get(go_trans.get(go,''),('','',''))[2]
  entry=dict(asset=path,id=i,go=go,path=pathof(go),role=role,style_id=st[0] if st else None,
   damageOwner=go in damage_go,languageIndependentDamage=go in damage_go and go in ignored_go and st is None,
   languageIndependentRuntimeLevel=i in runtime_level_texts and go in ignored_go and st is None,
   languageIndependentWaveCount=i in wave_count_texts and go in ignored_go and st is None,
   languageIndependentRewardCount=i in reward_count_texts and go in ignored_go and st is None,
   languageIndependentResourceBar="/Group_ResourceBar/" in pathof(go) and go in ignored_go and st is None,
   languageIndependentBossRewardRank=i in boss_reward_rank_texts and go in ignored_go and st is None,
   languageIndependentSkillFrameValue=i in skill_frame_values and go in ignored_go and st is None,
   languageIndependentHealth=i in health_texts and go in ignored_go and st is None,
   referenceScale=scaleof(go),size=field(b,'m_fontSize'),maximum=field(b,'m_fontSizeMax'),minimum=field(b,'m_fontSizeMin'),auto=field(b,'m_enableAutoSizing'),
   text=field(b,'m_text')[:150],rect=field(tr,'m_SizeDelta'),scale=field(tr,'m_LocalScale'),color=field(b,'m_fontColor'))
  if native or legacy_script:legacy.append(entry)
  else:texts.append(entry);count+=1
 if count:assets.append(dict(path=path,definitions=count))
result=dict(scope='Build scenes, first-party prefabs/resources, and their referenced prefab/asset dependencies. Unreferenced vendor demos excluded.',roots=sorted(roots),scanned=len(seen),assets=sorted(assets,key=lambda x:x['path']),texts=sorted(texts,key=lambda x:(x['asset'],x['path'])),legacy=legacy)
if __name__=='__main__':
 out=ROOT/'Docs/TypographyReferences/Implementation/source-audit-after.json'
 out.parent.mkdir(exist_ok=True)
 out.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
 manifest_path=ROOT/'Docs/TypographyReferences/Implementation/applied-korean-roles.json'
 if manifest_path.exists():
  manifest=json.loads(manifest_path.read_text()); by_text={(e['asset'],e['id']):e for e in result['texts']}
  documents={}
  for entry in manifest:
   current=by_text.get((entry['asset'],entry['id']))
   if not current:continue
   if entry['asset'] not in documents:
    content=(ROOT/entry['asset']).read_text()
    documents[entry['asset']]={m[1]:m[2] for m in re.finditer(r'^--- !u!114 &(-?\d+)\n(.*?)(?=^--- !u!|\Z)',content,re.M|re.S)}
   style=documents[entry['asset']].get(current['style_id'],'')
   settings={}
   for name,value in re.findall(r'^  (role|legacyRole|korean\w+): ([^\n]+)',style,re.M):
    if value.startswith('{'):settings[name]={k:float(v) for k,v in re.findall(r'(\w+): ([-.\d]+)',value)}
    else:
     try:settings[name]=float(value) if '.' in value else int(value)
     except ValueError:settings[name]=value
   entry['role']=current['role'];entry['settings']=settings
  manifest_path.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
 print('Scanned',len(seen),'dependencies;',len(assets),'assets;',len(texts),'TMP definitions; roles:',dict(collections.Counter(x['role'] for x in texts)))
 if legacy or any((x['role']=='Unassigned' and not (x['languageIndependentDamage'] or x['languageIndependentRuntimeLevel'] or x['languageIndependentWaveCount'] or x['languageIndependentRewardCount'] or x['languageIndependentResourceBar'] or x['languageIndependentHealth'] or x['languageIndependentBossRewardRank'] or x['languageIndependentSkillFrameValue'])) or (x['damageOwner'] and not x['languageIndependentDamage']) for x in texts):raise SystemExit('Uncovered text definitions or a localized damage owner; inspect source-audit-after.json')
