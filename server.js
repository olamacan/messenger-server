const http = require('http');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const users = new Map();
let seq = Date.now();
const cut = (s, n) => String(s || '').slice(0, n);
const info = u => ({ user: u.user, name: u.name, about: u.about, city: u.city, birthday: u.birthday || '', hash: u.hash, premium: u.premium > Date.now(),
  badge: u.user.toLowerCase() === 'macans' ? '✔' : u.premium > Date.now() ? (u.look || {}).badge || '' : '', color: u.premium > Date.now() ? (u.look || {}).color || 0 : 0,
  seen: u.recent || (u.premium > Date.now() && (u.look || {}).hidden) ? 0 : u.seen,
  online: !u.recent && !(u.premium > Date.now() && (u.look || {}).hidden) && Date.now() - u.seen < 15000 });
const PREMIUM = { month: { days: 30, price: 1000 }, year: { days: 365, price: 7000 } };

// Подарки и их цены в Mac. Цены проверяет сервер, поэтому подменить их из приложения нельзя.
const GIFTS = {
  clover: { name: 'Клевер', price: 100 },
  candy: { name: 'Леденец', price: 120 },
  donut: { name: 'Пончик', price: 150 },
  balloon: { name: 'Шарик', price: 180 },
  cookie: { name: 'Печенье', price: 220 },
  icecream: { name: 'Мороженое', price: 350 },
  fox: { name: 'Лисёнок', price: 450 },
  frog: { name: 'Лягушонок', price: 600 },
  cactus: { name: 'Кактус', price: 750 },
  pumpkin: { name: 'Тыква', price: 900 },
  guitar: { name: 'Гитара', price: 1100 },
  gamepad: { name: 'Геймпад', price: 1300 },
  backpack: { name: 'Рюкзак', price: 1800 },
  ghost: { name: 'Призрак', price: 2000 },
  octopus: { name: 'Осьминог', price: 2800 },
  robot: { name: 'Робот', price: 3200 },
  alien: { name: 'Пришелец', price: 3800 },
  crystal: { name: 'Магический шар', price: 4500 },
  mask: { name: 'Маска', price: 5500 },
  lion: { name: 'Лев', price: 7000 },
  car: { name: 'Гиперкар', price: 9000 },
  saturn: { name: 'Планета', price: 11000 },
  phoenix: { name: 'Феникс', price: 13000 },
  skull: { name: 'Череп', price: 15000 },

  cat: { name: 'Котик', price: 200 },
  moon: { name: 'Луна', price: 800 },
  panda: { name: 'Панда', price: 1200 },
  unicorn: { name: 'Единорог', price: 5000 },
  crown: { name: 'Корона', price: 8000 },
  dragon: { name: 'Дракон', price: 10000 },
  heart: { name: 'Сердечко', price: 200 },
  rocket: { name: 'Ракетка', price: 2500 },
  bear: { name: 'Мишка', price: 300 },
  beer: { name: 'Бутылка пива', price: 250 },
  box: { name: 'Коробка', price: 400 },
  rose: { name: 'Роза', price: 500 },
  cake: { name: 'Торт', price: 700 },
  bouquet: { name: 'Букет', price: 1000 },
  champagne: { name: 'Шампанское', price: 1500 },
  trophy: { name: 'Кубок', price: 4000 },
  ring: { name: 'Кольцо', price: 6000 },
  diamond: { name: 'Алмаз', price: 10000 }
};
// за сколько куплены подарки, отправленные до появления продажи
const OLD_PRICES = { heart: 15, rocket: 30, bear: 10, beer: 50 };
const sellPrice = g => Math.floor((g.paid || OLD_PRICES[g.gift] || 0) * 0.85);
const ADMIN_KEY = process.env.ADMIN_KEY || '';
// ваш @username: только этот аккаунт вместе с ADMIN_KEY выдаёт Mac, premium и админку
const OWNER = (process.env.OWNER || '').replace('@', '').trim().toLowerCase();

// ---------- постоянное хранилище ----------
// Render на бесплатном тарифе стирает файлы при каждом засыпании, поэтому балансы лежат в Upstash Redis.
// Без этих переменных пишем в файл: годится только для проверки на своём компьютере.
const REDIS_URL = process.env.UPSTASH_REDIS_REST_URL || '';
const REDIS_TOKEN = process.env.UPSTASH_REDIS_REST_TOKEN || '';
const durable = !!(REDIS_URL && REDIS_TOKEN);
const DATA_FILE = process.env.DATA_FILE || path.join(__dirname, 'data.json');
let fileData = null;
const cache = new Map();

async function redis(command) {
  const res = await fetch(REDIS_URL, { method: 'POST', headers: { Authorization: 'Bearer ' + REDIS_TOKEN },
    body: JSON.stringify(command), signal: AbortSignal.timeout(8000) });
  const out = await res.json();
  if (!res.ok || out.error) throw new Error(out.error || 'Redis ' + res.status);
  return out.result;
}

function readFileData() {
  if (fileData) return fileData;
  try { fileData = JSON.parse(fs.readFileSync(DATA_FILE, 'utf8')); }
  catch (e) { if (e.code !== 'ENOENT') throw e; fileData = {}; }
  return fileData;
}

// Ошибка чтения не превращается в «пусто»: иначе можно затереть чужой баланс нулём.
async function load(key) {
  if (cache.has(key)) return cache.get(key);
  let value;
  if (durable) { const raw = await redis(['GET', key]); value = raw === null ? null : JSON.parse(raw); }
  else value = readFileData()[key] || null;
  if (!(durable && key.startsWith('macans:img:'))) cache.set(key, value);   // видео не держим в памяти
  return value;
}

// Все записи одной командой: перевод не может пройти наполовину.
async function save(entries) {
  if (durable) await redis(['MSET', ...entries.flatMap(([k, v]) => [k, JSON.stringify(v)])]);
  else {
    const next = { ...readFileData() };
    for (const [k, v] of entries) next[k] = v;
    fs.writeFileSync(DATA_FILE + '.tmp', JSON.stringify(next));
    fs.renameSync(DATA_FILE + '.tmp', DATA_FILE);
    fileData = next;
  }
  for (const [k, v] of entries) if (durable && k.startsWith('macans:img:')) cache.delete(k); else cache.set(k, v);
}

