import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readRoute, routeHash } from '../frontend/src/navigation.mjs';

test('Plan adresi ay ve öğrenci seçimini geri yükler', () => {
 const hash = routeHash('plan', 7, '2026-11');
 assert.equal(hash, '#/plan?ogrenci=7&ay=2026-11');
 assert.deepEqual(readRoute({ hash }, { iskurDepth: 3 }), {
  page: 'plan', selected: 7, month: '2026-11', depth: 3
 });
});

test('Hatalı ay ve kimlik değerleri yok sayılır', () => {
 assert.deepEqual(readRoute({ hash: '#/plan?ogrenci=-4&ay=2026-13' }), {
  page: 'plan', selected: null, month: null, depth: 0
 });
});


test('Haftalık plan adresi Aralık tarihini Kasım pazartesisine bağlar', () => {
 const hash = routeHash('plan', 7, null, '2026-11-30');
 assert.equal(hash, '#/plan?ogrenci=7&hafta=2026-11-30');
 assert.equal(readRoute({ hash: '#/plan?hafta=2026-12-03' }, null).week, '2026-11-30');
 assert.equal(readRoute({ hash: '#/plan?hafta=2026-02-30' }, null).week, undefined);
});

test('Seçili öğrenci, ay ve ortak hafta yenilenen adresten okunur', () => {
 const hash = routeHash('plan', 7, '2026-12', '2026-11-30');
 assert.deepEqual(readRoute({ hash }), {
  page: 'plan', selected: 7, month: '2026-12', week: '2026-11-30', depth: 0
 });
});
