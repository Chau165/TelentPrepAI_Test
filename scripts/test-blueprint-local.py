"""HTTP smoke test on an isolated LocalDB schema through migration 004.
Run from the repo root with Python + requests and a Release build of TPAI.Api.
Requires ACADEMIC_MANAGER role and TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING.
Creates unique fixture data, never resets or deletes rows. No live AI calls.
"""
import json, os, re, socket, subprocess, tempfile, threading, time, uuid, requests
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer

class Fake(BaseHTTPRequestHandler):
    books=0
    incomplete=True
    def log_message(self,*a): pass
    def do_GET(self):
        path=self.path
        data={}
        if path.endswith('/progress'): data=dict(status='completed',indexed_count=1)
        if path=='/api/books':
            Fake.books+=1
            data=dict(book={'id':'book'},proposal={'title':'Test'})
        if path.endswith('/spine'): data=dict(spine={'chapters':[dict(id='intro',content_type='overview',page_ids=['guide']),dict(id='ch',title='Đại số',page_ids=['p1']),dict(id='ch2',title='Ứng dụng',page_ids=['p2'],prerequisites=['Đại số'])]})
        if '/pages/' in path or path.endswith('/compile-page'):
            p=path.split('/')[-1]
            data=dict(page=dict(id=p,status='partial' if Fake.incomplete else 'ready',chapter_id='ch' if p=='p1' else 'ch2',book_id='book',title='Bài '+p,learning_objectives=['Giải bài '+p],blocks=[dict(content='Phương trình và bài tập có lời giải. '*12+str(uuid.uuid4()))]))
        self.send_response(200); self.send_header('Content-Type','application/json'); self.end_headers()
        self.wfile.write(json.dumps(data).encode())
    def do_POST(self):
        self.rfile.read(int(self.headers.get('Content-Length',0)))
        self.do_GET()
server=ThreadingHTTPServer(('127.0.0.1',0),Fake)
threading.Thread(target=server.serve_forever,daemon=True).start()
env=os.environ.copy()
email=uuid.uuid4().hex+"@example.local"
pw=uuid.uuid4().hex+'Aa1!'
cs=env['TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING']
if os.getenv("TPAI_RUN_SQLSERVER_CRUD") != "1" or not re.fullmatch(
        r"Server=\(localdb\)\\MSSQLLocalDB;Database=TalentPrepAI_[a-zA-Z0-9_]+_Test;Integrated Security=True;TrustServerCertificate=True;?", cs, re.I):
    raise RuntimeError("Requires explicit opt-in and disposable LocalDB connection")
env.update(GooglePlaces__ApiKey='',ASPNETCORE_ENVIRONMENT='Development',ConnectionStrings__DefaultConnection=cs,AcademicStaging__RootPath=tempfile.mkdtemp(),Database__ApplyMigrations='false',AcademicAuth__BootstrapManager='true',AcademicAuth__BootstrapEmail=email,ACADEMIC_BOOTSTRAP_PASSWORD=pw,AcademicAuth__SigningKey=uuid.uuid4().hex*2,TPAI_ENABLE_LOCAL_MANAGER_BOOTSTRAP='I_UNDERSTAND_LOCALDB_TEST_ONLY',DeepTutor__BaseUrl='http://127.0.0.1:'+str(server.server_port),DeepTutor__UsernameEnv='FAKE_USER',DeepTutor__PasswordEnv='FAKE_PASSWORD')
with socket.socket() as port:
    port.bind(('127.0.0.1',0))
    base='http://127.0.0.1:'+str(port.getsockname()[1])
session=requests.Session()
session.trust_env=False
def call(path,body=None,expected=None,**kw):
    r=session.request('POST' if body is not None or kw else 'GET',base+'/api/academic/'+path,json=body,timeout=20,**kw)
    if not (r.status_code==expected if expected else r.ok): raise Exception(path,r.status_code,r.text[:400])
    return r.json()
