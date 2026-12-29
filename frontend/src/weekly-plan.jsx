import React, { useEffect, useRef, useState } from 'react';
import { api } from './api';
import { calendarTone, courseTimeRange, shiftDate, shiftMonth, weeksOfMonth } from './calendar.mjs';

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

function weekLabel(week) {
 return dateLabel(week, { day: 'numeric', month: 'long' }) + ' – ' +
  dateLabel(shiftDate(week, 6), { day: 'numeric', month: 'long', year: 'numeric' });
}

function MonthOverview({ month, weeks, week, courses, data, error, onWeekChange, onPickWeek }) {
 function changeMonth(offset) {
  const next = shiftMonth(month, offset);
  onWeekChange(weeksOfMonth(next)[0], next);
 }

 const holidays = new Map(data?.holidays.map(holiday => [holiday.date, holiday]));
 const days = new Map(data?.days.map(day => [day.date, day]));
 const exams = new Set(data?.examDates);
 const lessonsByDay = weekdays.map((_, index) => courses
  .filter(course => course.dayOfWeek === (index + 1) % 7)
  .sort((a, b) => a.startMinute - b.startMinute));

 return <section className="card">
  <h2>Aylık çalışma takvimi</h2>
  {data&&<div className="planning-note"><strong>Danışmanınızın planlama notu</strong>
   <p>{data.planningNote?.text||'Danışmanınız henüz herhangi bir planlama notu bırakmamıştır.'}</p>
   {data.planningNote?.text&&data.planningNote.updatedAt&&<small>Son güncelleme: {new Date(data.planningNote.updatedAt).toLocaleString('tr-TR',{timeZone:'Europe/Istanbul'})}</small>}
  </div>}
  <p>Görüntülemek istediğiniz haftanın satırını seçin.</p>
  <div className="week-switcher">
   <button type="button" className="ghost" disabled={month <= '2020-01'} onClick={() => changeMonth(-1)}>← Önceki ay</button>
   <strong>{dateLabel(month + '-01', { month: 'long', year: 'numeric' })}</strong>
   <button type="button" className="ghost" disabled={month >= '2100-12'} onClick={() => changeMonth(1)}>Sonraki ay →</button>
  </div>
  {error && <p className="error" role="alert">{error}</p>}
  {!data && !error && <p role="status">Ay bilgileri yükleniyor…</p>}
  <div className="calendar-scroll month-scroll">
   <div className="month-header" aria-hidden="true">
    {weekdays.map(label => <b className="dayhead" key={label}>{label}</b>)}
   </div>
   {weeks.map(start => <button key={start} type="button" className="month-week" aria-label={weekLabel(start)}
    aria-pressed={start === week} aria-controls="selected-work-week" onClick={() => onPickWeek(start, month)}>
    {weekdays.map((label, index) => {
     const date = shiftDate(start, index);
     const inMonth = date.startsWith(month);
     const day = days.get(date);
     const holiday = holidays.get(date);
     const weekend = index >= 5;
     const tone = inMonth ? calendarTone({ weekend, holiday, selected: !!day, clash: day?.conflict }) : 'outside-month';
     return <span key={label} className={`day ${tone}`}>
      <strong>{Number(date.slice(-2))}</strong>
      {inMonth && !weekend && (!holiday || holiday.afternoonOnly) && lessonsByDay[index].length > 0 &&
       <span className="day-courses">{lessonsByDay[index].map(course =>
        <span className="day-course" key={course.id} title={course.name}>{courseTimeRange(course)}</span>)}</span>}
      {holiday && <span>{holiday.name}</span>}
      {day && <span>{shifts[day.kind].label} · {dayStates[day.decision]}</span>}
      {exams.has(date) && <span>Sınav günü</span>}
     </span>;
    })}
   </button>)}
  </div>
 </section>;
}

function WorkDaysTable({ title, days, emptyText, actions, renderDayActions }) {
 const sortedDays = [...days].sort((a, b) => a.date.localeCompare(b.date));

 return <section className="card">
  <div className="sectionhead">
   <h2>{title}</h2>
   {actions}
  </div>
  {sortedDays.length === 0 ? <p>{emptyText}</p> :
   <div className="tablewrap"><table>
    <thead><tr><th>Tarih</th><th>Çalışma saati</th><th>Karar</th>
     <th>{renderDayActions ? 'Açıklama / İşlem' : 'Açıklama'}</th></tr></thead>
    <tbody>{sortedDays.map(day => <tr key={day.date}>
     <td>{day.date}</td><td>{shifts[day.kind].label} · {shifts[day.kind].hours}</td>
     <td><span className={'badge ' + day.decision}>{dayStates[day.decision]}</span></td>
     <td>{day.conflict && <p className="muted">Ders çakışması</p>}
      {day.note && <p>{day.note}</p>}{day.reason && <p>{day.reason}</p>}
      {renderDayActions?.(day)}
     </td>
    </tr>)}</tbody>
   </table></div>}
 </section>;
}