// @username закрепляется за токеном навсегда, кошелёк принадлежит токену
const ownerKey = id => 'macans:owner:' + id;
const walletKey = hash => 'macans:wallet:' + hash;
const hashOf = token => crypto.createHash('sha256').update(token).digest('hex');
const wallet = async hash => (await load(walletKey(hash))) || { balance: 0, history: [], pending: [] };
const entry = (amount, text) => ({ time: Date.now(), amount, text });
const changed = (w, amount, text) => ({ ...w, balance: w.balance + amount, history: [entry(amount, text), ...w.history].slice(0, 100) });

function sameKey(given) {
  const a = crypto.createHash('sha256').update(String(given || '')).digest();
  const b = crypto.createHash('sha256').update(ADMIN_KEY).digest();
  return crypto.timingSafeEqual(a, b);
}

async function allKeys(prefix) {
  if (!durable) return Object.keys(readFileData()).filter(k => k.startsWith(prefix));
  const found = new Set();
  let cursor = '0';
  do {
    const [next, keys] = await redis(['SCAN', cursor, 'MATCH', prefix + '*', 'COUNT', '500']);
    keys.forEach(k => found.add(k));
    cursor = String(next);
  } while (cursor !== '0');
  return [...found];
}

// Подарки, отправленные до появления раздела в профиле, восстанавливаются из истории трат. Один раз.
const RESTORED = 'macans:restored-gifts';
async function restoreGifts() {
  if (await load(RESTORED)) return;
  const names = new Map();   // токен -> @username отправителя
  for (const key of await allKeys(ownerKey(''))) names.set(await load(key), key.slice(ownerKey('').length));
  const found = new Map();   // токен получателя -> подарки
  for (const key of await allKeys(walletKey(''))) {
    const from = names.get(key.slice(walletKey('').length));
    if (!from) continue;
    for (const h of (await load(key)).history) {
      const match = /^Подарок «(.+)» для @(\w+)$/.exec(h.text);
      const gift = match && h.amount < 0 && Object.keys(GIFTS).find(k => GIFTS[k].name === match[1]);
      const to = gift && await load(ownerKey(match[2].toLowerCase()));
      if (!to) continue;
      if (!found.has(to)) found.set(to, []);
      found.get(to).push({ gift, from, name: from, time: h.time });
    }
  }
  const entries = [[RESTORED, true]];
  for (const [hash, list] of found) {
    const w = await wallet(hash), have = w.gifts || [];
    const missing = list.filter(g => !have.some(x => x.gift === g.gift && Math.abs(x.time - g.time) < 5000));
    if (missing.length) entries.push([walletKey(hash), { ...w, gifts: [...have, ...missing].sort((a, b) => b.time - a.time).slice(0, 300) }]);
  }
  await save(entries);
}

// ---------- пароли ----------
// Сам пароль не хранится. Токен аккаунта лежит зашифрованным ключом из пароля: открыть его можно только зная пароль.
const authKey = id => 'macans:auth:' + id;
const profileKey = id => 'macans:profile:' + id;
const keyOf = (password, salt) => crypto.scryptSync(password, salt, 32);
const fails = new Map();   // @username -> { n, until }

function lockToken(password, token) {
  const salt = crypto.randomBytes(16), iv = crypto.randomBytes(12);
  const c = crypto.createCipheriv('aes-256-gcm', keyOf(password, salt), iv);
  const data = Buffer.concat([c.update(token, 'utf8'), c.final()]);
  return { salt: salt.toString('base64'), iv: iv.toString('base64'), tag: c.getAuthTag().toString('base64'), data: data.toString('base64') };
}

function unlockToken(password, a) {
  const b = s => Buffer.from(s, 'base64');
  const d = crypto.createDecipheriv('aes-256-gcm', keyOf(password, b(a.salt)), b(a.iv));
  d.setAuthTag(b(a.tag));
  try { return Buffer.concat([d.update(b(a.data)), d.final()]).toString('utf8'); }
  catch (e) { return null; }   // неверный пароль
}

