// RobloxMulti Cloud Vault - Zero-Knowledge E2EE Cloudflare Worker + D1 Backend
// Never receives plaintext passwords, encryption keys, Roblox cookies, or vault secrets.
import { WEB_VAULT_HTML } from './webVaultHtml.js';

const USERNAME_RE = /^[a-zA-Z0-9._-]{3,32}$/;
const SERVER_PBKDF2_ITERATIONS = 100000; // Cloudflare Workers WebCrypto max supported iterations
const DEFAULT_CLIENT_KDF_ITERATIONS = 120000;
const MIN_CLIENT_KDF_ITERATIONS = 100000;
const MAX_CLIENT_KDF_ITERATIONS = 600000;
const MAX_VAULT_BYTES = 2 * 1024 * 1024; // 2 MB encrypted JSON limit
const MAX_LOGIN_ATTEMPTS = 10;
const RATE_WINDOW_SEC = 15 * 60;
const LOCKOUT_SEC = 5 * 60;

const enc = new TextEncoder();

function base64ToBytes(b64) {
  if (typeof b64 !== 'string' || b64.length === 0) return null;
  try {
    const bin = atob(b64);
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    return out;
  } catch {
    return null;
  }
}

function bytesToBase64(bytes) {
  let bin = '';
  const chunk = 0x8000;
  for (let i = 0; i < bytes.length; i += chunk) {
    bin += String.fromCharCode(...bytes.subarray(i, i + chunk));
  }
  return btoa(bin);
}

function bytesToHex(bytes) {
  let s = '';
  for (let i = 0; i < bytes.length; i++) {
    s += bytes[i].toString(16).padStart(2, '0');
  }
  return s;
}

function randomBytes(len) {
  const arr = new Uint8Array(len);
  crypto.getRandomValues(arr);
  return arr;
}

function constantTimeEqual(a, b) {
  if (!a || !b || a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) {
    diff |= a[i] ^ b[i];
  }
  return diff === 0;
}

async function sha256Bytes(dataBytes) {
  const digest = await crypto.subtle.digest('SHA-256', dataBytes);
  return new Uint8Array(digest);
}

async function sha256Hex(str) {
  const bytes = await sha256Bytes(enc.encode(str));
  return bytesToHex(bytes);
}

async function hashAuthProof(authProofB64, saltBytes) {
  const keyMat = await crypto.subtle.importKey(
    'raw',
    enc.encode(authProofB64),
    { name: 'PBKDF2' },
    false,
    ['deriveBits']
  );
  const bits = await crypto.subtle.deriveBits(
    { name: 'PBKDF2', salt: saltBytes, iterations: SERVER_PBKDF2_ITERATIONS, hash: 'SHA-256' },
    keyMat,
    256
  );
  return new Uint8Array(bits);
}

async function deriveFakeSalt(usernameLower, env) {
  const pepper = (env && env.FAKE_SALT_PEPPER) ? String(env.FAKE_SALT_PEPPER) : 'robloxmulti-vault-salt-v1';
  const digest = await sha256Bytes(enc.encode(pepper + ':' + usernameLower));
  return bytesToBase64(digest.subarray(0, 16));
}

function securityHeaders(isApi) {
  const h = {
    'X-Content-Type-Options': 'nosniff',
    'X-Frame-Options': 'DENY',
    'Referrer-Policy': 'no-referrer',
    'Strict-Transport-Security': 'max-age=31536000; includeSubDomains'
  };
  if (isApi) {
    h['Cache-Control'] = 'no-store';
    h['Content-Type'] = 'application/json; charset=utf-8';
  } else {
    h['Cache-Control'] = 'no-cache';
    h['Content-Type'] = 'text/html; charset=utf-8';
    h['Content-Security-Policy'] =
      "default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
  }
  return h;
}

function jsonResp(data, status = 200) {
  return new Response(JSON.stringify(data), {
    status,
    headers: securityHeaders(true)
  });
}

function errResp(message, status = 400, extra = null) {
  const body = { error: message };
  if (extra && typeof extra === 'object') Object.assign(body, extra);
  return jsonResp(body, status);
}