export function WorkPlan({ id, month, weeks, week, onWeekChange, student, ...options }) {
 const [monthResult, setMonthResult] = useState(null);
 const [courses, setCourses] = useState([]);
 const [coursesError, setCoursesError] = useState('');
 const [revision, setRevision] = useState(0);
 const weekDetails = useRef(null);
 const [year, monthNumber] = month.split('-');
 const monthPath = `students/${id}/plan-months/${year}/${monthNumber}`;
 const visibleMonth = monthResult?.path === monthPath ? monthResult : null;

 useEffect(() => {
  let active = true;
  api(monthPath).then(data => {
   if (active) setMonthResult({ path: monthPath, data });
  }).catch(error => {
   if (active) setMonthResult(result => ({
    path: monthPath,
    data: result?.path === monthPath ? result.data : null,
    error: error.message
   }));
  });
  return () => { active = false; };
 }, [monthPath, revision]);

 useEffect(() => {
  let active = true;
  api(`students/${id}/courses`).then(result => {
   if (active) setCourses(result);
  }).catch(err => {
   if (active) setCoursesError(err.message);
  });
  return () => { active = false; };
 }, [id]);

 function pickWeek(start, selectedMonth) {
  onWeekChange(start, selectedMonth);
  weekDetails.current.focus();
 }

 return <>
  {coursesError && <p className="error" role="alert">{coursesError}</p>}
  <MonthOverview month={month} weeks={weeks} week={week} courses={courses}
   data={visibleMonth?.data} error={visibleMonth?.error} onWeekChange={onWeekChange} onPickWeek={pickWeek}/>
  <div ref={weekDetails} id="selected-work-week" tabIndex={-1} aria-label="Seçili hafta" role="region">
   <WeeklyPlan key={week} id={id} week={week} courses={courses} student={student}
    onChanged={() => setRevision(value => value + 1)} {...options}/>
  </div>
  {student && visibleMonth?.data && <WorkDaysTable title="Ayın çalışma günleri"
   days={visibleMonth.data.days} emptyText="Bu ay için çalışma günü bulunmuyor."/>}
 </>;
}

function WeeklyPlan({ id, week, courses, onChanged, run, student, review, busy }) {
 const [data, setData] = useState(null);
 const [days, setDays] = useState([]);
 const [exams, setExams] = useState([]);
 const [loadError, setLoadError] = useState('');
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
  let active = true;
  api(path).then(details => {
   if (active) {
    setData(details);
    setDays(details.days);
    setExams(details.examDates);
   }
  }).catch(err => {
   if (active) setLoadError(err.message);
  });
  return () => { active = false; };
 }, [path]);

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
   onChanged();
   await load();
  }, submit ? 'Hafta incelemeye gönderildi.' : 'Haftalık taslak kaydedildi.');
 }

 function reviewDay(day, decision) {
  const reason = decision === 'Rejected' ? window.prompt('Ret gerekçesini yazın.', day.reason || '') : null;
  if (decision === 'Rejected' && reason === null) return;
  run(async () => {
   await api(`plan-days/${day.id}/decision`, 'PUT', { decision, reason, version: data.versions[day.date.slice(0, 7)] });
   onChanged();
   await load();
  }, decision === 'Accepted' ? 'Çalışma günü kabul edildi.' : 'Çalışma günü reddedildi.');
 }

 function approveWeek() {
  run(async () => {
   await api(path + '/approve', 'PUT', { versions: data.versions });
   onChanged();
   await load();
  }, 'Bu haftanın bekleyen günleri onaylandı.');
 }

 function withdrawWeek() {
  if (!window.confirm('Düzenlemeye açık günler taslağa alınacak. Devam edilsin mi?')) return;
  run(async () => {
   await api(path + '/withdraw', 'POST', { versions: data.versions });
   onChanged();
   await load();
  }, 'Düzenlemeye açık günler taslağa alındı.');
 }

 return <>
  <section className="card">
   <h2>Seçili hafta</h2>
   <strong>{weekLabel(week)}</strong>
   {student && <p>Çalışmaya uygun haftalarda 1–3 gün seçin. Yarım gün bir tarih sayılır.</p>}
   <div className="calendar-legend" aria-label="Takvim renk açıklamaları">
    <span className="legend-green">Seçili gün</span><span className="legend-red">Tatil / hafta sonu</span>
    <span className="legend-yellow">Ders saati</span><span className="legend-gray">Çalışma seçilmemiş</span>
   </div>
   {loadError && <p className="error" role="alert">{loadError}</p>}
   {!data && !loadError && <p role="status">Hafta yükleniyor…</p>}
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
  {!student && data && <WorkDaysTable title="Haftanın çalışma günleri" days={days}
   emptyText="Bu hafta için çalışma günü bulunmuyor."
   actions={review && pending > 0 &&
    <button type="button" disabled={busy} onClick={approveWeek}>Bekleyen tüm günleri onayla ({pending})</button>}
   renderDayActions={review ? day => day.decision !== 'Draft' && <div className="actions">
    {day.decision !== 'Accepted' && <button type="button" className="ghost" disabled={busy} onClick={() => reviewDay(day, 'Accepted')}>Kabul et</button>}
    {day.decision !== 'Rejected' && <button type="button" className="ghost" disabled={busy} onClick={() => reviewDay(day, 'Rejected')}>Reddet</button>}
   </div> : null}/>}
 </>;
}
