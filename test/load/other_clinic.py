# Signs in as clinic 5 and calls each GET/POST/PUT/DELETE of the API that takes an id, with the ids of clinic 6.
import json,ssl,urllib.request,urllib.parse,subprocess
B="https://localhost:44344"; C=ssl._create_unverified_context()
def req(m,u,t=None,b=None):
    r=urllib.request.Request(B+u,data=None if b is None else json.dumps(b).encode(),method=m,headers={"Content-Type":"application/json",**({"Authorization":"Bearer "+t} if t else {})})
    try: x=urllib.request.urlopen(r,context=C,timeout=60); return x.status,x.read().decode()
    except urllib.error.HTTPError as e: return e.code,e.read().decode()
def sql(q): return [l for l in subprocess.run(["sqlcmd","-S","(localdb)\\MSSQLLocalDB","-d","NabdaLoad","-E","-h","-1","-W","-Q","SET NOCOUNT ON;"+q],capture_output=True,text=True).stdout.split() if l]
tok=json.loads(req("POST","/api/TokenAuth/PortalLogin",None,{"login":"01200000005","password":"Test-1234","rememberMe":False})[1])["result"]["accessToken"]
tables={"Appointments":"Appointment","TenantPatients":"Patient","Branches":"Branch","Services":"Service","ScheduleSessions":"ScheduleSession","AbpUsers":"Staff","PlatformPayments":"x","Subscriptions":"x"}
other={t:int(sql(f"SELECT TOP 1 Id FROM {t} WHERE TenantId=(SELECT TenantId FROM Doctors WHERE Slug='load-6') ORDER BY Id"  if t!="PlatformPayments" else "SELECT TOP 1 Id FROM PlatformPayments p WHERE DoctorId=(SELECT Id FROM Doctors WHERE Slug='load-6')")[0]) for t in tables}
snap="SELECT "+"+'|'+".join(f"CAST((SELECT CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM {t} WHERE TenantId=(SELECT TenantId FROM Doctors WHERE Slug='load-6')) AS varchar(20))" for t in tables if t!="PlatformPayments")
before=sql(snap); doc=json.loads(req("GET","/swagger/v1/swagger.json")[1]); S=doc["components"]["schemas"]; n=0; bad=[]
def fill(sch,v,d=0):
    if "$ref" in sch: sch=S[sch["$ref"].split("/")[-1]]
    if "allOf" in sch: return fill(sch["allOf"][0],v,d)
    if "enum" in sch: return sch["enum"][-1]
    t=sch.get("type")
    if t=="object" or "properties" in sch: return {k:(v if k=="id" or k.endswith("Id") else fill(p,v,d+1)) for k,p in sch.get("properties",{}).items()} if d<4 else {}
    f=sch.get("format")
    return {"integer":1,"number":1,"boolean":False,"array":[]}.get(t) if t!="string" else {"date-time":"2026-12-29T08:00:00Z","date":"2026-12-29","uuid":"11111111-1111-1111-1111-111111111111","time":"08:00:00"}.get(f,"test")
seen={}
for path,ops in doc["paths"].items():
    if "/services/app/" not in path or "DoctorRegistration" in path: continue
    for m,op in ops.items():
        ps=[p for p in op.get("parameters",[]) if p["name"].lower().endswith("id")]; body=op.get("requestBody",{}).get("content",{}).get("application/json",{}).get("schema")
        has=body and any(k=="id" or k.endswith("Id") for k in (S[body["$ref"].split("/")[-1]].get("properties",{}) if "$ref" in body else {}))
        if not ps and not has: continue
        for t,i in other.items():
            q={p["name"]:(i if p["name"].lower().endswith("id") else fill(p["schema"],i)) for p in op.get("parameters",[]) if p.get("required") or p["name"].lower().endswith("id")}
            st,tx=req(m.upper(),path+("?"+urllib.parse.urlencode(q) if q else ""),tok,fill(body,i) if body else None); n+=1; seen[st]=seen.get(st,0)+1
            if st<300: bad.append((m,path,t,tx[:170]))
print(n,"calls",seen); [print(*b) for b in bad]
if before!=sql(snap): raise SystemExit("ROWS OF CLINIC 6 CHANGED")
print("Clinic 6 is unchanged")
