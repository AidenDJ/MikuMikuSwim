"""Verify that compact native VRM caches preserve all geometry/morph accessors."""
import hashlib
import json
import mmap
import os
from pathlib import Path
import struct
import sys
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
CACHES = [ROOT / 'build/adaptive-ik/Cache/NativeVRM',
          Path('G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Cache/NativeVRM'),
          Path(os.environ['TEMP']) / 'MMS-NativeVRM']

def header(file):
    file.seek(12)
    size, kind = struct.unpack('<II', file.read(8))
    assert kind == 0x4e4f534a
    data = json.loads(file.read(size))
    file.read(8)
    return data, file.tell()

def accessor(doc, index, binary, start):
    a = doc['accessors'][index]
    dtype = {5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'}[a['componentType']]
    channels = {'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}[a['type']]
    count = a['count']
    if 'bufferView' in a:
        view = doc['bufferViews'][a['bufferView']]
        offset = start + view.get('byteOffset',0) + a.get('byteOffset',0)
        row = np.dtype(dtype).itemsize * channels
        result = np.ndarray((count,channels),dtype,buffer=binary,offset=offset,strides=(view.get('byteStride',row),np.dtype(dtype).itemsize)).copy()
    else:
        result = np.zeros((count,channels),dtype)
    sparse = a.get('sparse')
    if sparse:
        i = sparse['indices']; v = sparse['values']
        iv=doc['bufferViews'][i['bufferView']]; vv=doc['bufferViews'][v['bufferView']]
        indices=np.frombuffer(binary,{5121:'u1',5123:'<u2',5125:'<u4'}[i['componentType']],sparse['count'],start+iv.get('byteOffset',0)+i.get('byteOffset',0)).copy()
        values=np.frombuffer(binary,dtype,sparse['count']*channels,start+vv.get('byteOffset',0)+v.get('byteOffset',0)).copy().reshape(-1,channels)
        result[indices]=values
    return result

def main():
    sys.stdout.reconfigure(encoding='utf-8')
    fixtures=json.loads((ROOT/'build/native-vrm-support/model-fixtures.json').read_text(encoding='utf-8-sig'))
    passed=0
    for fixture in fixtures:
        source=Path(fixture['path'])
        candidates=[]
        for limit in [256,512,1024,2048,4096,8192]:
            prefix=f"{source}|{fixture['length']}|{fixture['ticks']}|{limit}"
            keys=[prefix+'|v2']
            for normal in [256,512,1024,2048,4096,8192]:
                keys.append(f'{prefix}|{normal}|v4')
                keys.extend(f'{prefix}|{normal}|{budget*1048576}|v3' for budget in range(64,769,64))
            for key in keys:
                for cache in CACHES:
                    cached=cache/(hashlib.sha256(key.encode()).hexdigest().upper()+'.vrm')
                    if cached.exists():candidates.append(cached)
        if not candidates:
            print('CACHE_NOT_READY',source.name)
            continue
        cached=max(candidates,key=lambda p:p.stat().st_mtime_ns)
        with source.open('rb') as original,cached.open('rb') as compact:
            a,ao=header(original); b,bo=header(compact)
            for field in ['nodes','skins','meshes','materials','extensions','animations']:
                assert same_json(a.get(field),b.get(field)),(source,field)
            assert len(a['accessors'])==len(b['accessors'])
            with mmap.mmap(original.fileno(),0,access=mmap.ACCESS_READ) as am,mmap.mmap(compact.fileno(),0,access=mmap.ACCESS_READ) as bm:
                for index in range(len(a['accessors'])):
                    x=accessor(a,index,am,ao); y=accessor(b,index,bm,bo)
                    assert np.array_equal(x,y,equal_nan=True),(source,index)
        print('NATIVE_CACHE_GEOMETRY_PASS',source.name,'accessors='+str(len(a['accessors'])),'MB='+str(round(source.stat().st_size/1048576,1))+' -> '+str(round(cached.stat().st_size/1048576,1)))
        passed+=1
    print('CACHES_VERIFIED',passed)

def same_json(a,b):
    if isinstance(a,dict) and isinstance(b,dict):return a.keys()==b.keys() and all(same_json(a[k],b[k]) for k in a)
    if isinstance(a,list) and isinstance(b,list):return len(a)==len(b) and all(same_json(x,y) for x,y in zip(a,b))
    # Both importers consume transforms/material numbers as IEEE float32. Mono
    # and CPython can differ by a float64 ULP while parsing the same decimal.
    if isinstance(a,float) and isinstance(b,(float,int)):return np.float32(a)==np.float32(b)
    return a==b

if __name__=='__main__':main()
