export function calendarTone({ weekend, holiday, selected, clash }) {
 if (weekend || (holiday && !holiday.afternoonOnly)) return 'closed';
 if (selected && clash) return 'conflict';
 return selected ? 'chosen' : 'unset';
}

export function formatCourseTime(minutes) {
 return String(Math.floor(minutes / 60)).padStart(2, '0') + ':' + String(minutes % 60).padStart(2, '0');
}

export function courseTimeRange(course) {
 return formatCourseTime(course.startMinute) + '–' + formatCourseTime(course.endMinute);
}

export function shiftDate(date, days) {
 const value = new Date(date + 'T12:00:00Z');
 value.setUTCDate(value.getUTCDate() + days);
 return value.toISOString().slice(0, 10);
}

export function mondayOf(date) {
 const weekday = new Date(date + 'T12:00:00Z').getUTCDay();
 return shiftDate(date, -((weekday + 6) % 7));
}
