import http from 'k6/http';
import { check } from 'k6';

export const origin = __ENV.WORKSHIFT_ORIGIN || 'http://127.0.0.1:55488';
export const ADMIN = 'admin-fixture';
export const MANAGER_A = 'manager-a-fixture';
export const MANAGER_B = 'manager-b-fixture';
export const STAFF_A = 'staff-a-fixture';
export const STAFF_B = 'staff-b-fixture';
export const ACCOUNTANT_A = 'accountant-fixture';
export const ACCOUNTANT_B = 'accountant-b-fixture';
export const PAYROLL_STAFF_A = 'payroll-staff-fixture';
export const PAYROLL_STAFF_B = 'payroll-staff-b-fixture';

export const goodStatuses = http.expectedStatuses(200, 201, 204, 400, 401, 403, 404, 409, 422);

export function params(actor = ADMIN, headers = {}) {
  const h = { 'Content-Type': 'application/json', ...headers };
  if (actor) h['Authorization'] = 'Bearer ' + actor;
  return { headers: h, responseCallback: goodStatuses, timeout: '20s' };
}

export function decode(r) {
  let data;
  try { data = r.json(); } catch (_) { data = typeof r.body === 'string' ? r.body.slice(0, 500) : ''; }
  return { status: r.status, data, contentType: r.headers['Content-Type'] || '' };
}

export function call(method, path, body = null, actor = ADMIN, headers = {}) {
  return decode(http.request(method, origin + path, body === null ? null : JSON.stringify(body), params(actor, headers)));
}

export function record(id, passed, actual) {
  check(passed, { [id]: x => x });
  console.log('CASE_RESULT ' + JSON.stringify({ id, passed: Boolean(passed), actual }));
}

export function statuses(arr) {
  return arr.map(x => x.status).join(', ');
}
