"""Inspect original VRM humanoids, skinning and geometry around the head."""
import json
import mmap
from pathlib import Path
import numpy as np
from verify_native_vrm_cache import header, accessor

ROOT=Path(__file__).resolve().parents[1]
MODELS=Path('G:/Subnautica/BepInEx/plugins/PlayerModelReplacer/Models')

def local(node):
    if 'matrix' in node:return np.array(node['matrix']).reshape(4,4).T
    x,y,z,w=node.get('rotation',[0,0,0,1])
    r=np.array([[1-2*y*y-2*z*z,2*x*y-2*z*w,2*x*z+2*y*w],
                [2*x*y+2*z*w,1-2*x*x-2*z*z,2*y*z-2*x*w],
                [2*x*z-2*y*w,2*y*z+2*x*w,1-2*x*x-2*y*y]])
    m=np.eye(4);m[:3,:3]=r@np.diag(node.get('scale',[1,1,1]));m[:3,3]=node.get('translation',[0,0,0]);return m

def analyze(path):
    with path.open('rb') as file:
        doc,start=header(file);nodes=doc['nodes'];parents={c:p for p,n in enumerate(nodes) for c in n.get('children',[])}
        worlds={}
        def world(i):
            if i not in worlds:worlds[i]=(world(parents[i]) if i in parents else np.eye(4))@local(nodes[i])
            return worlds[i]
        roles={b['bone']:b['node'] for b in doc['extensions']['VRM']['humanoid']['humanBones']}
        head=roles['head'];neck=roles.get('neck',head)
        def desc(i,root):
            while True:
                if i==root:return True
                if i not in parents:return False
                i=parents[i]
        parts=[];positions=[]
        with mmap.mmap(file.fileno(),0,access=mmap.ACCESS_READ) as binary:
            for node_index,node in enumerate(nodes):
                if 'mesh' not in node:continue
                skin=doc['skins'][node['skin']] if 'skin' in node else None
                if skin:
                    joints=skin['joints'];binds=accessor(doc,skin['inverseBindMatrices'],binary,start).reshape(-1,4,4).transpose(0,2,1) if 'inverseBindMatrices'in skin else np.repeat(np.eye(4)[None],len(joints),axis=0)
                    matrices=np.stack([world(j)@bind for j,bind in zip(joints,binds)])
                    is_head=np.array([desc(j,head) for j in joints]);is_neck=np.array([desc(j,neck) for j in joints])
                for primitive in doc['meshes'][node['mesh']]['primitives']:
                    attrs=primitive['attributes'];p=accessor(doc,attrs['POSITION'],binary,start);p4=np.concatenate([p,np.ones((len(p),1))],axis=1)
                    hweight=np.zeros(len(p));nweight=hweight.copy()
                    if skin and 'JOINTS_0'in attrs:
                        indices=accessor(doc,attrs['JOINTS_0'],binary,start).astype(int);weights=accessor(doc,attrs['WEIGHTS_0'],binary,start)
                        if doc['accessors'][attrs['WEIGHTS_0']].get('normalized'):weights=weights/np.iinfo(weights.dtype).max
                        transformed=np.einsum('nvij,nj->nvi',matrices[indices],p4)
                        pworld=(transformed*weights[:,:,None]).sum(axis=1)[:,:3]
                        hweight=(is_head[indices]*weights).sum(axis=1);nweight=(is_neck[indices]*weights).sum(axis=1)
                    else:pworld=(world(node_index)@p4.T).T[:,:3]
                    referenced=np.unique(accessor(doc,primitive['indices'],binary,start).ravel().astype(int)) if 'indices' in primitive else np.arange(len(pworld))
                    pworld=pworld[referenced];hweight=hweight[referenced];nweight=nweight[referenced]
                    positions.append(pworld)
                    parts.append(({'node':node_index,'mesh':doc['meshes'][node['mesh']].get('name',''),
                                   'material':doc['materials'][primitive.get('material',0)].get('name',''),
                                   'referenced_vertices':len(pworld),'head_weighted':int((hweight>.01).sum()),'neck_weighted':int((nweight>.01).sum())},pworld,hweight,nweight))
        allp=np.concatenate(positions);height=float(allp[:,1].max()-allp[:,1].min());head_pos=world(head)[:3,3]
        center=head_pos+np.array([0,height*.045,0]);radius=height*.10
        rows=[]
        for row,p,h,n in parts:
            region=np.linalg.norm(p-center,axis=1)<radius
            row.update(head_region=int(region.sum()),head_region_without_head_weight=int((region&(h<=.01)).sum()),head_region_without_neck_weight=int((region&(n<=.01)).sum()))
            rows.append(row)
        return {'model':path.stem,'source':str(path),'height':height,'head_region_center':center.tolist(),'head_region_radius':radius,
                'roles':{r:{'index':i,'name':nodes[i].get('name',''),'position':world(i)[:3,3].tolist(),'parent':parents.get(i)} for r,i in roles.items() if r in ['hips','chest','upperChest','neck','head','leftEye','rightEye']},
                'first_person':doc['extensions']['VRM'].get('firstPerson',{}),'parts':rows}

def main():
    results=[analyze(next(MODELS.rglob(name+'.vrm'))) for name in ['Jaiboi','Om']]
    target=ROOT/'build/native-head-analysis';target.mkdir(parents=True,exist_ok=True)
    (target/'models.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
    for model in results:
        rows=model['parts']
        print(model['model'],'height=',round(model['height'],3),'head=',model['roles']['head'],'neck=',model['roles'].get('neck'))
        print('head-region vertices',sum(r['head_region'] for r in rows),'without Head weights',sum(r['head_region_without_head_weight'] for r in rows),'without Neck weights',sum(r['head_region_without_neck_weight'] for r in rows))
        for r in sorted(rows,key=lambda r:r['head_region'],reverse=True)[:6]:print(r)

if __name__=='__main__':main()
