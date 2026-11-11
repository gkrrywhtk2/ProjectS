import json,hashlib,uuid
from pathlib import Path
import numpy as np,soundfile as sf
r=Path('/Users/kimseungki/Unity/ProjectS');w=Path('/private/tmp/whispering-forest-n2jqqhfl');m=json.loads((w/'generation.json').read_text());take=m['takes'][0]
x,sr=sf.read(take['path'],always_2d=True);assert sr==44100 and x.shape[1]==2 and np.isfinite(x).all();assert len(x)==sr*125
# A 125-second source with a 5-second circular overlap produces exactly 120 seconds.
n=sr*120;k=sr*5;y=x[k:k+n].copy();weight=np.linspace(0,1,k)[:,None];y[-k:]=x[-k:]*(1-weight)+x[:k]*weight
y-=y.mean(axis=0);scale=min(10**(-3/20)/np.max(np.abs(y)),10**(-21/20)/np.sqrt(np.mean(y*y)));y*=scale
assert np.isfinite(y).all() and np.max(np.abs(y))<1
out=r/'Assets/Sounds/Generated/Music';out.mkdir(parents=True,exist_ok=True);p=out/'WhisperingForest_120s_Loop.wav';assert not p.exists();sf.write(p,y,sr,subtype='PCM_16');z,_=sf.read(p,always_2d=True)
# Actual serialized endpoints, compared with ordinary consecutive samples.
jump=np.abs(z[0]-z[-1]);steps=np.abs(np.diff(z,axis=0));rms_blocks=[float(np.sqrt(np.mean(b*b))) for b in np.array_split(z,120)]
report=r/'Docs/Reports/WhisperingForestBGM-2026-11-09';report.mkdir(exist_ok=True);sf.write(report/'loop-boundary-preview.wav',np.concatenate([z[-sr*10:],z[:sr*10]]),sr,subtype='PCM_16')
record={'source':take,'model_status':m['audio_status'],'output':str(p),'sha256':hashlib.sha256(p.read_bytes()).hexdigest(),'seconds':len(z)/sr,'sample_rate':sr,'channels':2,'sample_format':'PCM16','peak_dbfs':float(20*np.log10(np.max(abs(z)))),'rms_dbfs':float(20*np.log10(np.sqrt(np.mean(z*z)))),'full_scale_samples':int(np.count_nonzero(abs(z)>=32767/32768)),'nonfinite':int(np.count_nonzero(~np.isfinite(z))),'seam_jump_per_channel':jump.tolist(),'ordinary_step_99th_percentile_per_channel':np.quantile(steps,.99,axis=0).tolist(),'per_second_rms':rms_blocks,'loop_method':'5-second linear circular overlap-add: source[5:125], final 5 seconds blend source[120:125] with source[0:5]','preview':'last 10 seconds followed immediately by first 10 seconds','listening_and_musical_loop_quality':'not_assessed','runtime_mapping':'not_added'}
assert np.all(jump<np.quantile(steps,.99,axis=0)), 'Boundary jump unusually large'
(report/'verification.json').write_text(json.dumps(record,indent=2)+'\n')
meta=Path(str(p)+'.meta');meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nAudioImporter:\n  externalObjects: {}\n  serializedVersion: 8\n  defaultSettings:\n    serializedVersion: 2\n    loadType: 2\n    sampleRateSetting: 0\n    sampleRateOverride: 44100\n    compressionFormat: 1\n    quality: 0.75\n    conversionMode: 0\n    preloadAudioData: 0\n  platformSettingOverrides: {}\n  forceToMono: 0\n  normalize: 1\n  loadInBackground: 1\n  ambisonic: 0\n  3D: 1\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
foldermeta=Path(str(out)+'.meta')
if not foldermeta.exists():foldermeta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n')
print(json.dumps({k:v for k,v in record.items() if k in ['output','seconds','peak_dbfs','rms_dbfs','seam_jump_per_channel','full_scale_samples']},indent=2))
