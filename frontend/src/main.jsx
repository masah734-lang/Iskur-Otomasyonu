import React, {useState,useEffect} from 'react';
import {createRoot} from 'react-dom/client';
import {api,getToken,setToken} from './api';
import './style.css';
import { Administration, Attendance, Leaves, NewParticipation, QrDisplay, Reports, Settings, Tasks, localToday } from './final';
import { formatCourseTime, mondayOf, weeksOfMonth } from './calendar.mjs';
import { WorkPlan } from './weekly-plan';
import { readRoute, routeHash } from './navigation.mjs';
const roleNames={Student:'Öğrenci',Advisor:'Danışman',DepartmentHead:'Bölüm Başkanı',DepartmentDeputyHead:'Bölüm Başkan Yardımcısı',FacultyManagement:'Fakülte Yönetimi'};
const weekdays=['Pazar','Pazartesi','Salı','Çarşamba','Perşembe','Cuma','Cumartesi'];
function Field({label,...props}){return <label>{label}<input {...props}/></label>}
const studentMenu = [
 ['profile', 'Profilim'], ['courses', 'Ders programım'], ['plan', 'Çalışma planım'],
 ['attendance', 'Yoklamam'], ['leaves', 'İzinlerim'], ['tasks', 'Görevlerim'], ['reports', 'Çalışma dökümüm'], ['password', 'Şifre değiştir']
];
const staffMenu = [
 ['students', 'Öğrenciler'], ['profile', 'Öğrenci profili'], ['plan', 'Çalışma planları'],
 ['attendance', 'Yoklama ve devamsızlık'], ['qr', 'Yoklama karekodu'], ['leaves', 'İzin talepleri'],
 ['tasks', 'Görevler'], ['reports', 'Raporlar']
];
const managementMenu = [
 ['new', 'Öğrenci ekle'], ['holidays', 'Tatil takvimi'], ['settings', 'Program ayarları'], ['administration', 'Kurum yönetimi']
];
function menuFor(roles) {
 if (roles.includes('Student')) return studentMenu;
 return roles.includes('FacultyManagement') ? [...staffMenu, ...managementMenu] : staffMenu;
}
function currentRoute() {
 return readRoute(window.location, window.history.state);
}
function defaultStudent(rows) {
 const today=localToday();
 return (rows.find(row=>row.active&&row.start<=today&&row.end>=today) || rows[0])?.id ?? null;
}
function App(){
 const [route,setRoute]=useState(currentRoute);
 const [restoring,setRestoring]=useState(()=>Boolean(getToken()));
 const [user,setUser]=useState(null),[message,setMessage]=useState(''),[error,setError]=useState(''),[busy,setBusy]=useState(false),[look,setLook]=useState({departments:[],periods:[],advisors:[],workUnits:[],qrUnits:[]}),[students,setStudents]=useState([]),[scopeStudents,setScopeStudents]=useState([]);
 const [filters,setFilters]=useState({search:'',departmentId:'',workUnitId:'',active:'',advisorId:'',year:'',month:''});
 const activeRole=user?.activeRole;
 const student=activeRole==='Student',management=activeRole==='FacultyManagement',head=['DepartmentHead','DepartmentDeputyHead'].includes(activeRole),advisor=activeRole==='Advisor',review=management||advisor;
 const menu=user?menuFor([activeRole]):[];
 const page=menu.some(([id])=>id===route.page)?route.page:menu[0]?.[0];
 const selected=scopeStudents.some(row=>row.id===route.selected)?route.selected:student?defaultStudent(scopeStudents):null;
 const needsStudent=['profile','courses','plan','attendance','leaves','tasks'].includes(page);
 const today=localToday();
 const weekMonth=route.week && (route.week < '2020-01-01' ? '2020-01' : route.week.slice(0,7));
 const planMonth=route.month || weekMonth || today.slice(0,7);
 const monthWeeks=weeksOfMonth(planMonth);
 const requestedWeek=route.week || mondayOf(route.month ? planMonth+'-01' : today);
 const planWeek=monthWeeks.includes(requestedWeek) ? requestedWeek : monthWeeks[0];

 async function run(fn,success){setError('');setMessage('');setBusy(true);try{await fn();if(success)setMessage(success);}catch(e){setError(e.message);}finally{setBusy(false);}}
 function writeRoute(nextPage, nextStudent, month, reset=false, week=route.week) {
  const hash=routeHash(nextPage,nextStudent,month,week);
  const history=window.history;
  if(!reset&&hash===window.location.hash)return;
  const url=window.location.pathname+window.location.search+hash;
  if(reset)history.replaceState({iskurDepth:0},'',url);
  else history.pushState({iskurDepth:currentRoute().depth+1},'',url);
  setRoute(currentRoute());
 }
 function navigate(nextPage, nextStudent=selected, week=route.week, month=route.month) {
  setError('');
  setMessage('');
  writeRoute(nextPage,nextStudent,month,false,week);
 }
 function clearSession() {
  setUser(null);
  setStudents([]);
  setScopeStudents([]);
  setToken(null);
 }
 useEffect(()=>{
  const historyChanged=()=>{setRoute(currentRoute());setError('');setMessage('');};
  window.addEventListener('session-expired',clearSession);
  window.addEventListener('popstate',historyChanged);
  window.addEventListener('hashchange',historyChanged);
  return ()=>{
   window.removeEventListener('session-expired',clearSession);
   window.removeEventListener('popstate',historyChanged);
   window.removeEventListener('hashchange',historyChanged);
  };
 },[]);
 async function loadStudents(f=filters){
  const q=new URLSearchParams(Object.entries(f).filter(([,v])=>v!==''));
  const rows=await api('students?'+q);
  setStudents(rows);
  if(!q.size)setScopeStudents(rows);
  return rows;
 }
 async function loadAccount(){
  const me=await api('me');
  if(me.mustChangePassword){setStudents([]);setScopeStudents([]);return {me,rows:[]};}
  const [lookups,rows]=await Promise.all([api('lookups'),api('students?')]);
  setLook(lookups);
  setStudents(rows);
  setScopeStudents(rows);
  return {me,rows};
 }
 async function restoreSession(){
  setRestoring(true);
  try {
   await run(async()=>{
    const {me}=await loadAccount();
    if(getToken())setUser(me);
   });
  } finally {
   setRestoring(false);
  }
 }
 useEffect(()=>{
  if(getToken())restoreSession();
 },[]);
 async function login(e){
  e.preventDefault();
  const form=new FormData(e.target);
  await run(async()=>{
   const auth=await api('auth/login','POST',{email:form.get('email'),password:form.get('password')});
   setToken(auth.accessToken);
   const {me,rows}=await loadAccount();
   const target=currentRoute();
   const screens=menuFor([me.activeRole]);
   const nextPage=screens.some(([id])=>id===target.page)?target.page:screens[0][0];
   const nextStudent=rows.some(row=>row.id===target.selected)?target.selected:me.activeRole==='Student'?defaultStudent(rows):null;
   writeRoute(nextPage,nextStudent,target.month,true,target.week);
   setUser(me);
  });
 }

 async function switchRole(role){
  if(role===activeRole)return;
  await run(async()=>{
   const result=await api('auth/switch-role','POST',{role});
   setToken(result.accessToken);setStudents([]);setScopeStudents([]);setUser(null);
   setFilters({search:'',departmentId:'',workUnitId:'',active:'',advisorId:'',year:'',month:''});
   const {me,rows}=await loadAccount();
   writeRoute(menuFor([me.activeRole])[0][0],me.activeRole==='Student'?defaultStudent(rows):null,null,true,null);
   setUser(me);
  });
 }
 async function passwordChanged(result){
  setToken(result.accessToken);
  const {me,rows}=await loadAccount();
  writeRoute(menuFor([me.activeRole])[0][0],me.activeRole==='Student'?defaultStudent(rows):null,null,true,null);
  setUser(me);
 }
 if(restoring||(!user&&getToken()))return <main className="loginform">
  <h1>Oturum</h1>
  {restoring?<p role="status">Oturum yükleniyor…</p>:<>
   <p className="error" role="alert">{error}</p>
   <button type="button" onClick={restoreSession}>Tekrar dene</button>
  </>}
 </main>;
 if(!user)return <main className="login"><section className="intro"><div className="brand">İŞKUR <span>ÖĞRENCİ TAKİBİ</span></div><h1>Çalışma hayatına<br/>düzenli bir başlangıç.</h1><p>Öğrenci bilgileri, aylık çalışma planları ve danışman değerlendirmeleri tek yerde.</p><div className="introfoot">TEKNOLOJİ FAKÜLTESİ</div></section><section className="loginform"><div className="eyebrow">ÖĞRENCİ ÇALIŞMA TAKİP SİSTEMİ</div><h2>Hoş geldiniz</h2><p>Size tanımlanan hesapla giriş yapın.</p><form onSubmit={login}><Field label="E-posta" name="email" type="email" placeholder="ogrenci1@demo.local" required/><Field label="Parola" name="password" type="password" autoComplete="current-password" required/>{error&&<div role="alert" className="error">{error}</div>}<button disabled={busy}>{busy?'Giriş yapılıyor…':'Giriş yap →'}</button></form><small>Örnek hesaplar ve kurulum bilgileri README dosyasındadır.</small></section></main>;
 if(user.mustChangePassword)return <main className="loginform"><h1>İlk giriş</h1><p>Geçici parolanızı değiştirmeden sisteme erişemezsiniz.</p>
  {error&&<div role="alert" className="error">{error}</div>}
  <PasswordForm run={run} busy={busy} onChanged={passwordChanged}/>
  <button className="ghost" onClick={()=>{clearSession();setError('')}}>Çıkış</button>
 </main>;
 return <div className="layout"><aside><div className="brand">İŞKUR <span>ÖĞRENCİ TAKİBİ</span></div><div className="portal">{roleNames[activeRole]} PORTALI</div><nav>{menu.map(([id,label])=><button className={page===id?'active':''} key={id} aria-current={page===id?'page':undefined} onClick={()=>navigate(id)}>{label}</button>)}</nav><div className="asidefoot">Teknoloji Fakültesi<br/>2026–2027 Akademik Yılı</div></aside><div className="workspace"><header><div>{route.depth>0&&<button type="button" className="ghost back-button" onClick={()=>window.history.back()}>← Geri dön</button>}<span>İŞKUR / ÖĞRENCİ ÇALIŞMA TAKİBİ</span></div><div>{user.fullName}{user.roles.length>1&&<label className="role-switch">Aktif rol<select aria-label="Aktif rol" value={activeRole} disabled={busy} onChange={e=>switchRole(e.target.value)}>{user.roles.map(role=><option key={role} value={role}>{roleNames[role]||role}</option>)}</select></label>}<button className="ghost" onClick={()=>{clearSession();setError('');setMessage('');writeRoute(null,null,null,true)}}>Çıkış</button></div></header><main key={activeRole}><div className="eyebrow">{roleNames[activeRole]}</div><h1>{menu.find(x=>x[0]===page)?.[1]}</h1>{error&&<div role="alert" className="error">{error}</div>}{message&&<div role="status" className="success">{message}</div>}
 {((!student&&(needsStudent||page==='reports'))||(student&&scopeStudents.length>1))&&<label className="selector">{page==='reports'&&!student?'Öğrenci filtresi':'Seçili öğrenci'}<select value={selected||''} onChange={e=>navigate(page,Number(e.target.value)||null)}><option value="">{page==='reports'&&!student?'Tüm öğrenciler':'Öğrenci seçin'}</option>{scopeStudents.map(s=><option value={s.id} key={s.id}>{s.fullName} · {s.studentNumber} · {s.start?.slice(0,4)} ({s.active?'aktif':'pasif'})</option>)}</select></label>}
 {page==='students'&&<><div className="stats"><article><span>Görüntülenen öğrenci</span><strong>{students.length}</strong></article><article><span>Erişim kapsamı</span><strong className="small">{management?'Fakültem':head?'Çalışma bölümüm':'Danışmanı olduğum öğrenciler'}</strong></article><article><span>Dönem</span><strong className="small">2026–2027</strong></article></div><section className="card"><h2>Öğrenci listesi</h2><form className="filters" onSubmit={e=>{e.preventDefault();run(()=>loadStudents())}}><Field label="Ad veya öğrenci numarası" value={filters.search} onChange={e=>setFilters({...filters,search:e.target.value})}/><label>Eğitim bölümü<select value={filters.departmentId} onChange={e=>setFilters({...filters,departmentId:e.target.value})}><option value="">Tümü</option>{look.departments.map(x=><option key={x.id} value={x.id}>{x.name}</option>)}</select></label><label>Çalışma birimi<select value={filters.workUnitId} onChange={e=>setFilters({...filters,workUnitId:e.target.value})}><option value="">Tümü</option>{look.workUnits.map(x=><option key={x.id} value={x.id}>{x.name}</option>)}</select></label><label>Program durumu<select value={filters.active} onChange={e=>setFilters({...filters,active:e.target.value})}><option value="">Tümü</option><option value="true">Aktif</option><option value="false">Pasif</option></select></label><label>Danışman<select value={filters.advisorId} onChange={e=>setFilters({...filters,advisorId:e.target.value})}><option value="">Tümü</option>{look.advisors.map(x=><option key={x.id} value={x.id}>{x.fullName}</option>)}</select></label><Field label="Plan yılı" type="number" min="2020" max="2100" value={filters.year} onChange={e=>setFilters({...filters,year:e.target.value})}/><Field label="Plan ayı" type="number" min="1" max="12" value={filters.month} onChange={e=>setFilters({...filters,month:e.target.value})}/><button disabled={busy||(!filters.year&&!!filters.month)}>Filtrele</button><button type="button" className="ghost" onClick={()=>{setFilters({search:'',departmentId:'',workUnitId:'',active:'',advisorId:'',year:'',month:''});run(()=>loadStudents({}))}}>Temizle</button></form><div className="tablewrap"><table><thead><tr><th>Öğrenci</th><th>Eğitim bölümü</th><th>Çalışma birimi</th><th>Danışman</th><th>Durum</th><th>İşlem</th></tr></thead><tbody>{students.map(s=><tr key={s.id}><td><b>{s.fullName}</b><small>{s.studentNumber}</small></td><td>{s.department}</td><td>{s.assignment?.unit||'Atanmadı'}</td><td>{s.assignment?.advisor||'Atanmadı'}</td><td><span className="badge">{s.active?'Aktif':'Pasif'}</span></td><td><button className="ghost" onClick={()=>navigate('profile',s.id)}>İncele →</button></td></tr>)}</tbody></table>{students.length===0&&<p>Filtrelerinize uyan öğrenci bulunamadı.</p>}</div></section></>}
 {page==='profile'&&selected&&<Profile key={selected} id={selected} run={run} look={look} management={management} student={student} head={head} busy={busy}/>}
 {page==='profile'&&selected&&management&&<NewParticipation key={'participation-'+selected} id={selected} look={look} run={run} busy={busy} onCreated={async id=>{await loadStudents({});navigate('profile',id)}}/>}
 {page==='courses'&&selected&&<Courses key={selected} id={selected} run={run} busy={busy}/>}
 {page==='plan'&&advisor&&<PlanningInstructionEditor run={run} busy={busy}/>}
 {page==='plan'&&selected&&<WorkPlan key={selected} id={selected} month={planMonth} weeks={monthWeeks} week={planWeek} onWeekChange={(week,month)=>navigate('plan',selected,week,month)} run={run} student={student} review={review} busy={busy}/>}
 {page==='new'&&management&&<NewStudent look={look} run={run} busy={busy} onCreated={async id=>{await loadStudents({});navigate('profile',id)}}/>}
 {page==='holidays'&&management&&<Holidays run={run} busy={busy}/>}
 {page==='attendance'&&selected&&<Attendance key={selected} id={selected} student={student} management={management} advisor={advisor} head={head} run={run} busy={busy}/>}
 {page==='leaves'&&selected&&<Leaves key={selected} id={selected} student={student} management={management} run={run} busy={busy}/>}
 {page==='tasks'&&selected&&<Tasks key={selected} id={selected} advisor={advisor} run={run} busy={busy}/>}
 {page==='qr'&&!student&&<QrDisplay units={look.qrUnits??look.workUnits}/>}
 {page==='reports'&&<Reports id={selected} student={student} management={management} canExport={management||head||advisor} look={look} run={run} busy={busy}/>}
 {page==='password'&&student&&<section className="card"><PasswordForm run={run} busy={busy} onChanged={passwordChanged}/></section>}
 {page==='settings'&&management&&<Settings run={run} busy={busy}/>}
 {page==='administration'&&management&&<Administration run={run} busy={busy} refreshLookups={async()=>setLook(await api('lookups'))}/>}
 {!selected&&needsStudent&&<p>Devam etmek için listeden bir öğrenci seçin.</p>}
 </main><footer>İŞKUR Öğrenci Çalışma Takip Sistemi</footer></div></div>;
}
function Profile({id,run,look,management,student,head,busy}){
 const [p,setP]=useState(null);const [reset,setReset]=useState(null);const load=async()=>setP(await api('students/'+id));useEffect(()=>{run(load)},[id]);if(!p)return <p>Profil yükleniyor…</p>;
 const edit=(name,value)=>setP({...p,[name]:value});
 return <><section className="card"><h2>{p.fullName}</h2><p>{p.studentNumber} · {p.department}</p><form onSubmit={e=>{e.preventDefault();run(async()=>{await api('students/'+id,'PUT',p);await load()},'Profil kaydedildi.')}}><div className="grid2">{[['fullName','Ad soyad'],['email','E-posta'],['phone','Telefon'],['nationalId','T.C. kimlik numarası'],['iban','IBAN']].filter(([k])=>management||student||!['nationalId','iban'].includes(k)).map(([k,label])=><Field key={k} label={label} value={p[k]||''} required type={k==='email'?'email':'text'} maxLength={k==='nationalId'?11:k==='iban'?26:100} disabled={!(management||student)||student&&['email','nationalId'].includes(k)} onChange={e=>edit(k,k==='iban'?e.target.value.toUpperCase().replaceAll(' ',''):e.target.value)}/>)}</div><p>Kayıt yılı: {p.registrationYear} · Program: {p.start} – {p.end}</p>{(management||student)&&<button disabled={busy}>Profili kaydet</button>}</form></section><section className="card"><h2>Çalışma birimi ve danışman</h2><p>{p.assignment?.unit||'Atanmadı'} · {p.assignment?.advisor||'Danışman atanmadı'}</p>{(management||head)&&<form onSubmit={e=>{e.preventDefault();const f=new FormData(e.target);run(async()=>{await api(`students/${id}/assignment`,'PUT',{workUnitId:Number(f.get('unit')),advisorId:f.get('advisor')||null});await load()},'Atama kaydedildi; önceki atama geçmişte korundu.')}}><div className="grid2"><label>Çalışma birimi<select name="unit" defaultValue={p.assignment?.workUnitId} disabled={!management}>{look.workUnits.map(x=><option value={x.id} key={x.id}>{x.name}</option>)}</select>{!management&&<input type="hidden" name="unit" value={p.assignment?.workUnitId||''}/>}</label><label>Danışman<select name="advisor" defaultValue={p.assignment?.advisorId||''}><option value="">Atanmadı</option>{look.advisors.map(x=><option key={x.id} value={x.id}>{x.fullName}</option>)}</select></label></div><button disabled={busy}>Atamayı güncelle</button></form>}</section>{management&&<section className="card"><h2>Öğrenci parolası</h2>
  {reset?<TemporaryCredential result={reset} onDone={()=>setReset(null)}/>:<><p>Mevcut oturumları geçersiz kılar ve 24 saat geçerli tek kullanımlık parola üretir.</p><button type="button" className="ghost" disabled={busy} onClick={()=>{if(window.confirm('Öğrencinin parolasını sıfırlamak istiyor musunuz?'))run(async()=>setReset(await api(`students/${id}/reset-password`,'POST')));}}>Geçici parola oluştur</button></>}
 </section>}</>;
}
function Courses({id,run,busy}){
 const [rows,setRows]=useState([]);useEffect(()=>{run(async()=>setRows(await api(`students/${id}/courses`)))},[id]);
 function change(i,k,v){setRows(rows.map((r,n)=>n===i?{...r,[k]:v}:r))}
 const min=s=>Number(s.slice(0,2))*60+Number(s.slice(3));
 return <section className="card"><h2>Haftalık ders programı</h2><p>Dersleri elle girin. Çalışma planındaki çakışmalar saat aralıklarına göre hesaplanır. Gönderilmiş plan varsa değişiklikten önce geri çekin.</p><form onSubmit={e=>{e.preventDefault();run(()=>api(`students/${id}/courses`,'PUT',rows),'Ders programı kaydedildi.')}}>{rows.map((r,i)=><div className="course" key={i}><Field label="Ders adı" value={r.name} required onChange={e=>change(i,'name',e.target.value)}/><label>Gün<select value={r.dayOfWeek} onChange={e=>change(i,'dayOfWeek',Number(e.target.value))}>{[1,2,3,4,5].map(d=><option key={d} value={d}>{weekdays[d]}</option>)}</select></label><Field label="Başlangıç" type="time" value={formatCourseTime(r.startMinute)} required onChange={e=>change(i,'startMinute',min(e.target.value))}/><Field label="Bitiş" type="time" value={formatCourseTime(r.endMinute)} required onChange={e=>change(i,'endMinute',min(e.target.value))}/><button className="ghost" type="button" onClick={()=>setRows(rows.filter((_,n)=>n!==i))}>Sil</button></div>)}<div className="actions"><button type="button" className="ghost" onClick={()=>setRows([...rows,{id:0,name:'',dayOfWeek:1,startMinute:540,endMinute:600}])}>+ Ders ekle</button><button disabled={busy}>Dersleri kaydet</button></div></form></section>;
}
function TemporaryCredential({result,onDone}){
 return <div className="temporary-credential"><h3>Tek kullanımlık geçici parola</h3>
  <p>Bu parola yalnızca şimdi gösterilir. Öğrencinin kendisine güvenli şekilde iletin; sistemde tekrar görüntülenemez.</p>
  <code>{result.temporaryPassword}</code>
  <p>Son geçerlilik: {new Date(result.expiresAt).toLocaleString('tr-TR',{timeZone:'Europe/Istanbul'})}</p>
  <button type="button" onClick={onDone}>Tamam, parolayı aldım</button>
 </div>;
}
function NewStudent({look,run,onCreated,busy}){
 const [created,setCreated]=useState(null);
 if(created)return <section className="card"><h2>Öğrenci oluşturuldu</h2><TemporaryCredential result={created} onDone={()=>{const id=created.id;setCreated(null);run(()=>onCreated(id))}}/></section>;
 return <section className="card"><h2>Programa kabul edilen öğrenciyi kaydet</h2><p>Kayıttan sonra birim ve danışman atayın. İlk parola sistem tarafından üretilecektir.</p><form onSubmit={e=>{e.preventDefault();const f=Object.fromEntries(new FormData(e.target));run(async()=>{const r=await api('students','POST',{profile:{fullName:f.fullName,email:f.email,phone:f.phone,nationalId:f.nationalId,iban:f.iban.toUpperCase().replaceAll(' ','')},studentNumber:f.studentNumber,departmentId:Number(f.departmentId),registrationYear:Number(f.registrationYear),programPeriodId:Number(f.programPeriodId)});setCreated(r)},'Öğrenci oluşturuldu.')}}><div className="grid2">{[['fullName','Ad soyad','text'],['email','E-posta','email'],['phone','Telefon','tel'],['studentNumber','Öğrenci numarası','text'],['nationalId','T.C. kimlik numarası','text'],['iban','IBAN','text'],['registrationYear','Kayıt yılı','number']].map(([name,label,type])=><Field key={name} name={name} label={label} type={type} required defaultValue={name==='registrationYear'?2026:undefined}/>)}<label>Eğitim bölümü<select name="departmentId" required>{look.departments.map(x=><option key={x.id} value={x.id}>{x.name}</option>)}</select></label><label>Program dönemi<select name="programPeriodId" required>{look.periods.map(x=><option key={x.id} value={x.id}>{x.name}</option>)}</select></label></div><button disabled={busy}>Öğrenciyi oluştur</button></form></section>
}
function PasswordForm({run,busy,onChanged}){
 return <form onSubmit={e=>{e.preventDefault();const f=new FormData(e.currentTarget);run(async()=>{if(f.get('newPassword')!==f.get('repeat'))throw new Error('Yeni parolalar eşleşmiyor.');const result=await api('auth/change-password','POST',{currentPassword:f.get('currentPassword'),newPassword:f.get('newPassword')});await onChanged(result)},'Parolanız değiştirildi.')}}>
 <Field label="Mevcut / geçici parola" name="currentPassword" type="password" autoComplete="current-password" required/>
 <Field label="Yeni parola" name="newPassword" type="password" autoComplete="new-password" required minLength={10} maxLength={128}/>
 <Field label="Yeni parolayı tekrar girin" name="repeat" type="password" autoComplete="new-password" required minLength={10} maxLength={128}/>
 <p>En az 10 karakter, büyük ve küçük harf, sayı ve özel karakter kullanın.</p>
 <button disabled={busy}>Parolayı değiştir</button></form>;
}
function PlanningInstructionEditor({run,busy}){
 const [note,setNote]=useState(null);
 useEffect(()=>{let active=true;api('advisor/planning-note').then(result=>{if(active)setNote(result.text||'')}).catch(e=>{if(active)run(async()=>{throw e})});return()=>{active=false}},[]);
 return <section className="card"><h2>Öğrencileriniz için planlama notu</h2><p>Not, size atanmış tüm öğrencilerin çalışma takviminde görünür. Boş kaydederek kaldırabilirsiniz.</p>
  {note!==null&&<form onSubmit={e=>{e.preventDefault();run(async()=>{const saved=await api('advisor/planning-note','PUT',{text:note});setNote(saved.text||'')},'Planlama notu kaydedildi.')}}><label>Planlama talimatı<textarea value={note} maxLength={1000} rows={3} onChange={e=>setNote(e.target.value)} placeholder="Örn. Çalışma planınızı ayın başında hazırlayın."/></label><button disabled={busy}>Notu kaydet</button></form>}
 </section>;
}
function Holidays({run,busy}){const [year,setYear]=useState(2026),[rows,setRows]=useState([]);async function load(){setRows(await api('holidays?year='+year))}useEffect(()=>{run(load)},[year]);return <section className="card"><h2>Resmî tatil tanımları</h2><p>Başlangıç verilerinde sabit ulusal tarihler vardır. Dinî bayramlar ve kurumun ek tatillerini plan gönderiminden önce buraya ekleyin. Yarım tatillerde yalnız sabah seçilebilir.</p><Field label="Yıl" type="number" min={2020} max={2100} value={year} onChange={e=>setYear(Number(e.target.value))}/><form className="filters" onSubmit={e=>{e.preventDefault();const f=new FormData(e.target);run(async()=>{await api('holidays','PUT',{date:f.get('date'),name:f.get('name'),afternoonOnly:f.get('half')==='on'});await load()},'Tatil kaydedildi.')}}><Field label="Tarih" name="date" type="date" required/><Field label="Tatil adı" name="name" required/><label className="check"><input type="checkbox" name="half"/>Yalnız öğleden sonra tatil</label><button disabled={busy}>Ekle / güncelle</button></form><ul>{rows.map(x=><li key={x.date}>{x.date} · {x.name} {x.afternoonOnly?'(öğleden sonra)':''}</li>)}</ul></section>}
createRoot(document.getElementById('root')).render(<App/>);
