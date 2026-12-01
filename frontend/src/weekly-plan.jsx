import React, { useEffect, useRef, useState } from 'react';
import { api } from './api';
import { calendarTone, courseTimeRange, mondayOf, shiftDate } from './calendar.mjs';

const weekdays = ['Pzt', 'Sal', 'Çar', 'Per', 'Cum', 'Cmt', 'Paz'];
const dayStates = { Draft: 'Taslak', Pending: 'Bekliyor', Accepted: 'Kabul edildi', Rejected: 'Reddedildi' };
const shifts = {
 Full: { label: 'Tam gün', hours: '08.00–17.00', slots: [[480, 720], [810, 1020]] },
 Morning: { label: 'Sabah', hours: '08.00–12.00', slots: [[480, 720]] },
 Afternoon: { label: 'Öğleden sonra', hours: '13.30–17.00', slots: [[810, 1020]] }
};

function dateLabel(date, options) {
 return new Intl.DateTimeFormat('tr-TR', { ...options, timeZone: 'UTC' }).format(new Date(date + 'T12:00:00Z'));
}

function overlaps(kind, courses) {
 return shifts[kind]?.slots.some(([start, end]) => courses.some(course => course.startMinute < end && course.endMinute > start)) ?? false;
}

function DayDialog({ day, date, exam, courses, afternoonHoliday, onSave, onClose }) {
 const dialog = useRef(null);
 const [kind, setKind] = useState(day?.kind || '');
 const [note, setNote] = useState(day?.note || '');
 const [isExam, setIsExam] = useState(exam);
 const conflict = !isExam && overlaps(kind, courses);

 useEffect(() => {
  const element = dialog.current;
  element.showModal();
  return () => { if (element.open) element.close(); };
 }, []);

 return <dialog ref={dialog} className="day-dialog" aria-labelledby="day-dialog-title"
  onCancel={event => { event.preventDefault(); onClose(); }}>
  <div className="sectionhead">
   <h3 id="day-dialog-title">{dateLabel(date, { day: 'numeric', month: 'long', year: 'numeric', weekday: 'long' })}</h3>
   <button type="button" className="ghost" aria-label="Pencereyi kapat" onClick={onClose}>Kapat</button>
  </div>
  <h4>Ders saatleri</h4>
  {courses.length ? <ul className="dialog-courses">
   {courses.map(course => <li key={course.id}><strong>{courseTimeRange(course)}</strong> {course.name}</li>)}
  </ul> : <p>Bu gün ders yok.</p>}
  <form onSubmit={event => {
   event.preventDefault();
   onSave({ kind: isExam ? '' : kind, note: note.trim(), exam: isExam });
  }}>
   <label className="check"><input type="checkbox" checked={isExam}
    onChange={event => setIsExam(event.target.checked)}/>Sınav nedeniyle plan dışında bırak</label>
   <label>Çalışma saati<select value={kind} disabled={isExam} onChange={event => setKind(event.target.value)}>
    <option value="">Çalışma yok</option>
    {Object.entries(shifts).map(([value, shift]) => <option key={value} value={value}
     disabled={afternoonHoliday && value !== 'Morning'}>{shift.label} · {shift.hours}</option>)}
   </select></label>
   {!isExam && kind && <label>{conflict ? 'Ders çakışması açıklaması (gönderimde zorunlu)' : 'İsteğe bağlı açıklama'}
    <textarea rows={2} maxLength={500} value={note} onChange={event => setNote(event.target.value)}/>
   </label>}
   <div className="actions dialog-actions">
    <button type="button" className="ghost" onClick={onClose}>İptal</button>
    <button type="submit">Seçimi uygula</button>
   </div>
  </form>
 </dialog>;
}

