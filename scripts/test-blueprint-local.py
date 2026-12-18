"""HTTP smoke test on an isolated LocalDB schema through migrations 004–005.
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
            data=dict(page=dict(id=p,status='partial' if Fake.incomplete else 'ready',chapter_id='ch' if p=='p1' else 'ch2',book_id='book',title='Bài '+p,learning_objectives=['Giải bài '+p],taxonomy=dict(domain='Đại số',topic='Phương trình' if p=='p1' else 'Ứng dụng',skills=[dict(name='Giải '+p,objectives=['Giải bài '+p])]),blocks=[dict(content='Phương trình và bài tập có lời giải. '*12+str(uuid.uuid4()))]))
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
        setup=dict(name=name,address='A',province='01',ward='00004',level='THPT',exam='Thi',reference='QĐ 1',subject='Toán',grade=9,year=2026,confirmSchoolData=True)
        call('flow/',dict(setup,province='79'),422)
        id=call('flow/',setup)['id']; path='flow/'+id
        assert any(x['id']==id for x in call('flow/'))
        print('config',id)
        rule=next(r for r in call('rulesets?take=500') if r['targetSchoolName']==name)
        call('rulesets/'+rule['id']+'/publish',{},409)
        school=next(s for s in call('flow/schools?q='+name) if s['name']==name)
        assert call('flow/',dict(schoolId=school['id'],year=2027,exam='Thi khác',grade=9,subject='Toán',reference='QD'))['id']!=id
        multi_exam='Thi nhiều môn '+uuid.uuid4().hex[:8]
        multi_setup=dict(schoolId=school['id'],year=2027,exam=multi_exam,grade=9,reference='QD-MULTI')
        multi_ids=[call('flow/',dict(multi_setup,subject=subject))['id'] for subject in ['Toán','Văn','Anh']]
        assert call('flow/',dict(multi_setup,subject='Toán'))['id']==multi_ids[0]
        multi_flows=[call('flow/'+flow_id) for flow_id in multi_ids]
        assert len({f['trackId'] for f in multi_flows})==1 and len({f['ruleSetId'] for f in multi_flows})==1
        call('flow/'+multi_ids[0]+'/publish',dict(revision=0,maxScore=10),422)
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
        m2=call('sources/stage',files={'file':('second.txt',b'Second curriculum source '*30,'text/plain'),'flowId':(None,id)})
        call('sources/'+m2['id']+'/index',{})
        call(path+'/revisions',dict(revision=1,sourceId=m2['id']))
        assert call(path)['revision']==2
        a=rows(); assert len(a)==4 and len({r['sourceId'] for r in a})==2
        a[1]['locked']=True
        assert a[1]['requires']==[a[0]['id']]
        a[0]['requires']=[a[1]['id']]
        call(path+'/revisions',dict(revision=2,lessons=a),422)
        a[0]['requires']=[]
        call(path+'/revisions',dict(revision=2,lessons=a))
        for rev in [3,4]:
            prev=rows()
            call(path+'/revisions',dict(revision=rev,target=a[0]['id'],feedback='Sửa bài'))
            assert rows()[1]==a[1] and rows()[0]['body']!=prev[0]['body']
        print('revisions OK')
        call(path+'/publish',dict(revision=5),422)
        call(path+'/approve',dict(revision=4,maxScore=10),422)
        from pathlib import Path
        staged_file=next((Path(env['AcademicStaging__RootPath'])/'sources'/m['id'].replace('-','')).glob('*.txt'))
        original=staged_file.read_bytes()
        staged_file.write_bytes(b'modified')
        call(path+'/approve',dict(revision=5,maxScore=10),422)
        assert call(path)['approvedAt'] is None
        staged_file.write_bytes(original)
        for action in ['approve','approve']:
            call(path+'/'+action,dict(revision=5,maxScore=10))
        call('rulesets/'+rule['id']+'/publish',{},409)
        call(path+'/publish',dict(revision=5,maxScore=10),422)
        call(path+'/rule-source/review',dict(revision=5,sourceType='WIKIDATA',decision='VERIFIED',evidence='https://example.org',note='invalid source type'),422)
        call(path+'/rule-source/review',dict(revision=5,sourceType='UNSPECIFIED',decision='ACCEPTED_UNRESOLVED',note='Chưa xác minh được văn bản gốc.'),200)
        call(path+'/citations/review',dict(revision=5,citations=[]),422)
        decisions=[]
        for lesson in rows():
            for citation in lesson.get('citationReviews',[]):
                decisions.append(dict(lessonId=lesson['id'],text=citation['text'],decision='ACCEPTED_UNRESOLVED',note='Chấp nhận chưa xác minh, có ghi nhận.'))
        call(path+'/citations/review',dict(revision=5,citations=decisions),200)
        call('curricula/'+id+'/publish',{},409)
        assert next(source for source in call(path+'/sources') if source['id']==m['id'])['learningMaterialId']==m['id']
        assert len(call('curricula/'+id+'/lesson-drafts'))==4
        for action in ['publish','publish']:call(path+'/'+action,dict(revision=5,maxScore=10))
        assert call(path)['publishedAt']
        call(path+'/revisions',dict(revision=5,lessons=a),409)
        multi_sources=[]
        for flow_id, subject in zip(multi_ids,['Toán','Văn','Anh']):
            source=call('sources/stage',files={'file':(subject+'.txt',(subject+' curriculum source ')*30,'text/plain'),'flowId':(None,flow_id)})
            call('sources/'+source['id']+'/index',{})
            call('flow/'+flow_id+'/revisions',dict(revision=0,sourceId=source['id']))
            assert call('flow/'+flow_id)['revision']==1
            multi_sources.append(source)
        for flow_id in multi_ids[:2]:call('flow/'+flow_id+'/approve',dict(revision=1,maxScore=10))
        call('flow/'+multi_ids[0]+'/publish',dict(revision=1,maxScore=10),422)
        call('flow/'+multi_ids[2]+'/approve',dict(revision=1,maxScore=10))
        call('flow/'+multi_ids[0]+'/rule-source/review',dict(revision=1,sourceType='UNSPECIFIED',decision='ACCEPTED_UNRESOLVED',note='Đã ghi nhận nguồn quy chế chưa xác minh.'),200)
        for flow_id in multi_ids:
            decisions=[]
            for lesson in call('flow/'+flow_id)['history'][-1]['lessons']:
                for citation in lesson.get('citationReviews',[]):
                    decisions.append(dict(lessonId=lesson['id'],text=citation['text'],decision='ACCEPTED_UNRESOLVED',note='Chấp nhận chưa xác minh, có ghi nhận.'))
            call('flow/'+flow_id+'/citations/review',dict(revision=1,citations=decisions),200)
        call('flow/'+multi_ids[0]+'/publish',dict(revision=1,maxScore=10))
        published=[call('flow/'+flow_id) for flow_id in multi_ids]
        assert all(flow['publishedAt'] for flow in published)
        assert len({flow['trackId'] for flow in published})==1 and len({flow['ruleSetId'] for flow in published})==1
        assert len(call('tracks/'+published[0]['trackId']+'/components'))==3
        assert len(call('curricula/'+multi_ids[0]+'/lesson-drafts'))==6
        print('three-subject approval/publication OK')
        print('PASS')
    finally:
        proc.terminate();proc.wait()
        server.shutdown()
