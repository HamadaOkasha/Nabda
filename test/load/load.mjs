// Load test for the targets of spec 3.6. Usage: node load.mjs [users] [seconds]. Only against the local API with the database NabdaLoad.
import https from 'node:https'; import { randomUUID } from 'node:crypto';
const BASE = new URL('https://localhost:44344'), USERS = +(process.argv[2] ?? 1000), SECONDS = +(process.argv[3] ?? 60), THINK = 5000, CLINICS = 499;
const agent = new https.Agent({ keepAlive: true, maxSockets: 2000, rejectUnauthorized: false }), stats = {}, errors = {}; let measuring = false;
const pick = n => Math.floor(Math.random() * n), sleep = ms => new Promise(r => setTimeout(r, ms)), pad = n => String(n).padStart(8, '0');
function call(kind, path, { token, body, method = body ? 'POST' : 'GET' } = {}) {
  return new Promise(resolve => {
    const data = body && JSON.stringify(body), t = performance.now();
    const done = (status, text) => {
      if (measuring) { const s = (stats[kind] ??= { ms: [], bad: 0 }); s.ms.push(performance.now() - t); if (status !== 200) { s.bad++; const e = `${kind} ${status} ${status === 0 ? text : (text.match(/"message":"([^"]*)/)?.[1] ?? '')}`; errors[e] = (errors[e] ?? 0) + 1; } }
      let json; try { json = JSON.parse(text); } catch { /* a page */ } resolve({ status, text, result: json?.result ?? json });
    };
    const r = https.request({ agent, host: BASE.hostname, port: BASE.port, path, method, timeout: 60000, headers: { 'Accept-Language': 'ar', ...(data && { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(data) }), ...(token && { Authorization: 'Bearer ' + token }) } },
      m => { const c = []; m.on('data', x => c.push(x)); m.on('end', () => done(m.statusCode, Buffer.concat(c).toString())); });
    r.on('timeout', () => r.destroy(new Error('timeout'))); r.on('error', e => done(0, e.code ?? e.message)); r.end(data);
  });
}
const api = '/api/services/app/', day = n => new Date(Date.now() + n * 864e5).toISOString().slice(0, 10);
async function visitor() {
  const x = pick(100), slug = 'load-' + (1 + pick(CLINICS));
  if (x < 20) return call('page home', '/ar');
  if (x < 50) return call('page search', `/ar/doctors?specialty=${1 + pick(20)}`);
  if (x < 75) return call('page doctor', '/ar/doctor/' + slug);
  return call('page times', '/ar/book/times/' + slug);
}
async function staff(u) {
  const x = pick(100), w = 30 * pick(10), t = { token: u.token };
  call('read bell', api + 'Notice/GetUnreadCount', t); // On every page of the portal
  if (x < 25) return call('read queue', api + 'Queue/Get', t);
  if (x < 50) {
    const id = (await call('read appointments', api + `Appointment/GetAll?from=${day(-w - 7)}&to=${day(-w)}&maxResultCount=20`, t)).result?.items?.[0]?.id;
    if (id && x < 40) { await call('read visit', api + 'MedicalVisit/GetForAppointment?id=' + id, t); await call('read follow-ups', api + 'FollowUp/GetForAppointment?id=' + id, t); }
    return;
  }
  if (x < 60) return call('read dashboard', api + 'Dashboard/GetClinic', t);
  if (x < 67) return call('read patients', api + 'Patient/GetAll?maxResultCount=20&keyword=' + encodeURIComponent('مريض ' + pick(200)), t);
  if (x < 72) return call('read report', api + `Report/GetMonth?year=${day(-w).slice(0, 4)}&month=${+day(-w).slice(5, 7)}`, t);
  if (x < 75) return call('read absences', api + 'EmergencyAbsence/GetAll', t);
  const free = (await call('read availability', api + `Availability/Get?branchId=${u.branch}&serviceId=${u.service}&from=${day(1)}&to=${day(7)}&channel=1`, t)).result?.slots?.filter(s => s.reason == null) ?? [];
  if (!free.length) return; const s = free[pick(free.length)]; await sleep(1000);
  return call('booking', api + 'Appointment/Create', { ...t, body: { key: randomUUID(), branchId: u.branch, serviceId: u.service, scheduleSessionId: s.scheduleSessionId, sessionDate: s.sessionDate, startUtc: s.startUtc, isWalkIn: false, fullName: 'مريض تجريبي', phoneNumber: '011' + pad(pick(1e8)), consentVersion: u.consent, language: 'ar' } });
}
const list = Array.from({ length: USERS }, (_, i) => ({ staff: i % 10 < 3, clinic: 1 + (Math.floor(i * CLINICS / USERS)) })), workers = list.filter(u => u.staff);
for (let i = 0; i < workers.length; i += 10) await Promise.all(workers.slice(i, i + 10).map(async u => {
  let r; // Again, because two at once with one account are refused while the API is still slow after its start
  for (let n = 0; n < 5 && !r?.result?.accessToken; n++) { if (n) await sleep(1000); r = await call('login', '/api/TokenAuth/PortalLogin', { body: { login: '012' + pad(u.clinic), password: 'Test-1234', rememberMe: false } }); }
  u.token = r.result?.accessToken; if (!u.token) throw new Error('login: ' + r.status + r.text.slice(0, 300));
  const t = { token: u.token }; u.branch = (await call('x', api + 'Branch/GetAll', t)).result.items[0].id; u.service = (await call('x', api + 'Service/GetAll', t)).result.items[0].id;
  u.consent = (await call('x', api + 'Appointment/GetConsent', t)).result.version;
}));
console.log(`${workers.length} staff signed in, ${USERS - workers.length} visitors`);
const end = Date.now() + (SECONDS + 15) * 1000; setTimeout(() => measuring = true, 15000);
await Promise.all(list.map(async u => { await sleep(pick(THINK * 2)); while (Date.now() < end) { await (u.staff ? staff(u) : visitor()); await sleep(pick(THINK * 2)); } }));
const row = (k, ms, bad) => { ms.sort((a, b) => a - b); const q = p => Math.round(ms[Math.min(ms.length - 1, Math.floor(ms.length * p))]); console.log(k.padEnd(20), String(ms.length).padStart(7), `p50 ${q(.5)}`.padEnd(10), `p95 ${q(.95)}`.padEnd(10), `p99 ${q(.99)}`.padEnd(10), 'errors', bad); };
const all = Object.entries(stats).sort(), reads = all.filter(([k]) => k !== 'booking');
for (const [k, s] of all) row(k, s.ms, s.bad); row('ALL READS', reads.flatMap(([, s]) => s.ms), reads.reduce((n, [, s]) => n + s.bad, 0));
console.log(`${Math.round(all.reduce((n, [, s]) => n + s.ms.length, 0) / SECONDS)} requests a second`); console.log(errors); agent.destroy();