async function readJsonBody(request, maxBytes = 64 * 1024) {
  const contentLength = request.headers.get('content-length');
  if (contentLength && Number(contentLength) > maxBytes) {
    return { error: 'Payload too large', status: 413 };
  }
  const text = await request.text();
  if (enc.encode(text).length > maxBytes) {
    return { error: 'Payload too large', status: 413 };
  }
  if (!text.trim()) return { data: {} };
  try {
    const data = JSON.parse(text);
    if (!data || typeof data !== 'object' || Array.isArray(data)) {
      return { error: 'Invalid JSON object', status: 400 };
    }
    return { data };
  } catch {
    return { error: 'Invalid JSON syntax', status: 400 };
  }
}

function sanitizeDeviceName(name) {
  if (typeof name !== 'string') return 'Unknown Device';
  const cleaned = name.replace(/[\r\n\t]/g, ' ').trim();
  if (!cleaned) return 'Unknown Device';
  return cleaned.slice(0, 64);
}

function validateEnvelope(envelope) {
  if (!envelope || typeof envelope !== 'object' || Array.isArray(envelope)) {
    return 'Envelope must be a JSON object';
  }
  if (envelope.v !== 1 || envelope.alg !== 'A256CBC-HS256') {
    return 'Unsupported encryption envelope version or algorithm';
  }
  const iv = base64ToBytes(envelope.iv);
  const ct = base64ToBytes(envelope.ct);
  const mac = base64ToBytes(envelope.mac);
  if (!iv || iv.length !== 16) return 'Invalid IV (expected 16 bytes)';
  if (!ct || ct.length < 16 || ct.length % 16 !== 0) return 'Invalid ciphertext length';
  if (!mac || mac.length !== 32) return 'Invalid MAC (expected 32 bytes)';
  return null;
}

function getClientIp(request) {
  return (
    request.headers.get('CF-Connecting-IP') ||
    request.headers.get('X-Forwarded-For')?.split(',')[0]?.trim() ||
    'unknown'
  );
}

function sessionTtlDays(env) {
  const raw = env && env.SESSION_TTL_DAYS ? Number(env.SESSION_TTL_DAYS) : 30;
  if (!Number.isFinite(raw) || raw < 1) return 30;
  return Math.min(90, Math.floor(raw));
}

function isRegistrationAllowed(env) {
  if (!env || env.ALLOW_REGISTRATION === undefined || env.ALLOW_REGISTRATION === null) return true;
  return String(env.ALLOW_REGISTRATION).toLowerCase() !== 'false';
}

async function checkRateLimit(db, bucketKey) {
  const nowSec = Math.floor(Date.now() / 1000);
  const row = await db
    .prepare('SELECT attempts, window_start, locked_until FROM rate_limits WHERE bucket_key = ?')
    .bind(bucketKey)
    .first();
  if (!row) return { blocked: false, retryAfter: 0 };
  if (row.locked_until > nowSec) {
    return { blocked: true, retryAfter: row.locked_until - nowSec };
  }
  return { blocked: false, retryAfter: 0 };
}

async function recordFailedAttempt(db, bucketKey) {
  const nowSec = Math.floor(Date.now() / 1000);
  const row = await db
    .prepare('SELECT attempts, window_start, locked_until FROM rate_limits WHERE bucket_key = ?')
    .bind(bucketKey)
    .first();

  let attempts = 1;
  let windowStart = nowSec;
  let lockedUntil = 0;

  if (row && nowSec - row.window_start <= RATE_WINDOW_SEC) {
    attempts = row.attempts + 1;
    windowStart = row.window_start;
  }
  if (attempts >= MAX_LOGIN_ATTEMPTS) {
    lockedUntil = nowSec + LOCKOUT_SEC;
  }

  await db
    .prepare(
      'INSERT INTO rate_limits (bucket_key, attempts, window_start, locked_until) VALUES (?, ?, ?, ?) ' +
        'ON CONFLICT(bucket_key) DO UPDATE SET attempts = excluded.attempts, window_start = excluded.window_start, locked_until = excluded.locked_until'
    )
    .bind(bucketKey, attempts, windowStart, lockedUntil)
    .run();
}

async function clearRateLimit(db, bucketKey) {
  await db.prepare('DELETE FROM rate_limits WHERE bucket_key = ?').bind(bucketKey).run();
}

