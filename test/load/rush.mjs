// Everyone presses at the same moment. Usage: node rush.mjs [people]. Only against the local API with the database NabdaLoad, after load.mjs has warmed it.
// Checks what must hold however the requests meet: one booking for one time, one result for a button pressed twice, one patient called, offline work done once.
import https from 'node:https'; import { randomUUID, generateKeyPairSync, sign } from 'node:crypto';
const BASE = new URL('https://localhost:44344'), PEOPLE = +(process.argv[2] ?? 200), api = '/api/services/app/', FIRST = 1 + Math.floor(Math.random() * 300);
const agent = new https.Agent({ keepAlive: true, maxSockets: 2000, rejectUnauthorized: false }), pad = n => String(n).padStart(8, '0'), times = n => Array.from({ length: n }, (_, i) => i); let failed = 0;
const check = (what, ok, more = '') => { if (!ok) failed++; console.log(ok ? 'ok  ' : 'FAIL', what, more); };
function send(method, path, { token, json, form, cookies } = {}) {
  return new Promise(resolve => {
    const data = json ? JSON.stringify(json) : form && new URLSearchParams(form).toString(), t = performance.now();
    const r = https.request({ agent, host: BASE.hostname, port: BASE.port, path, method, timeout: 60000, headers: { 'Accept-Language': 'ar', ...(data && { 'Content-Type': json ? 'application/json' : 'application/x-www-form-urlencoded', 'Content-Length': Buffer.byteLength(data) }), ...(token && { Authorization: 'Bearer ' + token }), ...(cookies && { Cookie: [...cookies].map(([k, v]) => `${k}=${v}`).join('; ') }) } }, m => {
      for (const c of m.headers['set-cookie'] ?? []) { const [k, ...v] = c.split(';')[0].split('='); cookies?.set(k, v.join('=')); }
      const parts = []; m.on('data', x => parts.push(x)); m.on('end', () => { const text = Buffer.concat(parts).toString(); let body; try { body = JSON.parse(text); } catch { /* a page */ } resolve({ status: m.statusCode, to: m.headers.location, text, result: body?.result, error: body?.error?.message, ms: performance.now() - t }); });
    });
    r.on('timeout', () => r.destroy(new Error('timeout'))); r.on('error', e => resolve({ status: 0, error: e.message, text: '', ms: performance.now() - t })); r.end(data);
  });
}
const get = (path, token) => send('GET', api + path, { token }), post = (path, token, json) => send('POST', api + path, { token, json }), slowest = list => `slowest ${Math.round(Math.max(...list.map(r => r.ms)))} ms`;
const count = list => JSON.stringify(list.reduce((n, r) => ({ ...n, [r]: (n[r] ?? 0) + 1 }), {}));
async function clinic(n) {
  const r = await send('POST', '/api/TokenAuth/PortalLogin', { json: { login: '012' + pad(n), password: 'Test-1234', rememberMe: false } }), token = r.result?.accessToken;
  if (!token) throw new Error('login ' + r.status + r.text.slice(0, 200));
  const [branches, services, consent, me] = await Promise.all([get('Branch/GetAll', token), get('Service/GetAll', token), get('Appointment/GetConsent', token), get('Session/GetCurrentLoginInformations', token)]);
  return { n, token, branch: branches.result.items[0].id, service: services.result.items[0].id, consent: consent.result.version, user: me.result.user.id };
}
const day = n => new Date(Date.now() + n * 864e5).toISOString().slice(0, 10), today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Cairo' }).format(new Date());
const slots = async (c, channel) => (await get(`Availability/Get?branchId=${c.branch}&serviceId=${c.service}&from=${day(1)}&to=${day(7)}&channel=${channel}`, c.token)).result.slots.filter(s => s.reason == null && s.startUtc);
const booking = (c, s, key = randomUUID()) => ({ key, branchId: c.branch, serviceId: c.service, scheduleSessionId: s.scheduleSessionId, sessionDate: s.sessionDate, startUtc: s.startUtc, isWalkIn: false, fullName: 'مريض تجريبي', phoneNumber: '011' + pad(Math.floor(Math.random() * 1e8)), consentVersion: c.consent, language: 'ar' });
const taken = async (c, s) => (await get(`Appointment/GetAll?from=${s.sessionDate}&to=${s.sessionDate}&maxResultCount=100`, c.token)).result.items.filter(a => a.scheduleSessionId === s.scheduleSessionId || a.startTime != null).length;