export function WeeklyPlan({ id, week, onWeekChange, run, student, review, busy }) {
 const [data, setData] = useState(null);
 const [days, setDays] = useState([]);
 const [exams, setExams] = useState([]);
 const [courses, setCourses] = useState([]);
 const [edit, setEdit] = useState(null);
 const path = `students/${id}/plan-weeks/${week}`;
 const dates = Array.from({ length: 7 }, (_, index) => shiftDate(week, index));
 const editable = new Set(data?.editableDates);
 const pending = days.filter(day => day.decision === 'Pending').length;

 async function load() {
  const details = await api(path);
  setData(details);
  setDays(details.days);
  setExams(details.examDates);
 }

 useEffect(() => {
  run(async () => {
   const [details, lessons] = await Promise.all([api(path), api(`students/${id}/courses`)]);
   setData(details);
   setDays(details.days);
   setExams(details.examDates);
   setCourses(lessons);
  });
 }, [path]);

 const sortedDays = [...days].sort((a, b) => a.date.localeCompare(b.date));
 const lessonsOn = date => courses.filter(course => course.dayOfWeek === (dates.indexOf(date) + 1) % 7)
  .sort((a, b) => a.startMinute - b.startMinute);
 const holidayOn = date => data?.holidays.find(holiday => holiday.date === date);

 function changeDate({ kind, note, exam }) {
  const previous = days.filter(day => day.date !== edit);
  if (kind) previous.push({ date: edit, kind, note, conflict: overlaps(kind, lessonsOn(edit)), decision: 'Draft' });
  setDays(previous);
  setExams([...exams.filter(date => date !== edit), ...(exam ? [edit] : [])]);
  setEdit(null);
 }

 function save(submit) {
  run(async () => {
   await api(path, 'PUT', {
    versions: data.versions, submit,
    days: days.filter(day => editable.has(day.date)).map(({ date, kind, note }) => ({ date, kind, note })),
    examDates: exams.filter(date => editable.has(date))
   });
   await load();
  }, submit ? 'Hafta incelemeye gönderildi.' : 'Haftalık taslak kaydedildi.');
 }

 function reviewDay(day, decision) {
  const reason = decision === 'Rejected' ? window.prompt('Ret gerekçesini yazın.', day.reason || '') : null;
  if (decision === 'Rejected' && reason === null) return;
  run(async () => {
   await api(`plan-days/${day.id}/decision`, 'PUT', { decision, reason, version: data.versions[day.date.slice(0, 7)] });
   await load();
  }, decision === 'Accepted' ? 'Çalışma günü kabul edildi.' : 'Çalışma günü reddedildi.');
 }

 function approveWeek() {
  run(async () => {
   await api(path + '/approve', 'PUT', { versions: data.versions });
   await load();
  }, 'Bu haftanın bekleyen günleri onaylandı.');
 }

 function withdrawWeek() {
  if (!window.confirm('Düzenlemeye açık günler taslağa alınacak. Devam edilsin mi?')) return;
  run(async () => {
   await api(path + '/withdraw', 'POST', { versions: data.versions });
   await load();
  }, 'Düzenlemeye açık günler taslağa alındı.');
 }

 return <>
  <section className="card">
   <div className="sectionhead">
    <div>
     <h2>Haftalık çalışma takvimi</h2>
     <p>Çalışmaya uygun haftalarda 1–3 gün seçin. Yarım gün bir tarih sayılır.</p>
    </div>
    <label>Haftaya git<input type="date" value={week} min="2019-12-30" max="2100-12-31"
     onChange={event => { if (event.target.validity.valid && event.target.value) onWeekChange(mondayOf(event.target.value)); }}/></label>
   </div>
   <nav className="week-switcher" aria-label="Hafta seçimi">
    <button type="button" className="ghost" disabled={week <= '2019-12-30'} onClick={() => onWeekChange(shiftDate(week, -7))}>← Önceki hafta</button>
    <strong>{dateLabel(week, { day: 'numeric', month: 'long' })} – {dateLabel(dates[6], { day: 'numeric', month: 'long', year: 'numeric' })}</strong>
    <button type="button" className="ghost" disabled={shiftDate(week, 7) > '2100-12-31'} onClick={() => onWeekChange(shiftDate(week, 7))}>Sonraki hafta →</button>
   </nav>
   <div className="calendar-legend" aria-label="Takvim renk açıklamaları">
    <span className="legend-green">Seçili gün</span><span className="legend-red">Tatil / hafta sonu</span>
    <span className="legend-yellow">Ders saati</span><span className="legend-gray">Çalışma seçilmemiş</span>
   </div>
   {!data && busy && <p role="status">Hafta yükleniyor…</p>}
   {data && <div className="calendar-scroll"><div className="calendar week-calendar">
    {weekdays.map(label => <b className="dayhead" key={label}>{label}</b>)}
    {dates.map((date, index) => {
     const holiday = holidayOn(date);
     const weekend = index >= 5;
     const closed = weekend || Boolean(holiday && !holiday.afternoonOnly);
     const day = days.find(item => item.date === date);
     const lessons = closed ? [] : lessonsOn(date);
     const summary = day ? shifts[day.kind].label : exams.includes(date) ? 'Sınav günü' : '';
     const status = day?.conflict ? 'Ders çakışması' : dayStates[day?.decision];
     const tone = calendarTone({ weekend, holiday, selected: !!day, clash: day?.conflict });
     const dateText = dateLabel(date, { day: 'numeric', month: 'short' });
     return <button key={date} type="button" className={`day ${tone}`} disabled={!editable.has(date) || busy}
      aria-label={[date, summary, status, ...lessons.map(courseTimeRange)].filter(Boolean).join(', ')}
      onClick={() => setEdit(date)}>
      <strong>{dateText}</strong>
      {lessons.length > 0 && <span className="day-courses">
       {lessons.map(course => <span key={course.id} className="day-course" title={course.name}>{courseTimeRange(course)}</span>)}
      </span>}
      {holiday && <span>{holiday.name}</span>}
      {weekend && !holiday && <span>Hafta sonu</span>}
      {summary && <span>{summary}</span>}
      {status && <small>{status}</small>}
     </button>;
    })}
   </div></div>}
   {student && data && editable.size === 0 && data.withdrawable.length === 0 &&
    <p className="muted">Bu hafta düzenlemeye kapalı.</p>}
   {student && data && <div className="actions">
    {editable.size > 0 && <>
     <button type="button" disabled={busy} className="ghost" onClick={() => save(false)}>Haftalık taslağı kaydet</button>
     <button type="button" disabled={busy} onClick={() => save(true)}>Haftayı incelemeye gönder</button>
    </>}
    {data.withdrawable.length > 0 && <button type="button" disabled={busy} className="ghost" onClick={withdrawWeek}>Haftayı geri çek</button>}
   </div>}
  </section>
  {edit && <DayDialog key={edit} day={days.find(day => day.date === edit)} date={edit} exam={exams.includes(edit)}
   courses={lessonsOn(edit)} afternoonHoliday={holidayOn(edit)?.afternoonOnly} onSave={changeDate} onClose={() => setEdit(null)}/>}
  {data && <section className="card">
   <div className="sectionhead">
    <h2>Haftanın çalışma günleri</h2>
    {review && pending > 0 && <button type="button" disabled={busy} onClick={approveWeek}>Bekleyen tüm günleri onayla ({pending})</button>}
   </div>
   {sortedDays.length === 0 ? <p>Bu hafta için çalışma günü bulunmuyor.</p> :
    <div className="tablewrap"><table>
     <thead><tr><th>Tarih</th><th>Çalışma saati</th><th>Karar</th><th>Açıklama / İşlem</th></tr></thead>
     <tbody>{sortedDays.map(day => <tr key={day.date}>
      <td>{day.date}</td><td>{shifts[day.kind].label} · {shifts[day.kind].hours}</td>
      <td><span className={'badge ' + day.decision}>{dayStates[day.decision]}</span></td>
      <td>{day.conflict && <p className="muted">Ders çakışması</p>}
       {day.note && <p>{day.note}</p>}{day.reason && <p>{day.reason}</p>}
       {review && day.decision !== 'Draft' && <div className="actions">
        {day.decision !== 'Accepted' && <button type="button" className="ghost" disabled={busy} onClick={() => reviewDay(day, 'Accepted')}>Kabul et</button>}
        {day.decision !== 'Rejected' && <button type="button" className="ghost" disabled={busy} onClick={() => reviewDay(day, 'Rejected')}>Reddet</button>}
       </div>}
      </td>
     </tr>)}</tbody>
    </table></div>}
  </section>}
 </>;
}