async function createSession(db, userId, deviceName, env) {
  const token = bytesToBase64(randomBytes(32)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  const tokenHash = await sha256Hex(token);
  const now = new Date();
  const expires = new Date(now.getTime() + sessionTtlDays(env) * 86400 * 1000);
  const nowIso = now.toISOString();
  const expiresIso = expires.toISOString();

  await db
    .prepare(
      'INSERT INTO sessions (token_hash, user_id, device_name, created_at, expires_at, last_seen_at) VALUES (?, ?, ?, ?, ?, ?)'
    )
    .bind(tokenHash, userId, sanitizeDeviceName(deviceName), nowIso, expiresIso, nowIso)
    .run();

  return { token, tokenHash, expiresAt: expiresIso };
}

async function authenticateRequest(request, db) {
  const auth = request.headers.get('Authorization') || '';
  if (!auth.startsWith('Bearer ')) return null;
  const token = auth.slice(7).trim();
  if (!token || token.length < 24 || token.length > 128) return null;

  const tokenHash = await sha256Hex(token);
  const row = await db
    .prepare(
      'SELECT s.token_hash, s.user_id, s.device_name, s.expires_at, u.username_lower, u.username_display, u.kdf_salt, u.kdf_iterations ' +
        'FROM sessions s INNER JOIN users u ON u.id = s.user_id WHERE s.token_hash = ?'
    )
    .bind(tokenHash)
    .first();

  if (!row) return null;
  const nowIso = new Date().toISOString();
  if (row.expires_at <= nowIso) {
    await db.prepare('DELETE FROM sessions WHERE token_hash = ?').bind(tokenHash).run();
    return null;
  }

  await db.prepare('UPDATE sessions SET last_seen_at = ? WHERE token_hash = ?').bind(nowIso, tokenHash).run();
  return {
    tokenHash: row.token_hash,
    userId: row.user_id,
    usernameLower: row.username_lower,
    username: row.username_display,
    kdfSalt: row.kdf_salt,
    kdfIterations: row.kdf_iterations,
    deviceName: row.device_name
  };
}

async function handleRegister(request, env) {
  if (!isRegistrationAllowed(env)) {
    return errResp('เซิร์ฟเวอร์นี้ปิดการสมัครสมาชิกใหม่ (ALLOW_REGISTRATION=false)', 403);
  }
  const parsed = await readJsonBody(request, 16 * 1024);
  if (parsed.error) return errResp(parsed.error, parsed.status);
  const body = parsed.data;

  const usernameDisplay = typeof body.username === 'string' ? body.username.trim() : '';
  if (!USERNAME_RE.test(usernameDisplay)) {
    return errResp('ชื่อผู้ใช้ต้องยาว 3–32 ตัวอักษร (ใช้ได้เฉพาะ a-z, A-Z, 0-9, ., _, -)', 400);
  }
  const usernameLower = usernameDisplay.toLowerCase();

  const kdfSaltBytes = base64ToBytes(body.kdfSalt);
  if (!kdfSaltBytes || kdfSaltBytes.length < 16 || kdfSaltBytes.length > 32) {
    return errResp('kdfSalt ไม่ถูกต้อง (ต้องเป็น Base64 16–32 ไบต์)', 400);
  }
  const kdfIterations = Number(body.kdfIterations);
  if (!Number.isInteger(kdfIterations) || kdfIterations < MIN_CLIENT_KDF_ITERATIONS || kdfIterations > MAX_CLIENT_KDF_ITERATIONS) {
    return errResp('kdfIterations ไม่ถูกต้อง', 400);
  }
  const authProofBytes = base64ToBytes(body.authProof);
  if (!authProofBytes || authProofBytes.length !== 32) {
    return errResp('authProof ไม่ถูกต้อง', 400);
  }

  const existing = await env.DB.prepare('SELECT id FROM users WHERE username_lower = ?').bind(usernameLower).first();
  if (existing) {
    return errResp('ชื่อผู้ใช้นี้ถูกใช้งานแล้ว กรุณาเลือกชื่ออื่นหรือเข้าสู่ระบบ', 409, { code: 'USERNAME_TAKEN' });
  }

  const userId = crypto.randomUUID();
  const authSalt = randomBytes(16);
  const authHash = await hashAuthProof(body.authProof, authSalt);
  const nowIso = new Date().toISOString();

  try {
    await env.DB.prepare(
      'INSERT INTO users (id, username_lower, username_display, kdf_salt, kdf_iterations, auth_salt, auth_hash, created_at, updated_at) ' +
        'VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)'
    )
      .bind(
        userId,
        usernameLower,
        usernameDisplay,
        body.kdfSalt,
        kdfIterations,
        bytesToBase64(authSalt),
        bytesToBase64(authHash),
        nowIso,
        nowIso
      )
      .run();
  } catch (e) {
    const msg = String(e && e.message ? e.message : e);
    if (msg.toLowerCase().includes('unique')) {
      return errResp('ชื่อผู้ใช้นี้ถูกใช้งานแล้ว', 409, { code: 'USERNAME_TAKEN' });
    }
    throw e;
  }

  const session = await createSession(env.DB, userId, body.deviceName, env);
  return jsonResp(
    {
      ok: true,
      token: session.token,
      expiresAt: session.expiresAt,
      username: usernameDisplay,
      kdfSalt: body.kdfSalt,
      kdfIterations,
      revision: 0,
      updatedAt: null
    },
    201
  );
}

async function handleAuthParams(request, env) {
  const parsed = await readJsonBody(request, 4 * 1024);
  if (parsed.error) return errResp(parsed.error, parsed.status);
  const username = typeof parsed.data.username === 'string' ? parsed.data.username.trim() : '';
  if (!USERNAME_RE.test(username)) {
    return errResp('รูปแบบชื่อผู้ใช้ไม่ถูกต้อง', 400);
  }
  const usernameLower = username.toLowerCase();
  const user = await env.DB.prepare('SELECT kdf_salt, kdf_iterations FROM users WHERE username_lower = ?')
    .bind(usernameLower)
    .first();

  if (user) {
    return jsonResp({
      kdfSalt: user.kdf_salt,
      kdfIterations: user.kdf_iterations
    });
  }
  // Return deterministic fake salt to prevent username enumeration
  const fakeSalt = await deriveFakeSalt(usernameLower, env);
  return jsonResp({
    kdfSalt: fakeSalt,
    kdfIterations: DEFAULT_CLIENT_KDF_ITERATIONS
  });
}

async function handleLogin(request, env) {
  const parsed = await readJsonBody(request, 16 * 1024);
  if (parsed.error) return errResp(parsed.error, parsed.status);
  const body = parsed.data;

  const username = typeof body.username === 'string' ? body.username.trim() : '';
  if (!USERNAME_RE.test(username)) {
    return errResp('ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง', 401);
  }
  const usernameLower = username.toLowerCase();
  const authProofBytes = base64ToBytes(body.authProof);
  if (!authProofBytes || authProofBytes.length !== 32) {
    return errResp('ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง', 401);
  }

  const bucketKey = 'login:' + getClientIp(request) + ':' + usernameLower;
  const rl = await checkRateLimit(env.DB, bucketKey);
  if (rl.blocked) {
    return errResp('ลองเข้าสู่ระบบผิดหลายครั้งเกินไป กรุณารอ ' + rl.retryAfter + ' วินาที', 429, {
      retryAfter: rl.retryAfter
    });
  }

  const user = await env.DB.prepare(
    'SELECT id, username_display, kdf_salt, kdf_iterations, auth_salt, auth_hash FROM users WHERE username_lower = ?'
  )
    .bind(usernameLower)
    .first();

  if (!user) {
    // Burn equivalent PBKDF2 time to keep timing consistent
    await hashAuthProof(body.authProof, randomBytes(16));
    await recordFailedAttempt(env.DB, bucketKey);
    return errResp('ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง', 401);
  }

  const storedSalt = base64ToBytes(user.auth_salt);
  const storedHash = base64ToBytes(user.auth_hash);
  const candidateHash = await hashAuthProof(body.authProof, storedSalt);
  if (!constantTimeEqual(candidateHash, storedHash)) {
    await recordFailedAttempt(env.DB, bucketKey);
    return errResp('ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง', 401);
  }

  await clearRateLimit(env.DB, bucketKey);
  const session = await createSession(env.DB, user.id, body.deviceName, env);
  const vault = await env.DB.prepare('SELECT revision, updated_at, device_name, size_bytes FROM vaults WHERE user_id = ?')
    .bind(user.id)
    .first();

  return jsonResp({
    ok: true,
    token: session.token,
    expiresAt: session.expiresAt,
    username: user.username_display,
    kdfSalt: user.kdf_salt,
    kdfIterations: user.kdf_iterations,
    revision: vault ? vault.revision : 0,
    updatedAt: vault ? vault.updated_at : null,
    lastDevice: vault ? vault.device_name : '',
    sizeBytes: vault ? vault.size_bytes : 0
  });
}

async function handleLogout(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return jsonResp({ ok: true });
  await env.DB.prepare('DELETE FROM sessions WHERE token_hash = ?').bind(auth.tokenHash).run();
  return jsonResp({ ok: true });
}

async function handleMe(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return errResp('เซสชันหมดอายุหรือยังไม่ได้เข้าสู่ระบบ', 401);

  const vault = await env.DB.prepare('SELECT revision, updated_at, device_name, size_bytes FROM vaults WHERE user_id = ?')
    .bind(auth.userId)
    .first();
  const sessionsRes = await env.DB.prepare(
    'SELECT COUNT(*) AS cnt FROM sessions WHERE user_id = ? AND expires_at > ?'
  )
    .bind(auth.userId, new Date().toISOString())
    .first();

  return jsonResp({
    ok: true,
    username: auth.username,
    kdfSalt: auth.kdfSalt,
    kdfIterations: auth.kdfIterations,
    revision: vault ? vault.revision : 0,
    updatedAt: vault ? vault.updated_at : null,
    lastDevice: vault ? vault.device_name : '',
    sizeBytes: vault ? vault.size_bytes : 0,
    activeSessions: sessionsRes ? Number(sessionsRes.cnt) : 1
  });
}

async function handleGetVault(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return errResp('เซสชันหมดอายุหรือยังไม่ได้เข้าสู่ระบบ', 401);

  const vault = await env.DB.prepare('SELECT revision, envelope_json, device_name, size_bytes, updated_at FROM vaults WHERE user_id = ?')
    .bind(auth.userId)
    .first();

  if (!vault) {
    return jsonResp({
      ok: true,
      exists: false,
      revision: 0,
      updatedAt: null,
      deviceName: '',
      sizeBytes: 0,
      envelope: null
    });
  }

  let envelope = null;
  try {
    envelope = JSON.parse(vault.envelope_json);
  } catch {
    return errResp('ข้อมูลที่เก็บไว้บนคลาวด์เสียหาย', 500);
  }

  return jsonResp({
    ok: true,
    exists: true,
    revision: vault.revision,
    updatedAt: vault.updated_at,
    deviceName: vault.device_name,
    sizeBytes: vault.size_bytes,
    envelope
  });
}

async function handlePutVault(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return errResp('เซสชันหมดอายุหรือยังไม่ได้เข้าสู่ระบบ', 401);

  const parsed = await readJsonBody(request, MAX_VAULT_BYTES + 8192);
  if (parsed.error) return errResp(parsed.error, parsed.status);
  const body = parsed.data;

  const envErr = validateEnvelope(body.envelope);
  if (envErr) return errResp(envErr, 400);

  const envelopeJson = JSON.stringify({
    v: 1,
    alg: 'A256CBC-HS256',
    iv: body.envelope.iv,
    ct: body.envelope.ct,
    mac: body.envelope.mac
  });
  const sizeBytes = enc.encode(envelopeJson).length;
  if (sizeBytes > MAX_VAULT_BYTES) {
    return errResp('ขนาดข้อมูลเกินขีดจำกัด 2 MB', 413);
  }

  const expectedRevision = typeof body.expectedRevision === 'number' ? Math.floor(body.expectedRevision) : 0;
  const force = body.force === true;
  const deviceName = sanitizeDeviceName(body.deviceName || auth.deviceName);
  const nowIso = new Date().toISOString();

  const existing = await env.DB.prepare('SELECT revision, updated_at, device_name FROM vaults WHERE user_id = ?')
    .bind(auth.userId)
    .first();

  const currentRev = existing ? existing.revision : 0;
  if (!force && expectedRevision !== currentRev) {
    return errResp('ข้อมูลบนคลาวด์ถูกอัปเดตจากอุปกรณ์อื่นแล้ว (Revision mismatch)', 409, {
      code: 'CONFLICT',
      revision: currentRev,
      updatedAt: existing ? existing.updated_at : null,
      deviceName: existing ? existing.device_name : ''
    });
  }

  const nextRev = currentRev + 1;
  if (!existing) {
    await env.DB.prepare(
      'INSERT INTO vaults (user_id, revision, envelope_json, device_name, size_bytes, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
    )
      .bind(auth.userId, nextRev, envelopeJson, deviceName, sizeBytes, nowIso)
      .run();
  } else {
    await env.DB.prepare(
      'UPDATE vaults SET revision = ?, envelope_json = ?, device_name = ?, size_bytes = ?, updated_at = ? WHERE user_id = ?'
    )
      .bind(nextRev, envelopeJson, deviceName, sizeBytes, nowIso, auth.userId)
      .run();
  }

  return jsonResp({
    ok: true,
    revision: nextRev,
    updatedAt: nowIso,
    deviceName,
    sizeBytes
  });
}

async function handleChangePassword(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return errResp('เซสชันหมดอายุหรือยังไม่ได้เข้าสู่ระบบ', 401);

  const parsed = await readJsonBody(request, MAX_VAULT_BYTES + 16384);
  if (parsed.error) return errResp(parsed.error, parsed.status);
  const body = parsed.data;

  const curProofBytes = base64ToBytes(body.currentAuthProof);
  const newProofBytes = base64ToBytes(body.newAuthProof);
  const newSaltBytes = base64ToBytes(body.newKdfSalt);
  const newIter = Number(body.newKdfIterations);

  if (!curProofBytes || curProofBytes.length !== 32) return errResp('รหัสผ่านปัจจุบันไม่ถูกต้อง', 400);
  if (!newProofBytes || newProofBytes.length !== 32) return errResp('รหัสผ่านใหม่ไม่ถูกต้อง', 400);
  if (!newSaltBytes || newSaltBytes.length < 16 || newSaltBytes.length > 32) return errResp('newKdfSalt ไม่ถูกต้อง', 400);
  if (!Number.isInteger(newIter) || newIter < MIN_CLIENT_KDF_ITERATIONS || newIter > MAX_CLIENT_KDF_ITERATIONS) {
    return errResp('newKdfIterations ไม่ถูกต้อง', 400);
  }

  const user = await env.DB.prepare('SELECT auth_salt, auth_hash FROM users WHERE id = ?').bind(auth.userId).first();
  if (!user) return errResp('ไม่พบบัญชีผู้ใช้', 404);

  const storedSalt = base64ToBytes(user.auth_salt);
  const storedHash = base64ToBytes(user.auth_hash);
  const checkHash = await hashAuthProof(body.currentAuthProof, storedSalt);
  if (!constantTimeEqual(checkHash, storedHash)) {
    return errResp('รหัสผ่านหลักเดิมไม่ถูกต้อง', 401);
  }

  const existingVault = await env.DB.prepare('SELECT revision FROM vaults WHERE user_id = ?').bind(auth.userId).first();
  const currentRev = existingVault ? existingVault.revision : 0;
  let nextRev = currentRev;
  let envelopeJson = null;
  let sizeBytes = 0;

  if (body.envelope) {
    const envErr = validateEnvelope(body.envelope);
    if (envErr) return errResp(envErr, 400);
    if (typeof body.expectedRevision === 'number' && Math.floor(body.expectedRevision) !== currentRev) {
      return errResp('กรุณาซิงก์ข้อมูลล่าสุดก่อนเปลี่ยนรหัสผ่านหลัก', 409, { code: 'CONFLICT', revision: currentRev });
    }
    envelopeJson = JSON.stringify({
      v: 1,
      alg: 'A256CBC-HS256',
      iv: body.envelope.iv,
      ct: body.envelope.ct,
      mac: body.envelope.mac
    });
    sizeBytes = enc.encode(envelopeJson).length;
    if (sizeBytes > MAX_VAULT_BYTES) return errResp('ขนาดข้อมูลเกิน 2 MB', 413);
    nextRev = currentRev + 1;
  } else if (existingVault) {
    return errResp('ต้องส่งข้อมูล Vault ที่เข้ารหัสด้วยรหัสผ่านใหม่พร้อมกัน', 400);
  }

  const newAuthSalt = randomBytes(16);
  const newAuthHash = await hashAuthProof(body.newAuthProof, newAuthSalt);
  const nowIso = new Date().toISOString();
  const deviceName = sanitizeDeviceName(body.deviceName || auth.deviceName);

  await env.DB.prepare(
    'UPDATE users SET kdf_salt = ?, kdf_iterations = ?, auth_salt = ?, auth_hash = ?, updated_at = ? WHERE id = ?'
  )
    .bind(body.newKdfSalt, newIter, bytesToBase64(newAuthSalt), bytesToBase64(newAuthHash), nowIso, auth.userId)
    .run();

  if (envelopeJson) {
    if (!existingVault) {
      await env.DB.prepare(
        'INSERT INTO vaults (user_id, revision, envelope_json, device_name, size_bytes, updated_at) VALUES (?, ?, ?, ?, ?, ?)'
      )
        .bind(auth.userId, nextRev, envelopeJson, deviceName, sizeBytes, nowIso)
        .run();
    } else {
      await env.DB.prepare(
        'UPDATE vaults SET revision = ?, envelope_json = ?, device_name = ?, size_bytes = ?, updated_at = ? WHERE user_id = ?'
      )
        .bind(nextRev, envelopeJson, deviceName, sizeBytes, nowIso, auth.userId)
        .run();
    }
  }

  // Revoke all other sessions on password change so old devices must re-authenticate
  await env.DB.prepare('DELETE FROM sessions WHERE user_id = ? AND token_hash != ?')
    .bind(auth.userId, auth.tokenHash)
    .run();

  return jsonResp({
    ok: true,
    revision: nextRev,
    updatedAt: nowIso,
    kdfSalt: body.newKdfSalt,
    kdfIterations: newIter
  });
}

async function handleRevokeOtherSessions(request, env) {
  const auth = await authenticateRequest(request, env.DB);
  if (!auth) return errResp('เซสชันหมดอายุหรือยังไม่ได้เข้าสู่ระบบ', 401);

  await env.DB.prepare('DELETE FROM sessions WHERE user_id = ? AND token_hash != ?')
    .bind(auth.userId, auth.tokenHash)
    .run();
  return jsonResp({ ok: true });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname;
    const method = request.method.toUpperCase();

    try {
      if (method === 'GET' && (path === '/' || path === '/index.html')) {
        return new Response(WEB_VAULT_HTML, {
          status: 200,
          headers: securityHeaders(false)
        });
      }

      if (method === 'GET' && path === '/api/health') {
        return jsonResp({
          ok: true,
          service: 'RobloxMulti Cloud Vault',
          version: '1.6.0',
          e2ee: 'PBKDF2-HMAC-SHA256 + A256CBC-HS256',
          registrationOpen: isRegistrationAllowed(env)
        });
      }

      if (!env || !env.DB) {
        return errResp('ยังไม่ได้เชื่อมฐานข้อมูล Cloudflare D1 (binding "DB")', 500);
      }

      if (method === 'POST' && path === '/api/auth/register') return await handleRegister(request, env);
      if (method === 'POST' && path === '/api/auth/params') return await handleAuthParams(request, env);
      if (method === 'POST' && path === '/api/auth/login') return await handleLogin(request, env);
      if (method === 'POST' && path === '/api/auth/logout') return await handleLogout(request, env);
      if (method === 'GET' && path === '/api/auth/me') return await handleMe(request, env);
      if (method === 'POST' && path === '/api/auth/change-password') return await handleChangePassword(request, env);
      if (method === 'POST' && path === '/api/auth/revoke-others') return await handleRevokeOtherSessions(request, env);
      if (method === 'GET' && path === '/api/vault') return await handleGetVault(request, env);
      if (method === 'PUT' && path === '/api/vault') return await handlePutVault(request, env);

      return errResp('Not Found', 404);
    } catch (err) {
      return errResp('เกิดข้อผิดพลาดภายในเซิร์ฟเวอร์', 500);
    }
  }
};