// ---------- история переписки ----------
const chatKey = (a, b) => 'macans:chat:' + [a, b].sort().join(':');
async function record(a, b, m) {
  const entries = [[chatKey(a, b), [...((await load(chatKey(a, b))) || []), { ...m, from: a, time: Date.now() }].slice(-200)]];
  for (const [x, y] of [[a, b], [b, a]]) {
    const peers = (await load('macans:peers:' + x)) || [];
    if (!peers.includes(y)) entries.push(['macans:peers:' + x, [...peers, y]]);
  }
  await save(entries);
}
// ---------- уведомления (Web Push) ----------
const PUSH_HOSTS = /^https:\/\/(fcm\.googleapis\.com|updates\.push\.services\.mozilla\.com|[a-z0-9.-]+\.push\.apple\.com|[a-z0-9.-]+\.notify\.windows\.com)\//;
const b64u = x => Buffer.from(x).toString('base64url');
async function vapid() {
  let v = await load('macans:vapid');
  if (!v) {
    const jwk = crypto.generateKeyPairSync('ec', { namedCurve: 'prime256v1' }).privateKey.export({ format: 'jwk' });
    v = { jwk, pub: b64u(Buffer.concat([Buffer.from([4]), Buffer.from(jwk.x, 'base64url'), Buffer.from(jwk.y, 'base64url')])) };
    await save([['macans:vapid', v]]);
  }
  return v;
}
function encrypt(sub, text) {
  const ua = Buffer.from(sub.keys.p256dh, 'base64url'), ec = crypto.createECDH('prime256v1'), mine = ec.generateKeys(), salt = crypto.randomBytes(16);
  const hk = (ikm, s, info, n) => Buffer.from(crypto.hkdfSync('sha256', ikm, s, info, n));
  const ikm = hk(ec.computeSecret(ua), Buffer.from(sub.keys.auth, 'base64url'), Buffer.concat([Buffer.from('WebPush: info\0'), ua, mine]), 32);
  const c = crypto.createCipheriv('aes-128-gcm', hk(ikm, salt, 'Content-Encoding: aes128gcm\0', 16), hk(ikm, salt, 'Content-Encoding: nonce\0', 12));
  const data = Buffer.concat([c.update(Buffer.concat([Buffer.from(text), Buffer.from([2])])), c.final(), c.getAuthTag()]);
  return Buffer.concat([salt, Buffer.from([0, 0, 16, 0, 65]), mine, data]);
}
async function push(user, title, body) {
  try {
    const u = users.get(user);
    if (u && Date.now() - (u.phoneSeen || 0) < 6000) return;   // приложение открыто на телефоне
    const subs = (await load('macans:push:' + user)) || [];
    if (!subs.length) return;
    const v = await vapid(), key = crypto.createPrivateKey({ key: v.jwk, format: 'jwk' });
    for (const s of subs) {
      const head = b64u(JSON.stringify({ typ: 'JWT', alg: 'ES256' })) + '.' + b64u(JSON.stringify({ aud: new URL(s.endpoint).origin, exp: Math.floor(Date.now() / 1000) + 43200, sub: process.env.RENDER_EXTERNAL_URL || 'https://messenger-server-6bg4.onrender.com' }));
      const jwt = head + '.' + b64u(crypto.sign('sha256', Buffer.from(head), { key, dsaEncoding: 'ieee-p1363' }));
      fetch(s.endpoint, { method: 'POST', redirect: 'error', signal: AbortSignal.timeout(8000), headers: { Authorization: 'vapid t=' + jwt + ', k=' + v.pub, TTL: '86400', Urgency: 'high', 'Content-Encoding': 'aes128gcm' },
        body: encrypt(s, JSON.stringify({ title, body: String(body).slice(0, 120) })) }).catch(() => {});
    }
  } catch (e) { console.error(e.message); }
}

