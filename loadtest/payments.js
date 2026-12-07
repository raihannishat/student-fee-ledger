// Load test: many cashiers taking payments at the same time.
// Run:  k6 run loadtest/payments.js     (env: BASE_URL, VUS, DURATION, BRANCHES, STUDENTS)
// Then: psql ... -f loadtest/verify.sql  (receipt numbers gapless, no over-payment)
import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const BASE = __ENV.BASE_URL || 'http://localhost:8080';
const BRANCHES = Number(__ENV.BRANCHES || 2);
const STUDENTS = Number(__ENV.STUDENTS || 300);

const paid = new Counter('payments_created');
const rejected = new Counter('payments_rejected_due');

export const options = {
  scenarios: {
    cashiers: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 50),
      duration: __ENV.DURATION || '60s',
    },
  },
  thresholds: {
    // 422 (more than due) is an expected business answer, not a failure.
    http_req_failed: ['rate<0.01'],
    'http_req_duration{name:take_payment}': ['p(95)<500'],
  },
};

http.setResponseCallback(http.expectedStatuses(200, 201, 422));

const json = { headers: { 'Content-Type': 'application/json' } };

// UUID version 7 (time-ordered), same format the app uses for ids and idempotency keys.
function uuid7() {
  let ms = Date.now();
  const b = [];
  for (let i = 0; i < 16; i++) b.push(Math.floor(Math.random() * 256));
  for (let i = 5; i >= 0; i--) {
    b[i] = ms % 256;
    ms = Math.floor(ms / 256);
  }
  b[6] = (b[6] & 0x0f) | 0x70;
  b[8] = (b[8] & 0x3f) | 0x80;
  const h = b.map((x) => x.toString(16).padStart(2, '0')).join('');
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

function post(path, body, params = {}) {
  const res = http.post(`${BASE}${path}`, JSON.stringify(body), { ...json, ...params });
  if (res.status >= 300) throw new Error(`${path} -> ${res.status} ${res.body}`);
  return res.json();
}

export function setup() {
  const run = Date.now();
  const branches = [];
  for (let i = 0; i < BRANCHES; i++) branches.push(post('/branches', { name: `Load ${run}-${i}` }));

  const program = post('/programs', {
    name: `Load program ${run}`,
    courses: [
      { name: 'Frontend', fee: 8000 },
      { name: 'Backend', fee: 9000 },
      { name: 'Database', fee: 3000 },
    ],
  });

  const students = [];
  for (let i = 0; i < STUDENTS; i++) {
    const s = post('/students', {
      name: `Load Student ${i}`,
      mobile: `019${String(run % 10000).padStart(4, '0')}${String(i).padStart(4, '0')}`,
      branchId: branches[i % BRANCHES].id,
      programId: program.id,
      courseIds: program.courses.map((c) => c.id),
      discountPercent: (i % 4) * 5,
    });
    students.push(s.id);
  }
  return { branches: branches.map((b) => b.id), students };
}

export default function (data) {
  const studentId = data.students[Math.floor(Math.random() * data.students.length)];
  const branchId = data.branches[Math.floor(Math.random() * data.branches.length)];
  const amount = 500 * (1 + Math.floor(Math.random() * 8)); // 500..4000

  const res = http.post(
    `${BASE}/students/${studentId}/payments`,
    JSON.stringify({ branchId, amount }),
    {
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': uuid7() },
      tags: { name: 'take_payment' },
    },
  );

  check(res, { 'created or rejected for due': (r) => r.status === 201 || r.status === 422 });
  if (res.status === 201) paid.add(1);
  if (res.status === 422) rejected.add(1);
}