with tempfile.TemporaryFile() as out:
    proc=subprocess.Popen(['dotnet','bin/Release/net8.0/TPAI.Api.dll','--urls',base],cwd='backend/src/TPAI.Api',env=env,stdout=out,stderr=out,creationflags=subprocess.CREATE_NO_WINDOW)
    try:
        for i in range(60):
            if proc.poll()!=None: raise Exception('startup')
            try:
                call('flow/',expected=401);break
            except requests.ConnectionError: time.sleep(.3)
        else: raise TimeoutError('API did not start')
        t=call('auth/login',dict(email=email,password=pw))['accessToken']
        session.headers.update(Authorization='Bearer '+t)
        assert len(call('flow/wards'))==3321
        call('flow/places?query=test',expected=503)
        assert call('flow/schools?q=nguyen+hue')
        name='Trường '+uuid.uuid4().hex[:8]
        setup=dict(name=name,address='A',province='01',ward='00004',level='THPT',exam='Thi',reference='QĐ 1',subject='Toán',grade=9,year=2026)
        call('flow/',dict(setup,province='79'),422)
        id=call('flow/',setup)['id']; path='flow/'+id
        assert any(x['id']==id for x in call('flow/'))
        print('config',id)
        rule=next(r for r in call('rulesets?take=500') if r['targetSchoolName']==name)
        call('rulesets/'+rule['id']+'/publish',{},409)
        school=next(s for s in call('flow/schools?q='+name) if s['name']==name)
        assert call('flow/',dict(schoolId=school['id'],year=2027,exam='Thi khác',grade=9,subject='Toán',reference='QD'))['id']!=id
        call(path+'/publish',dict(revision=0),422)
        m=call('sources/stage',files={'file':('test.txt',b'Example school documents '*30,'text/plain'),'flowId':(None,id)})
        assert call('sources/'+m['id']+'/index',{})['status']=='INDEXED'
        assert call(path+'/sources')[0]['learningMaterialId']==None
        call(path+'/revisions',dict(revision=0,sourceId=m['id']),422)
        assert call(path)['revision']==0
        Fake.incomplete=False
        call(path+'/revisions',dict(revision=0,sourceId=m['id']))
        assert Fake.books==1, 'expected resume with the same book'
        def rows():return call(path)['history'][-1]['lessons']
        a=rows(); assert len(a)==2
        a[1]['locked']=True
        assert a[1]['requires']==[a[0]['id']]
        a[0]['requires']=[a[1]['id']]
        call(path+'/revisions',dict(revision=1,lessons=a),422)
        a[0]['requires']=[]
        call(path+'/revisions',dict(revision=1,lessons=a))
        for rev in [2,3]:
            prev=rows()
            call(path+'/revisions',dict(revision=rev,target=a[0]['id'],feedback='Sửa bài'))
            assert rows()[1]==a[1] and rows()[0]['body']!=prev[0]['body']
        print('revisions OK')
        call(path+'/publish',dict(revision=4),422)
        call(path+'/approve',dict(revision=3,maxScore=10),422)
        from pathlib import Path
        staged_file=next((Path(env['AcademicStaging__RootPath'])/'sources'/m['id'].replace('-','')).glob('*.txt'))
        original=staged_file.read_bytes()
        staged_file.write_bytes(b'modified')
        call(path+'/approve',dict(revision=4,maxScore=10),422)
        assert call(path)['approvedAt'] is None
        staged_file.write_bytes(original)
        for action in ['approve','approve']:
            call(path+'/'+action,dict(revision=4,maxScore=10))
        call('curricula/'+id+'/publish',{},409)
        assert call(path+'/sources')[0]['learningMaterialId']==m['id']
        assert len(call('curricula/'+id+'/lesson-drafts'))==2
        for action in ['publish','publish']:call(path+'/'+action,dict(revision=4,maxScore=10))
        assert call(path)['publishedAt']
        call(path+'/revisions',dict(revision=4,lessons=a),409)
        print('PASS')
    finally:
        proc.terminate();proc.wait()
        server.shutdown()