// ---------- вход на компьютере по QR ----------
const qrs = new Map();
async function handle(q) {
  if (q.action === 'qr_new' || q.action === 'qr_poll') {
    for (const [k, v] of qrs) if (v.until < Date.now()) qrs.delete(k);
    if (q.action === 'qr_new') {
      if (qrs.size >= 200) return [429, 'Подождите минуту'];
      const code = require('crypto').randomBytes(5).toString('hex'), secret = require('crypto').randomBytes(24).toString('hex');
      qrs.set(code, { secret, until: Date.now() + 120000 });
      let png = '';
      try { png = (await require('qrcode').toDataURL((process.env.RENDER_EXTERNAL_URL || 'https://messenger-server-6bg4.onrender.com') + '/?qr=' + code, { width: 260 })).split(',')[1]; } catch {}
      return [200, { code, secret, png }];
    }
    const found = [...qrs].find(([, v]) => v.secret === q.secret);
    if (!found) return [404, 'Код устарел'];
    if (!found[1].account) return [200, {}];
    qrs.delete(found[0]);
    return [200, found[1].account];
  }
  const id = cut(q.user, 20).toLowerCase(), token = cut(q.token, 64);
  let me = users.get(id);
  if (q.action === 'register' || q.action === 'login') {
    const password = String(q.password || '');
    if (!/^[a-z0-9_]{3,20}$/.test(id)) return [400, '@username: 3–20 латинских букв, цифр или _'];
    if (password.length < 6 || password.length > 64) return [400, 'Пароль: от 6 до 64 символов'];
    const auth = await load(authKey(id));
    if (q.action === 'register') {
      if (token.length < 20) return [400, 'Ошибка запроса'];
      const hash = hashOf(token), owner = await load(ownerKey(id));
      // старый аккаунт без пароля может задать его только со своим токеном
      if (auth || (owner && owner !== hash) || (me && me.token !== token)) return [409, 'Этот @username уже занят'];
      // официальный аккаунт создаётся только с ADMIN_KEY
      if (id === 'macans' && !auth && (ADMIN_KEY.length < 8 || !sameKey(q.key))) return [403, 'Нужен админ-ключ'];
      const fresh = (await load('macans:newusers')) || [];
      await save([[ownerKey(id), hash], [authKey(id), lockToken(password, token)], ['macans:newusers', [{ user: id, time: Date.now() }, ...fresh].slice(0, 200)]]);
      return [200, {}];
    }
    const f = fails.get(id) || { n: 0, until: 0 };
    if (f.until > Date.now()) return [429, 'Слишком много попыток. Подождите 5 минут'];
    const saved = auth && unlockToken(password, auth);
    if (!saved) {
      f.n++;
      if (f.n >= 5) { f.n = 0; f.until = Date.now() + 300000; }
      fails.set(id, f);
      return [403, 'Неверный @username или пароль'];
    }
    fails.delete(id);
    return [200, { token: saved, ...((await load(profileKey(id))) || {}) }];
  }
  if (q.action === 'profile') {
    if (!/^[a-z0-9_]{3,20}$/.test(id) || token.length < 20) return [400, 'Неверный @username'];
    if (me && me.token !== token) return [409, 'Этот @username уже занят'];
    const hash = hashOf(token), owner = await load(ownerKey(id));
    if (!owner) return [401, 'Нужна регистрация'];
    if (owner !== hash) return [409, 'Этот @username уже занят'];
    if (!me && users.size >= 2000) return [503, 'Сервер заполнен'];
    const { premium = 0, look = {}, recent = false } = await wallet(hash);
    if (!me) users.set(id, me = { token, queue: [] });
    if (q.keep === true) for (const k of ['name', 'about', 'city', 'birthday', 'photo', 'hash']) if (me[k] !== undefined) q[k] = me[k];
    Object.assign(me, { user: cut(q.user, 20), name: cut(q.name, 30) || id, about: cut(q.about, 120), city: cut(q.city, 40),
      photo: cut(q.photo, 400000), hash: cut(q.hash, 40), premium, look, recent, seen: Date.now() });
    // профиль нужен на сервере, чтобы он вернулся при входе с другого компьютера
    const prev = await load(profileKey(id));
    me.birthday = q.birthday === undefined ? prev?.birthday || '' : cut(q.birthday, 10);
    const stale = prev && me.hash && (prev.old || []).includes(me.hash);
    if (stale) Object.assign(me, { name: prev.name, about: prev.about, city: prev.city, birthday: prev.birthday || '', photo: prev.photo, hash: prev.hash });
    const profile = { name: me.name, about: me.about, city: me.city, birthday: me.birthday, photo: me.photo, hash: me.hash,
      old: stale ? prev.old : [...(prev?.old || []), prev?.hash].filter(h => h && h !== me.hash).slice(-30) };
    if (JSON.stringify(await load(profileKey(id))) !== JSON.stringify(profile)) await save([[profileKey(id), profile]]);
    return [200, {}];
  }
  if (!me || me.token !== token) return [401, 'Нужна регистрация'];
  me.seen = Date.now();
  const myHash = hashOf(token);

  if (q.action === 'password') {
    const password = String(q.password || '');
    if (password.length < 6 || password.length > 64) return [400, 'Пароль: от 6 до 64 символов'];
    const auth = await load(authKey(id));
    if (auth && !unlockToken(String(q.old || ''), auth)) return [403, 'Неверный текущий пароль'];
    await save([[authKey(id), lockToken(password, token)]]);
    return [200, {}];
  }
  if (q.action === 'privacy') {
    me.recent = q.recent === true;
    await save([[walletKey(myHash), { ...(await wallet(myHash)), recent: me.recent }]]);
    return [200, {}];
  }
  if (q.action === 'media') {
    const m = await load('macans:img:m' + cut(q.mid, 40));
    return m && m.users.includes(id) ? [200, { data: m.data }] : [404, 'Запись удалена'];
  }
  if (q.action === 'room') {   // группы и каналы
    const mineKey = u => 'macans:rooms:' + u, mine = (await load(mineKey(id))) || [];
    const view = r => ({ photo: r.photo || '', rid: r.rid, type: r.type, name: r.name, about: r.about, username: r.username, owner: r.owner, count: r.members.length });
    if (q.op === 'list') {
      const rooms = [];
      for (const rid of mine) { const r = await load('macans:room:' + rid); if (r && r.members.includes(id)) rooms.push({ ...view(r), last: r.msgs.at(-1)?.text || '', time: r.msgs.at(-1)?.time || 0 }); }
      return [200, { rooms }];
    }
    const username = cut(q.username, 20).toLowerCase().replace('@', ''), name = cut(q.name, 40).trim();
    if (q.op === 'create') {
      if (!name || !/^[a-z0-9_]{3,20}$/.test(username)) return [400, 'Нужны название и ссылка: 3–20 латинских букв, цифр или _'];
      if (await load('macans:roomname:' + username)) return [409, 'Эта ссылка занята'];
      if (mine.length >= 50) return [429, 'Слишком много групп'];
      const r = { rid: crypto.randomUUID(), type: q.type === 'channel' ? 'channel' : 'group', name, about: cut(q.about, 200), username, owner: id, members: [id], banned: [], msgs: [] };
      await save([['macans:room:' + r.rid, r], ['macans:roomname:' + username, r.rid], [mineKey(id), [...mine, r.rid]]]);
      return [200, { rid: r.rid }];
    }
    const rid = q.op === 'join' ? await load('macans:roomname:' + username) : cut(q.rid, 40);
    const r = /^[0-9a-f-]{36}$/.test(rid) && await load('macans:room:' + rid);
    if (!r) return [404, 'Не найдено'];
    const put = x => save([['macans:room:' + rid, x]]);
    if (q.op === 'join') {
      if (r.banned.includes(id)) return [403, 'Вы в чёрном списке'];
      if (!r.members.includes(id)) {
        if (r.members.length >= 200) return [429, 'Нет свободных мест'];
        await put({ ...r, members: [...r.members, id] });
        await save([[mineKey(id), [...mine.filter(x => x !== rid), rid]]]);
      }
      return [200, { rid }];
    }
    if (!r.members.includes(id)) return [403, 'Вы не участник'];
    const owner = r.owner === id;
    if (q.op === 'send') {
      if (r.type === 'channel' && !owner) return [403, 'Писать может только владелец канала'];
      const text = cut(q.text, 2000).trim();
      if (!text) return [400, 'Пустое сообщение'];
      r.msgs = [...r.msgs, { id: ++seq, from: id, name: me.name, text, time: Date.now() }].slice(-200);
      await put(r);
      for (const u of r.members) if (u !== id) push(u, r.name, r.type === 'channel' ? text : me.name + ': ' + text);
    } else if (q.op === 'react') {
      const m = r.msgs.find(x => x.id === Number(q.mid)), emoji = cut(q.emoji, 4);
      if (!m || !['👍', '❤️', '😂', '🔥', '😢'].includes(emoji)) return [400, 'Ошибка запроса'];
      m.r = m.r || {};
      if (m.r[id] === emoji) delete m.r[id]; else m.r[id] = emoji;
      await put(r);
    } else if (q.op === 'photo') {
      if (!owner) return [403, 'Только для владельца'];
      const photo = String(q.photo || '');
      if (photo.length > 90000 || !/^[A-Za-z0-9+/=]*$/.test(photo)) return [400, 'Фото слишком большое'];
      r.photo = photo;
      await put(r);
    } else if (q.op === 'leave') {
      if (owner) return [400, 'Владелец может только удалить'];
      await put({ ...r, members: r.members.filter(u => u !== id) });
      return [200, {}];
    } else if (['edit', 'ban', 'delete'].includes(q.op)) {
      if (!owner) return [403, 'Только для владельца'];
      if (q.op === 'edit' && name) Object.assign(r, { name, about: cut(q.about, 200) });
      if (q.op === 'ban' && username !== id) { r.banned = [...r.banned, username].slice(-200); r.members = r.members.filter(u => u !== username); }
      if (q.op === 'delete') { r.members = []; r.msgs = []; await save([['macans:roomname:' + r.username, null]]); }
      await put(r);
    }
    return [200, { room: { ...view(r), msgs: r.msgs, members: owner ? r.members : undefined } }];
  }
  if (q.action === 'history') {
    if (q.visible === true) me.phoneSeen = Date.now();
    const since = Number(q.since) || 0, chats = [];
    for (const peer of (await load('macans:peers:' + id)) || []) {
      const msgs = ((await load(chatKey(id, peer))) || []).filter(m => m.id > since);
      if (msgs.length) chats.push({ peer: users.has(peer) ? info(users.get(peer)) : { user: peer }, msgs });
    }
    return [200, { chats, changes: ((await load('macans:changes:' + id)) || []).filter(x => x.n > (Number(q.changes) || 0)) }];
  }
  if (q.action === 'edit') {   // изменить или удалить своё сообщение у обоих
    const peer = cut(q.to, 20).toLowerCase(), mid = Number(q.mid), text = cut(q.text, 4000).trim(), del = q.del === true;
    const msgs = (await load(chatKey(id, peer))) || [], old = msgs.find(m => m.id === mid && m.from === id);
    if (!old || (!del && !text)) return [400, 'Это сообщение нельзя изменить'];
    const entries = [[chatKey(id, peer), del ? msgs.filter(m => m !== old) : msgs.map(m => m === old ? { ...m, text, edited: true } : m)]];
    for (const [x, y] of [[id, peer], [peer, id]])
      entries.push(['macans:changes:' + x, [...((await load('macans:changes:' + x)) || []), { n: ++seq, peer: y, mid, del, text: del ? '' : text }].slice(-200)]);
    await save(entries);
    for (const u of [users.get(peer), me]) if (u && del) u.queue = u.queue.filter(m => m.id !== mid);
    return [200, {}];
  }
  if (q.action === 'daily') {
    const w = await wallet(myHash), today = new Date().toISOString().slice(0, 10);
    if (w.daily === today) return [429, 'Бонус за сегодня уже получен'];
    const next = changed({ ...w, daily: today }, 50, 'Ежедневный бонус');
    await save([[walletKey(myHash), next]]);
    return [200, { balance: next.balance }];
  }
  if (q.action === 'pushkey') return [200, { key: (await vapid()).pub }];
  if (q.action === 'subscribe') {
    const s = q.sub || {};
    if (!PUSH_HOSTS.test(s.endpoint) || String(s.endpoint).length > 600 || Buffer.from(String(s.keys?.p256dh), 'base64url').length !== 65) return [400, 'Этот браузер не поддерживается'];
    const old = ((await load('macans:push:' + id)) || []).filter(x => x.endpoint !== s.endpoint);
    await save([['macans:push:' + id, [...old, { endpoint: s.endpoint, keys: { p256dh: String(s.keys.p256dh), auth: cut(s.keys.auth, 40) } }].slice(-5)]]);
    return [200, {}];
  }
  if (q.action === 'support' || q.action === 'support_list' || q.action === 'support_reply') {
    const staff = (!!OWNER && id === OWNER) || id === 'macans' || !!(await wallet(myHash)).admin;
    if (q.action !== 'support' && !staff) return [403, 'Нет прав'];
    const tickets = (await load('macans:support')) || [];
    if (q.action === 'support_list') return [200, { tickets }];
    const who = q.action === 'support' ? id : cut(q.to, 20).toLowerCase();
    if (!/^[a-z0-9_]{3,20}$/.test(who)) return [400, 'Ошибка запроса'];
    let msgs = (await load('macans:support:' + who)) || [];
    const text = cut(q.text, 1000).trim();
    if (text) {
      const admin = q.action === 'support_reply';
      msgs = [...msgs, { admin, text, time: Date.now() }].slice(-100);
      await save([['macans:support:' + who, msgs], ['macans:support', [{ user: who, wait: !admin }, ...tickets.filter(t => t.user !== who)].slice(0, 200)]]);
      if (admin) push(who, 'Поддержка macans', text);
    }
    return [200, { msgs }];
  }
  if (q.action === 'sync') {
    const ack = Number(q.ack || 0);
    me.queue = me.queue.filter(m => m.id > ack);
    let w = await wallet(myHash);
    if (w.pending.some(m => m.id <= ack)) {
      w = { ...w, pending: w.pending.filter(m => m.id > ack) };
      await save([[walletKey(myHash), w]]);
    }
    const watch = Array.isArray(q.watch) ? q.watch.slice(0, 200) : [];
    // premium берётся из базы, поэтому виден и у тех, кто не в сети
    const premiums = {};
    for (const x of watch.map(String)) {
      const hash = await load(ownerKey(x));
      const other = hash && await wallet(hash);
      if (!other) continue;
      const on = other.premium > Date.now(), look = other.look || {};
      premiums[x] = { premium: on, badge: x === 'macans' ? '✔' : on ? look.badge || '' : '', color: on ? look.color || 0 : 0 };
    }
    const typing = [], reads = {}, reacts = {};
    for (const x of watch.map(String)) {
      const u = users.get(x);
      if (!u) continue;
      if (u.typing?.to === id && Date.now() - u.typing.time < 5000) typing.push(x);
      if (u.reads?.[id]) reads[x] = u.reads[id];
      if (u.reacts?.[id]) reacts[x] = u.reacts[id];
    }
    return [200, { typing, reads, reacts, premiums, messages: me.queue.concat(w.pending).sort((a, b) => a.id - b.id),
      users: watch.map(x => users.get(String(x))).filter(Boolean).map(info), balance: w.balance,
      premiumUntil: w.premium || 0, look: w.look || {},
      role: OWNER && id === OWNER ? 'owner' : w.admin ? 'admin' : '' }];
  }
  // ---------- звонки: сервер только передаёт приглашения между телефонами ----------
  if (q.action === 'signal') {
    const to = users.get(cut(q.to, 20).toLowerCase());
    if (!to) return [404, 'Пользователь не в сети'];
    const d = q.data || {};
    if (!['offer', 'answer', 'end', 'busy'].includes(d.type)) return [400, 'Ошибка запроса'];
    if (d.type === 'offer') push(cut(q.to, 20).toLowerCase(), me.name, 'Входящий звонок');
    to.signals = [...(to.signals || []).filter(s => Date.now() - s.time < 45000).slice(-9),
      { from: id, name: me.name, type: d.type, sdp: cut(d.sdp, 30000), video: d.video === true, cid: cut(d.cid, 40), time: Date.now() }];
    return [200, {}];
  }
  if (q.action === 'signals') {
    const list = (me.signals || []).filter(s => Date.now() - s.time < 45000);
    me.signals = [];
    const ice = [{ urls: 'stun:stun.l.google.com:19302' }];
    if (process.env.TURN_URL) ice.push({ urls: process.env.TURN_URL.split(','), username: process.env.TURN_USER, credential: process.env.TURN_PASS });
    return [200, { list, ice }];
  }
  if (q.action === 'qr_ok') {
    const entry = qrs.get(cut(q.code, 20).toLowerCase().trim());
    if (!entry || entry.until < Date.now() || entry.account) return [404, 'Код неверный или устарел'];
    entry.account = { user: me.user, token: q.token, name: me.name || me.user, about: me.about || '', city: me.city || '', photo: me.photo || '' };
    return [200, {}];
  }
  if (q.action === 'typing') { me.typing = { to: cut(q.to, 20).toLowerCase(), time: Date.now() }; return [200, {}]; }
  if (q.action === 'read' || q.action === 'react') {
    const peer = cut(q.to, 20).toLowerCase(), mid = Number(q.mid) || 0;
    if (!/^[a-z0-9_]{3,20}$/.test(peer)) return [400, 'Ошибка запроса'];
    if (q.action === 'read') (me.reads ||= {})[peer] = mid;
    else {
      const list = ((me.reacts ||= {})[peer] ||= {});
      list[mid] = cut(q.emoji, 4);
      const keys = Object.keys(list);
      if (keys.length > 100) delete list[keys[0]];
    }
    return [200, {}];
  }
  if (q.action === 'newusers') return OWNER && id === OWNER ? [200, { list: (await load('macans:newusers')) || [] }] : [403, 'Это может только владелец'];
  if (q.action === 'buypremium') {
    const plan = Object.hasOwn(PREMIUM, q.plan) && PREMIUM[q.plan];
    if (!plan) return [400, 'Срок: month или year'];
    const w = await wallet(myHash);
    if (w.balance < plan.price) return [402, 'Не хватает Mac: нужно ' + plan.price + ', у вас ' + w.balance];
    const premium = Math.max(Date.now(), w.premium || 0) + plan.days * 86400000;
    await save([[walletKey(myHash), changed({ ...w, premium }, -plan.price, 'macans premium')]]);
    me.premium = premium;
    return [200, {}];
  }
  if (q.action === 'look') {
    const w = await wallet(myHash);
    if (!(w.premium > Date.now())) return [403, 'Нужен macans premium'];
    const look = { badge: cut(q.badge, 2), color: Math.min(5, Math.max(0, Number(q.color) | 0)), hidden: q.hidden === true };
    await save([[walletKey(myHash), { ...w, look }]]);
    me.look = look;
    return [200, {}];
  }
  if (q.action.startsWith('story') || q.action === 'stories') {
    const now = Date.now(), all = (await load('macans:stories')) || [];
    const list = all.filter(s => s.until > now), writes = all.filter(s => s.until <= now).map(s => ['macans:img:' + s.id, null]);
    const w = await wallet(myHash), story = list.find(s => s.id === q.sid);
    let out = {};
    if (q.action === 'stories') out = { stories: [...list].reverse().map(s => ({ id: s.id, user: s.user, name: s.name, text: s.text,
      likes: s.likes.length, seen: s.views.includes(myHash), left: Math.ceil((s.until - now) / 3600000) })) };
    else if (q.action === 'story_post') {
      if (w.banned) return [403, 'Вы заблокированы администратором'];
      if (!(w.premium > now)) return [403, 'Истории доступны только с macans premium'];
      if (list.filter(s => s.hash === myHash).length >= 5 || list.length >= 200) return [429, 'Слишком много активных историй'];
      const photo = String(q.photo || '');
      const video = q.video === true;
      if (!photo || photo.length > (video ? 5400000 : 90000)) return [400, 'Файл слишком большой'];
      if (video && list.filter(s => s.video).length >= 20) return [429, 'Сейчас слишком много видео, попробуйте позже'];
      const sid = crypto.randomUUID();
      list.push({ id: sid, hash: myHash, user: me.user, name: me.name, text: cut(q.text, 120), until: now + (q.hours === 48 ? 48 : 24) * 3600000, views: [], likes: [], video });
      writes.push(['macans:img:' + sid, photo]);
    } else {
      if (!story) return [404, 'История уже исчезла'];
      const canDelete = story.hash === myHash || id === OWNER || !!w.admin;
      if (q.action === 'story_del') {
        if (!canDelete) return [403, 'Нет прав'];
        list.splice(list.indexOf(story), 1);
        writes.push(['macans:img:' + story.id, null]);
      } else {
        if (q.action === 'story_like') story.likes = story.likes.includes(myHash) ? story.likes.filter(x => x !== myHash) : [...story.likes, myHash];
        else if (story.hash !== myHash && !story.views.includes(myHash)) story.views.push(myHash);
        out = { photo: q.action === 'story' ? await load('macans:img:' + story.id) : '', likes: story.likes.length, views: story.views.length, canDelete, video: !!story.video };
      }
    }
    await save([['macans:stories', list], ...writes]);
    return [200, out];
  }
  if (q.action === 'mac') {
    const w = await wallet(myHash);
    return [200, { balance: w.balance, history: w.history, durable, premium: w.premium || 0 }];
  }
  const isOwner = !!OWNER && id === OWNER;
  if (['givemac', 'givepremium', 'setadmin'].includes(q.action) && !isOwner) return [403, 'Это может только владелец'];
  if (q.action === 'setadmin' || q.action === 'ban') {
    if (q.action === 'setadmin' && (ADMIN_KEY.length < 8 || !sameKey(q.key))) return [403, 'Неверный админ-ключ'];
    if (!isOwner && !(await wallet(myHash)).admin) return [403, 'Нет прав'];
    const target = cut(q.to, 20).toLowerCase(), hash = await load(ownerKey(target));
    if (!hash) return [404, 'Пользователь @' + target + ' ещё не регистрировался'];
    const w = await wallet(hash);
    if (target === OWNER || (!isOwner && w.admin)) return [403, 'Этого пользователя нельзя изменить'];
    await save([[walletKey(hash), { ...w, [q.action === 'ban' ? 'banned' : 'admin']: q.on === true }]]);
    return [200, { to: target }];
  }
  if (q.action === 'givemac') {
    if (ADMIN_KEY.length < 8) return [403, 'Выдача Mac выключена: задайте на сервере ADMIN_KEY (от 8 символов)'];
    if (!sameKey(q.key)) return [403, 'Неверный админ-ключ'];
    const target = cut(q.to, 20).toLowerCase(), amount = Number(q.amount);
    if (!Number.isInteger(amount) || amount < 1 || amount > 1000000) return [400, 'Количество Mac: целое число от 1 до 1000000'];
    const hash = await load(ownerKey(target));
    if (!hash) return [404, 'Пользователь @' + target + ' ещё не регистрировался'];
    const w = changed(await wallet(hash), amount, 'Зачисление от администратора');
    await save([[walletKey(hash), w]]);
    return [200, { to: target, amount, total: w.balance }];
  }
  if (q.action === 'givepremium') {
    if (ADMIN_KEY.length < 8 || !sameKey(q.key)) return [403, 'Неверный админ-ключ'];
    const target = cut(q.to, 20).toLowerCase(), days = { month: 30, year: 365 }[q.plan];
    if (!days) return [400, 'Срок: month или year'];
    const hash = await load(ownerKey(target));
    if (!hash) return [404, 'Пользователь @' + target + ' ещё не регистрировался'];
    const w = await wallet(hash), premium = Math.max(Date.now(), w.premium || 0) + days * 86400000;
    await save([[walletKey(hash), { ...w, premium }]]);
    if (users.has(target)) users.get(target).premium = premium;
    return [200, { to: target, until: premium }];
  }
  if (q.action === 'sell') {
    await restoreGifts();
    const w = await wallet(myHash), gifts = [...(w.gifts || [])];
    const i = gifts.findIndex(g => g.gift === q.gift && g.time === Number(q.time));
    if (i < 0) return [404, 'Этот подарок уже продан'];
    const [sold] = gifts.splice(i, 1), amount = sellPrice(sold);
    const next = changed({ ...w, gifts }, amount, 'Продажа подарка «' + GIFTS[sold.gift].name + '»');
    await save([[walletKey(myHash), next]]);
    return [200, { balance: next.balance }];
  }
  if (q.action === 'gifts') {
    await restoreGifts();
    const hash = await load(ownerKey(cut(q.to, 20).toLowerCase()));
    const gifts = hash ? (await wallet(hash)).gifts || [] : [];
    const senders = [...new Set(gifts.map(g => g.from.toLowerCase()))];
    return [200, { gifts: gifts.map(g => ({ ...g, sell: sellPrice(g) })), users: senders.map(x => users.get(x)).filter(Boolean).map(info) }];
  }
  if (q.action === 'search') {
    const s = cut(q.q, 20).toLowerCase();
    if (s.length < 3) return [200, { users: [] }];
    return [200, { users: [...users].filter(([k]) => k !== id && k.startsWith(s)).slice(0, 10).map(([, u]) => info(u)) }];
  }

  if (q.action === 'card') {   // канал пользователя для его профиля
    const owner = cut(q.to, 20).toLowerCase();
    for (const rid of (await load(mineKey(owner))) || []) {
      const r = await load('macans:room:' + rid);
      if (r && r.type === 'channel' && r.owner === owner) return [200, { channel: { ...view(r), last: r.msgs.at(-1)?.text || '', time: r.msgs.at(-1)?.time || 0 } }];
    }
    return [200, {}];
  }

  const toId = cut(q.to, 20).toLowerCase();
  let to = users.get(toId);
  // получатель ещё не заходил после перезапуска сервера: сообщение всё равно сохранится в истории
  if (!to && q.action === 'send' && await load(ownerKey(toId))) to = { name: toId, queue: [] };
  if (!to) return [404, 'Пользователь не найден'];
  if ((q.action === 'send' || q.action === 'gift') && (await wallet(myHash)).banned) return [403, 'Вы заблокированы администратором'];
  if (q.action === 'photo') return [200, { photo: to.photo }];
  if (q.action === 'send') {
    if (to.queue.length >= 200) to.queue.shift();
    const message = { id: ++seq, from: info(me), text: cut(q.text, me.premium > Date.now() ? 4000 : 2000) };
    if (q.media) {
      const data = String(q.media), mid = crypto.randomUUID();
      if (!/^data:(audio|video)\/(webm|mp4|ogg|wav)[^,]*;base64,/.test(data) || data.length > 5000000) return [400, 'Запись слишком большая'];
      const key = 'macans:img:m' + mid;
      await save([[key, { users: [id, toId], data }]]);
      if (durable) await redis(['EXPIRE', key, 2592000]);   // записи хранятся 30 дней
      const circle = q.kind === 'circle';
      Object.assign(message, { media: mid, kind: circle ? 'circle' : 'voice', text: circle ? '⭕ Видеосообщение' : '🎤 Голосовое сообщение' });
    }
    to.queue.push(message);
    await record(id, toId, { id: message.id, text: message.text, media: message.media, kind: message.kind });
    push(toId, me.name, message.text);
    me.typing = null;
    return [200, { id: seq, media: message.media, kind: message.kind, text: message.text }];
  }
  if (q.action === 'gift') {
    const key = String(q.gift);
    if (!Object.hasOwn(GIFTS, key)) return [400, 'Нет такого подарка'];
    const gift = GIFTS[key], toHash = hashOf(to.token);
    if (toHash === myHash) return [400, 'Нельзя подарить самому себе'];
    const mine = await wallet(myHash), theirs = await wallet(toHash);
    if (mine.balance < gift.price) return [402, 'Не хватает Mac: нужно ' + gift.price + ', у вас ' + mine.balance];
    if (theirs.pending.length >= 200) return [429, 'У получателя слишком много непрочитанных'];
    // подарок лежит вместе с кошельком и не пропадёт, если сервер уснёт до того, как получатель зайдёт
    const minted = 'macans:minted:' + key, no = (Number(await load(minted)) || 0) + 1;
    const supply = Math.round(2000000 / gift.price) * 10;
    if (no > supply) return [409, 'Этот подарок раскуплен'];
    const message = { id: ++seq, from: info(me), text: 'Подарок: ' + gift.name, gift: key };
    const paid = changed(mine, -gift.price, 'Подарок «' + gift.name + '» для @' + to.user);
    const received = [{ gift: key, from: me.user, name: me.name, time: Date.now(), paid: gift.price, no }, ...(theirs.gifts || [])].slice(0, 300);
    await save([[minted, no], [walletKey(myHash), paid], [walletKey(toHash), { ...theirs, pending: [...theirs.pending, message], gifts: received }]]);
    await record(id, toId, { id: message.id, text: message.text, gift: key });
    push(toId, me.name, message.text);
    return [200, { balance: paid.balance, id: message.id }];
  }
  return [400, 'Неизвестный запрос'];
}