async function reception() {
  const c = await clinic(FIRST), s = (await slots(c, 1)).at(-1), before = await taken(c, s);
  const all = await Promise.all(times(PEOPLE).map(() => post('Appointment/Create', c.token, booking(c, s))));
  check(`${PEOPLE} different bookings for one time: one gets it`, all.filter(r => r.status === 200).length === 1 && await taken(c, s) === before + 1, count(all.map(r => r.status === 200 ? 'booked' : r.error)) + ' ' + slowest(all));
}
async function twice() {
  const list = await Promise.all(times(50).map(i => clinic(FIRST + 1 + i)));
  const pairs = await Promise.all(list.map(async c => { const s = (await slots(c, 1)).at(-1), b = booking(c, s), before = await taken(c, s), two = await Promise.all([post('Appointment/Create', c.token, b), post('Appointment/Create', c.token, b)]); return { two, more: await taken(c, s) - before }; }));
  check('50 clinics press "book" twice: one booking, both answers show it', pairs.every(p => p.more === 1 && p.two.every(r => r.status === 200) && p.two[0].result.id === p.two[1].result.id), slowest(pairs.flatMap(p => p.two)));
}
const value = (page, name) => { const tag = page.match(new RegExp(`<input[^>]*name="${name}"[^>]*>`))?.[0]; return tag?.match(/value="([^"]*)"/)?.[1].replace(/&#x2B;/g, '+').replace(/&amp;/g, '&'); };
async function website() {
  const c = await clinic(FIRST + 60), page = `/ar/book/times/load-${c.n}?Branch=${c.branch}&Service=${c.service}`, links = [...(await send('GET', page)).text.matchAll(/href="(\/ar\/book\/details\/[^"]+)"/g)].map(m => m[1].replace(/&amp;/g, '&')), link = links.at(-1);
  const people = await Promise.all(times(PEOPLE).map(async i => { const cookies = new Map(), form = (await send('GET', link, { cookies })).text; return { cookies, form: { Key: value(form, 'Key'), __RequestVerificationToken: value(form, '__RequestVerificationToken'), Consent: value(form, 'Consent'), FullName: 'زائر ' + (i + 1), Phone: '015' + pad(Math.floor(Math.random() * 1e8)) } }; }));
  const all = await Promise.all(people.map(p => send('POST', link, p))), won = all.filter(r => r.status === 302 && r.to?.endsWith('/ar/book/code'));
  check(`${PEOPLE} visitors of the website take one time: one keeps it, the others see a page that says so`, won.length === 1 && all.every(r => r.status === 302 || r.status === 200), count(all.map(r => r.status + (r.to ?? ''))) + ' ' + slowest(all));
  check('the time is not offered any more', !(await send('GET', page)).text.includes(link.replace(/&/g, '&amp;')));
}
async function queue() {
  const c = await clinic(FIRST + 70), list = (await get(`Appointment/GetAll?from=${today}&to=${today}&maxResultCount=20`, c.token)).result.items.filter(a => a.status === 1);
  const ins = await Promise.all(list.flatMap(a => [post('Queue/CheckIn', c.token, { id: a.id }), post('Queue/CheckIn', c.token, { id: a.id })])), of = async () => (await get('Queue/Get', c.token)).result.sessions.flatMap(s => s.patients.map(p => ({ ...p, session: s })));
  const waiting = await of(), numbers = waiting.map(p => p.queueNumber ?? p.number);
  check(`${list.length} patients arrive at once, each pressed twice: one number each`, waiting.length === list.length && list.length > 1 && new Set(numbers).size === numbers.length, count(ins.map(r => r.status)) + ' ' + numbers.join(','));
  const s = waiting[0].session, calls = await Promise.all(times(30).map(() => post('Queue/CallNext', c.token, { scheduleSessionId: s.scheduleSessionId ?? s.id, date: today })));
  const starts = await Promise.all(waiting.map(p => post('Queue/Start', c.token, { id: p.id ?? p.entryId }))), after = await of();
  check('"call next" pressed 30 times at once: everyone who was called is a patient who waits', calls.some(r => r.status === 200) && calls.filter(r => r.result?.entryId).every(r => waiting.some(p => (p.id ?? p.entryId) === r.result.entryId)), count(calls.map(r => r.status)));
  check('every patient started at once: only one is with the doctor', starts.filter(r => r.status === 200).length === 1 && after.filter(p => p.status === 2).length === 1, count(starts.map(r => r.status)));
}
async function offline() {
  const list = await Promise.all(times(25).map(i => clinic(FIRST + 80 + i))), now = () => new Date(Date.now() - 1000).toISOString();
  const results = await Promise.all(list.map(async c => {
    const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' }), state = await post('OfflineDevice/Register', c.token, { name: 'Load', publicKey: publicKey.export({ type: 'spki', format: 'der' }).toString('base64') });
    if (state.status !== 200) return { error: state.error };
    const device = (await get('OfflineDevice/GetAll', c.token)).result.items.at(-1) && (await get('OfflineDevice/GetAll', c.token)).result.items.find(d => d.name === 'Load' && d.status !== 3 && d.wipedAt == null && d.revokedAt == null); await post('OfflineDevice/Approve', c.token, { id: device.id }); await new Promise(r => setTimeout(r, 2500)); // What was done before the approval is refused
    const proof = async () => { const { challenge } = (await get('OfflineDevice/GetChallenge')).result; return { deviceId: state.result.deviceId, challenge, signature: sign('sha256', Buffer.from(`${state.result.deviceId}|${c.user}|${challenge}`), { key: privateKey, dsaEncoding: 'ieee-p1363' }).toString('base64') }; };
    const { code } = (await post('OfflineDevice/Contact', c.token, { ...await proof(), pendingCount: 5 })).result; // Given at the approval
    const arrived = async () => (await get('Queue/Get', c.token)).result.sessions.flatMap(s => s.patients).filter(p => p.entryId).map(p => p.appointmentId), before = await arrived();
    const pack = await post('OfflineSync/DownloadPackage', c.token, await proof()), a = (await get(`Appointment/GetAll?from=${today}&to=${today}&maxResultCount=20`, c.token)).result.items.filter(x => x.status === 1 && !before.includes(x.id)).slice(0, 5), details = await Promise.all(a.map(x => get('Appointment/Get?id=' + x.id, c.token)));
    const operations = a.map((x, i) => JSON.stringify({ id: randomUUID(), sequence: i + 1, type: 1, executedAt: now(), appointmentId: x.id, scheduleSessionId: details[i].result.scheduleSessionId, sessionDate: details[i].result.sessionDate ?? today, queueNumber: code * 1000 + i + 1 }));
    const sent = await Promise.all(times(4).map(async () => post('OfflineSync/PushOperations', c.token, { ...await proof(), operations }))), inQueue = (await arrived()).length - before.length;
    return { pack: pack.status, wanted: a.length, inQueue, sent, codes: sent.flatMap(r => r.result?.results?.map(x => x.result) ?? [r.status + ' ' + r.error]) };
  }));
  check('25 clinics come back online at once and send their work four times: done once', results.every(r => r.pack === 200 && r.inQueue === r.wanted && r.codes.every(x => x === 1)), count(results.flatMap(r => r.error ?? r.codes)) + ' ' + slowest(results.flatMap(r => r.sent ?? [])));
}
for (const part of [reception, twice, website, queue, offline]) await part().catch(e => check(part.name, false, e.stack));
console.log(failed ? failed + ' failed' : 'all held'); agent.destroy(); process.exitCode = failed ? 1 : 0;
