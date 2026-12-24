import hashlib,io,os,sys,tarfile
here=os.path.dirname(os.path.abspath(__file__))
src,out=os.path.join(here,'..','2D Mocap'),sys.argv[1]
root='Assets/2D Mocap'
def meta(path,isdir):
    g=hashlib.md5(('2d-mocap/'+path).encode()).hexdigest()
    imp='DefaultImporter'; head='folderAsset: yes\n' if isdir else ''
    if path.endswith('.cs'): imp='MonoImporter'
    elif path.endswith('.asmdef'): imp='AssemblyDefinitionImporter'
    elif path.endswith(('.md','.bytes')): imp='TextScriptImporter'
    if path.endswith('.png'): return g,f'fileFormatVersion: 2\nguid: {g}\n' # Unity fills in the rest
    extra='  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n' if imp=='MonoImporter' else ''
    return g,f'fileFormatVersion: 2\nguid: {g}\n{head}{imp}:\n  externalObjects: {{}}\n{extra}  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
with tarfile.open(out,'w:gz',format=tarfile.USTAR_FORMAT) as t:
    def add(name,data):
        i=tarfile.TarInfo(name); i.size=len(data); i.mode=0o644; t.addfile(i,io.BytesIO(data))
    def item(rel,full):
        path=root+('/'+rel if rel else ''); d=os.path.isdir(full); g,m=meta(path,d)
        if not d: add(g+'/asset',open(full,'rb').read())
        open(full+'.meta','w').write(m) if rel else None
        add(g+'/asset.meta',m.encode()); add(g+'/pathname',path.encode())
    item('',src)
    for b,ds,fs in os.walk(src):
        ds.sort()
        for n in ds+sorted(x for x in fs if not x.endswith('.meta')): f=os.path.join(b,n); item(os.path.relpath(f,src),f)