// запросы выполняются по очереди, чтобы одни и те же Mac нельзя было потратить дважды
let queue = Promise.resolve();
const inTurn = job => { const result = queue.then(job); queue = result.catch(() => {}); return result; };

// телефонная версия: файлы из папки public
const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.png': 'image/png', '.webmanifest': 'application/manifest+json', '.apk': 'application/vnd.android.package-archive' };
function serveWeb(req, res) {
  const url = req.url.split('?')[0];
  const name = url === '/' ? 'index.html' : path.basename(url);
  fs.readFile(path.join(__dirname, 'public', name), (err, data) => {
    if (err) return res.end('MESSENGER OK');
    res.writeHead(200, { 'Strict-Transport-Security': 'max-age=31536000', 'X-Content-Type-Options': 'nosniff', 'X-Frame-Options': 'DENY', 'Referrer-Policy': 'no-referrer',
      'Content-Security-Policy': "default-src 'self'; script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net/npm/jsqr@1.4.0/dist/jsQR.js; style-src 'self' 'unsafe-inline'; img-src 'self' data:; media-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'",
      ...(name.endsWith('.exe') || name.endsWith('.apk') ? { 'Content-Disposition': `attachment; filename="macans${path.extname(name)}"` } : {}),
      'Content-Type': TYPES[path.extname(name)] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
    res.end(data);
  });
}

// не больше 30 попыток входа, регистрации и QR-кодов с одного адреса за 5 минут; всего 600 запросов в минуту
const hits = new Map();
function limited(key, max, ms) {
  const now = Date.now();
  let h = hits.get(key);
  if (!h || h.until < now) {
    if (hits.size > 10000) for (const [k, v] of hits) if (v.until < now) hits.delete(k);
    hits.set(key, h = { n: 0, until: now + ms });
  }
  return ++h.n > max;
}
const ipOf = req => String(req.headers['cf-connecting-ip'] || req.headers['x-forwarded-for'] || req.socket.remoteAddress).split(',')[0].trim();
// браузер с чужого сайта обращаться к API не может; приложение для ПК заголовок Origin не присылает
const foreign = req => { try { return !!req.headers.origin && new URL(req.headers.origin).host !== req.headers.host; } catch (e) { return true; } };

const server = http.createServer((req, res) => {
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.setHeader('Strict-Transport-Security', 'max-age=31536000; includeSubDomains');
  res.setHeader('Cross-Origin-Opener-Policy', 'same-origin');
  res.setHeader('Cross-Origin-Resource-Policy', 'same-origin');
  res.setHeader('Permissions-Policy', 'camera=(self), microphone=(self), geolocation=(), payment=()');
  if (req.method === 'GET' || req.method === 'HEAD') return serveWeb(req, res);
  const refuse = (code, error) => { res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(JSON.stringify({ error })); };
  if (req.method !== 'POST') return refuse(405, 'Метод не поддерживается');
  if (foreign(req)) return refuse(403, 'Запрос с чужого сайта отклонён');
  const ip = ipOf(req);
  if (limited(ip, 600, 60000)) return refuse(429, 'Слишком много запросов, подождите минуту');
  res.setHeader('Cache-Control', 'no-store');
  const parts = []; let size = 0;
  req.on('data', d => { size += d.length; if (size > 5600000) req.destroy(); else parts.push(d); });
  req.on('end', async () => {
    let out, body;
    try { body = JSON.parse(Buffer.concat(parts).toString('utf8')); } catch (e) { out = [400, 'Ошибка запроса']; }
    if (!out && size > 100000 && !(body.action === 'story_post' || (body.action === 'send' && body.media) || (body.action === 'profile' && size < 500000))) out = [400, 'Слишком большой запрос'];
    if (!out && ['register', 'login', 'qr_new'].includes(body?.action) && limited(ip + ':auth', 30, 300000)) out = [429, 'Слишком много попыток. Подождите 5 минут'];
    if (!out) {
      try { out = await inTurn(() => handle(body)); }
      catch (e) { console.error(e); out = [503, 'Хранилище временно недоступно, попробуйте позже']; }
    }
    res.writeHead(out[0], { 'Content-Type': 'application/json; charset=utf-8' });
    res.end(JSON.stringify(out[0] === 200 ? out[1] : { error: out[1] }));
  });
});
server.requestTimeout = 30000;
server.headersTimeout = 15000;
server.listen(process.env.PORT || 3000, () => {
  if (!durable) console.warn('ВНИМАНИЕ: Upstash не настроен, балансы Mac пропадут при перезапуске на Render');
});
