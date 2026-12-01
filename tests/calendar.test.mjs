import assert from 'node:assert/strict';
import { test } from 'node:test';
import { calendarTone, courseTimeRange, mondayOf, shiftDate, shiftMonth, weeksOfMonth } from '../frontend/src/calendar.mjs';

const base = { weekend: false, holiday: null, selected: false, clash: false };
for (const [name, override, expected] of [
 ['Boş gün gri', {}, 'unset'],
 ['Ders günü seçimden önce gri', { hasCourse: true }, 'unset'],
 ['Seçili uygun gün yeşil', { selected: true }, 'chosen'],
 ['Çakışan seçimin uyarı kenarı var', { selected: true, clash: true }, 'conflict'],
 ['Hafta sonu kırmızı', { weekend: true }, 'closed'],
 ['Tam tatil seçimin önüne geçer', { holiday: { afternoonOnly: false }, selected: true }, 'closed'],
 ['Yarım tatilde seçim yoksa gri', { holiday: { afternoonOnly: true } }, 'unset'],
 ['Yarım tatilde seçilen sabah yeşil', { holiday: { afternoonOnly: true }, selected: true }, 'chosen'],
 ['Dersin diğer yarısındaki uygun seçim yeşil', { hasCourse: true, selected: true }, 'chosen']
]) {
 test(name, () => assert.equal(calendarTone({ ...base, ...override }), expected));
}

test('Ders saatleri sıfır dolgulu bir aralık olarak görüntülenir', () => {
 assert.equal(courseTimeRange({ startMinute: 545, endMinute: 620 }), '09:05–10:20');
});


test('Haftalık gezinme ay ve yıl sınırını geçer', () => {
 assert.equal(mondayOf('2026-12-06'), '2026-11-30');
 assert.equal(shiftDate('2026-12-28', 6), '2027-01-03');
});

test('Aylık takvim iki aya yayılan haftayı her iki ayda gösterir', () => {
 assert.deepEqual(weeksOfMonth('2026-11'), ['2026-10-26', '2026-11-02', '2026-11-09',
  '2026-11-16', '2026-11-23', '2026-11-30']);
 assert.equal(weeksOfMonth('2026-12')[0], '2026-11-30');
 assert.equal(weeksOfMonth('2027-02').length, 4);
 assert.equal(shiftMonth('2026-12', 1), '2027-01');
 assert.equal(shiftMonth('2027-01', -1), '2026-12');
});
