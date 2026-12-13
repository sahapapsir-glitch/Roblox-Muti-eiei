// Automated test suite for RobloxMulti Cloud Vault (Cloudflare Worker + D1 + Web Crypto E2EE)
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import worker from '../src/index.js';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const te = new TextEncoder();
const td = new TextDecoder();

// Lightweight in-memory D1 mock supporting the exact SQL statements in src/index.js
class MockD1 {
  constructor() {
    this.users = new Map();       // id -> row
    this.sessions = new Map();    // token_hash -> row
    this.vaults = new Map();      // user_id -> row
    this.rateLimits = new Map();  // bucket_key -> row
  }

  prepare(sql) {
    const db = this;
    const norm = sql.replace(/\s+/g, ' ').trim();
    return {
      _args: [],
      bind(...args) { this._args = args; return this; },
      async first() { return db._exec(norm, this._args, 'first'); },
      async run() { return db._exec(norm, this._args, 'run'); }
    };
  }

  _exec(sql, args, mode) {
    // users
    if (sql.startsWith('SELECT id FROM users WHERE username_lower = ?')) {
      for (const u of this.users.values()) if (u.username_lower === args[0]) return { id: u.id };
      return null;
    }
    if (sql.startsWith('SELECT kdf_salt, kdf_iterations FROM users WHERE username_lower = ?')) {
      for (const u of this.users.values()) if (u.username_lower === args[0]) return { kdf_salt: u.kdf_salt, kdf_iterations: u.kdf_iterations };
      return null;
    }
    if (sql.startsWith('SELECT id, username_display, kdf_salt, kdf_iterations, auth_salt, auth_hash FROM users WHERE username_lower = ?')) {
      for (const u of this.users.values()) if (u.username_lower === args[0]) return { ...u };
      return null;
    }
    if (sql.startsWith('SELECT auth_salt, auth_hash FROM users WHERE id = ?')) {
      const u = this.users.get(args[0]);
      return u ? { auth_salt: u.auth_salt, auth_hash: u.auth_hash } : null;
    }
    if (sql.startsWith('INSERT INTO users ')) {
      const [id, username_lower, username_display, kdf_salt, kdf_iterations, auth_salt, auth_hash, created_at, updated_at] = args;
      for (const u of this.users.values()) {
        if (u.username_lower === username_lower) throw new Error('UNIQUE constraint failed: users.username_lower');
      }
      this.users.set(id, { id, username_lower, username_display, kdf_salt, kdf_iterations, auth_salt, auth_hash, created_at, updated_at });
      return { success: true };
    }
    if (sql.startsWith('UPDATE users SET kdf_salt = ?')) {
      const [kdf_salt, kdf_iterations, auth_salt, auth_hash, updated_at, id] = args;
      const u = this.users.get(id);
      if (u) Object.assign(u, { kdf_salt, kdf_iterations, auth_salt, auth_hash, updated_at });
      return { success: true };
    }

    // sessions
    if (sql.startsWith('INSERT INTO sessions ')) {
      const [token_hash, user_id, device_name, created_at, expires_at, last_seen_at] = args;
      this.sessions.set(token_hash, { token_hash, user_id, device_name, created_at, expires_at, last_seen_at });
      return { success: true };
    }
    if (sql.includes('FROM sessions s INNER JOIN users u ON u.id = s.user_id WHERE s.token_hash = ?')) {
      const s = this.sessions.get(args[0]);
      if (!s) return null;
      const u = this.users.get(s.user_id);
      if (!u) return null;
      return {
        token_hash: s.token_hash,
        user_id: s.user_id,
        device_name: s.device_name,
        expires_at: s.expires_at,
        username_lower: u.username_lower,
        username_display: u.username_display,
        kdf_salt: u.kdf_salt,
        kdf_iterations: u.kdf_iterations
      };
    }
    if (sql.startsWith('UPDATE sessions SET last_seen_at = ? WHERE token_hash = ?')) {
      const s = this.sessions.get(args[1]);
      if (s) s.last_seen_at = args[0];
      return { success: true };
    }
    if (sql.startsWith('DELETE FROM sessions WHERE token_hash = ?')) {
      this.sessions.delete(args[0]);
      return { success: true };
    }
    if (sql.startsWith('DELETE FROM sessions WHERE user_id = ? AND token_hash != ?')) {
      for (const [k, s] of this.sessions.entries()) {
        if (s.user_id === args[0] && k !== args[1]) this.sessions.delete(k);
      }
      return { success: true };
    }
    if (sql.startsWith('SELECT COUNT(*) AS cnt FROM sessions WHERE user_id = ? AND expires_at > ?')) {
      let cnt = 0;
      for (const s of this.sessions.values()) if (s.user_id === args[0] && s.expires_at > args[1]) cnt++;
      return { cnt };
    }

    // vaults
    if (sql.startsWith('SELECT revision, updated_at, device_name, size_bytes FROM vaults WHERE user_id = ?') ||
        sql.startsWith('SELECT revision, envelope_json, device_name, size_bytes, updated_at FROM vaults WHERE user_id = ?') ||
        sql.startsWith('SELECT revision, updated_at, device_name FROM vaults WHERE user_id = ?') ||
        sql.startsWith('SELECT revision FROM vaults WHERE user_id = ?')) {
      const v = this.vaults.get(args[0]);
      return v ? { ...v } : null;
    }
    if (sql.startsWith('INSERT INTO vaults ')) {
      const [user_id, revision, envelope_json, device_name, size_bytes, updated_at] = args;
      this.vaults.set(user_id, { user_id, revision, envelope_json, device_name, size_bytes, updated_at });
      return { success: true };
    }
    if (sql.startsWith('UPDATE vaults SET revision = ?')) {
      const [revision, envelope_json, device_name, size_bytes, updated_at, user_id] = args;
      this.vaults.set(user_id, { user_id, revision, envelope_json, device_name, size_bytes, updated_at });
      return { success: true };
    }

    // rate_limits
    if (sql.startsWith('SELECT attempts, window_start, locked_until FROM rate_limits WHERE bucket_key = ?')) {
      const r = this.rateLimits.get(args[0]);
      return r ? { ...r } : null;
    }
    if (sql.startsWith('INSERT INTO rate_limits ')) {
      const [bucket_key, attempts, window_start, locked_until] = args;
      this.rateLimits.set(bucket_key, { bucket_key, attempts, window_start, locked_until });
      return { success: true };
    }
    if (sql.startsWith('DELETE FROM rate_limits WHERE bucket_key = ?')) {
      this.rateLimits.delete(args[0]);
      return { success: true };
    }

    throw new Error('Unhandled SQL in MockD1: ' + sql);
  }
}

function bytesToB64(b) { return Buffer.from(b).toString('base64'); }
function b64ToBytes(s) { return new Uint8Array(Buffer.from(s, 'base64')); }

async function hmacSha256(keyBytes, msgBytes) {
  const k = await crypto.subtle.importKey('raw', keyBytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  return new Uint8Array(await crypto.subtle.sign('HMAC', k, msgBytes));
}

async function deriveKeys(username, password, kdfSaltB64, iterations = 120000) {
  const baseKey = await crypto.subtle.importKey('raw', te.encode(password), { name: 'PBKDF2' }, false, ['deriveBits']);
  const master = new Uint8Array(await crypto.subtle.deriveBits(
    { name: 'PBKDF2', salt: b64ToBytes(kdfSaltB64), iterations, hash: 'SHA-256' },
    baseKey,
    512
  ));
  const authProof = bytesToB64(await hmacSha256(master.subarray(0, 32), te.encode('robloxmulti-auth-v1:' + username.trim().toLowerCase())));
  const encKey = await hmacSha256(master.subarray(32, 64), te.encode('robloxmulti-enc-v1'));
  const macKey = await hmacSha256(master.subarray(32, 64), te.encode('robloxmulti-mac-v1'));
  return { authProof, encKey, macKey };
}

async function encryptVault(obj, encKey, macKey) {
  const iv = crypto.getRandomValues(new Uint8Array(16));
  const aesKey = await crypto.subtle.importKey('raw', encKey, { name: 'AES-CBC' }, false, ['encrypt']);
  const ct = new Uint8Array(await crypto.subtle.encrypt({ name: 'AES-CBC', iv }, aesKey, te.encode(JSON.stringify(obj))));
  const ivB64 = bytesToB64(iv);
  const ctB64 = bytesToB64(ct);
  const mac = bytesToB64(await hmacSha256(macKey, te.encode('v1|' + ivB64 + '|' + ctB64)));
  return { v: 1, alg: 'A256CBC-HS256', iv: ivB64, ct: ctB64, mac };
}

async function decryptVault(env, encKey, macKey) {
  const expected = bytesToB64(await hmacSha256(macKey, te.encode('v1|' + env.iv + '|' + env.ct)));
  assert.equal(env.mac, expected, 'MAC mismatch');
  const aesKey = await crypto.subtle.importKey('raw', encKey, { name: 'AES-CBC' }, false, ['decrypt']);
  const plain = new Uint8Array(await crypto.subtle.decrypt({ name: 'AES-CBC', iv: b64ToBytes(env.iv) }, aesKey, b64ToBytes(env.ct)));
  return JSON.parse(td.decode(plain));
}

async function req(env, method, urlPath, body, token) {
  const headers = { 'CF-Connecting-IP': '203.0.113.5' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (token) headers['Authorization'] = 'Bearer ' + token;
  const r = new Request('https://vault.example.workers.dev' + urlPath, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined
  });
  const res = await worker.fetch(r, env);
  const ct = res.headers.get('content-type') || '';
  const data = ct.includes('application/json') ? await res.json() : await res.text();
  return { status: res.status, headers: res.headers, data };
}

async function runTests() {
  const db = new MockD1();
  const env = { DB: db, ALLOW_REGISTRATION: 'true', SESSION_TTL_DAYS: '30' };

  // 1. Schema file exists and has all 4 tables
  const schema = fs.readFileSync(path.join(__dirname, '../schema.sql'), 'utf8');
  assert.match(schema, /CREATE TABLE IF NOT EXISTS users/);
  assert.match(schema, /CREATE TABLE IF NOT EXISTS sessions/);
  assert.match(schema, /CREATE TABLE IF NOT EXISTS vaults/);
  assert.match(schema, /CREATE TABLE IF NOT EXISTS rate_limits/);

  // 2. GET / serves Web Vault HTML with strict security headers
  const page = await req(env, 'GET', '/');
  assert.equal(page.status, 200);
  assert.match(page.data, /RobloxMulti Cloud Vault/);
  assert.equal(page.headers.get('x-frame-options'), 'DENY');
  assert.match(page.headers.get('content-security-policy'), /frame-ancestors 'none'/);

  // 3. Health check
  const health = await req(env, 'GET', '/api/health');
  assert.equal(health.status, 200);
  assert.equal(health.data.ok, true);

  // 4. Register
  const kdfSalt = bytesToB64(crypto.getRandomValues(new Uint8Array(16)));
  const keys = await deriveKeys('PlayerOne', 'SuperSecret#2026', kdfSalt, 120000);
  const reg = await req(env, 'POST', '/api/auth/register', {
    username: 'PlayerOne',
    kdfSalt,
    kdfIterations: 120000,
    authProof: keys.authProof,
    deviceName: 'Test PC 1'
  });
  assert.equal(reg.status, 201);
  assert.equal(reg.data.ok, true);
  assert.ok(reg.data.token.length >= 32);

  // Duplicate username rejected (case-insensitive)
  const dup = await req(env, 'POST', '/api/auth/register', {
    username: 'playerone',
    kdfSalt,
    kdfIterations: 120000,
    authProof: keys.authProof
  });
  assert.equal(dup.status, 409);

  // 5. Auth params anti-enumeration: unknown user gets deterministic fake salt
  const fake1 = await req(env, 'POST', '/api/auth/params', { username: 'nobody_here' });
  const fake2 = await req(env, 'POST', '/api/auth/params', { username: 'nobody_here' });
  assert.equal(fake1.status, 200);
  assert.equal(fake1.data.kdfSalt, fake2.data.kdfSalt);

  // Real user gets exact stored salt
  const realParams = await req(env, 'POST', '/api/auth/params', { username: 'playerone' });
  assert.equal(realParams.data.kdfSalt, kdfSalt);

  // 6. Wrong password fails, right password succeeds
  const badKeys = await deriveKeys('PlayerOne', 'WrongPassword99', kdfSalt, 120000);
  const badLogin = await req(env, 'POST', '/api/auth/login', {
    username: 'PlayerOne',
    authProof: badKeys.authProof
  });
  assert.equal(badLogin.status, 401);

  const login2 = await req(env, 'POST', '/api/auth/login', {
    username: 'playerone',
    authProof: keys.authProof,
    deviceName: 'Test PC 2'
  });
  assert.equal(login2.status, 200);
  const token1 = reg.data.token;
  const token2 = login2.data.token;

  // 7. PUT /api/vault + GET /api/vault roundtrip + server never sees plaintext
  const sampleVault = {
    schemaVersion: 1,
    updatedUtc: new Date().toISOString(),
    deviceName: 'Test PC 1',
    accounts: [{
      userId: 987654321,
      username: 'blox_farmer',
      displayName: 'Blox Farmer',
      cookie: '_|WARNING:-DO-NOT-SHARE-THIS|--TEST-COOKIE-XYZ',
      loginPassword: 'MyRobloxPassword!',
      email: 'farmer@example.com',
      twoFactorBackup: '1111-2222-3333',
      notes: 'เซิฟ VIP หลัก',
      tag: 'Main',
      checked: true
    }],
    presets: [{
      id: 'preset-1',
      name: 'Blox Fruits VIP',
      serverMode: 1,
      gameInput: 'https://www.roblox.com/share?code=abc123&type=Server',
      jobId: '',
      accountIds: [987654321]
    }],
    settings: { afkEnabled: true, afkIntervalMinutes: 14 }
  };

  const envelope1 = await encryptVault(sampleVault, keys.encKey, keys.macKey);
  const put1 = await req(env, 'PUT', '/api/vault', {
    expectedRevision: 0,
    deviceName: 'Test PC 1',
    envelope: envelope1
  }, token1);
  assert.equal(put1.status, 200);
  assert.equal(put1.data.revision, 1);

  // Verify database row contains zero plaintext secrets
  const storedRaw = [...db.vaults.values()][0].envelope_json;
  assert.equal(storedRaw.includes('TEST-COOKIE-XYZ'), false, 'Cookie must never appear in plaintext!');
  assert.equal(storedRaw.includes('MyRobloxPassword!'), false, 'Password must never appear in plaintext!');

  // 8. Optimistic concurrency conflict (PC 2 pushes stale expectedRevision=0)
  const conflict = await req(env, 'PUT', '/api/vault', {
    expectedRevision: 0,
    deviceName: 'Test PC 2',
    envelope: envelope1
  }, token2);
  assert.equal(conflict.status, 409);
  assert.equal(conflict.data.code, 'CONFLICT');
  assert.equal(conflict.data.revision, 1);

  // 9. PC 2 pulls and decrypts exact vault
  const get2 = await req(env, 'GET', '/api/vault', undefined, token2);
  assert.equal(get2.status, 200);
  assert.equal(get2.data.exists, true);
  assert.equal(get2.data.revision, 1);
  const decrypted = await decryptVault(get2.data.envelope, keys.encKey, keys.macKey);
  assert.equal(decrypted.accounts[0].loginPassword, 'MyRobloxPassword!');
  assert.equal(decrypted.accounts[0].notes, 'เซิฟ VIP หลัก');

  // 10. Change Master Password revokes other sessions (token2 invalidated, token1 works)
  const newSalt = bytesToB64(crypto.getRandomValues(new Uint8Array(16)));
  const newKeys = await deriveKeys('PlayerOne', 'BrandNewMaster#999', newSalt, 120000);
  const reEncrypted = await encryptVault(sampleVault, newKeys.encKey, newKeys.macKey);
  const chg = await req(env, 'POST', '/api/auth/change-password', {
    currentAuthProof: keys.authProof,
    newKdfSalt: newSalt,
    newKdfIterations: 120000,
    newAuthProof: newKeys.authProof,
    expectedRevision: 1,
    envelope: reEncrypted
  }, token1);
  assert.equal(chg.status, 200);
  assert.equal(chg.data.revision, 2);

  // Old session token2 must be revoked
  const revoked = await req(env, 'GET', '/api/auth/me', undefined, token2);
  assert.equal(revoked.status, 401);

  // Login with new password succeeds & decrypts rev 2
  const loginNew = await req(env, 'POST', '/api/auth/login', {
    username: 'PlayerOne',
    authProof: newKeys.authProof
  });
  assert.equal(loginNew.status, 200);
  const getNew = await req(env, 'GET', '/api/vault', undefined, loginNew.data.token);
  const decNew = await decryptVault(getNew.data.envelope, newKeys.encKey, newKeys.macKey);
  assert.equal(decNew.accounts[0].cookie, sampleVault.accounts[0].cookie);

  // 11. Registration closed when ALLOW_REGISTRATION=false
  const closedEnv = { ...env, ALLOW_REGISTRATION: 'false' };
  const blockedReg = await req(closedEnv, 'POST', '/api/auth/register', {
    username: 'intruder',
    kdfSalt,
    kdfIterations: 120000,
    authProof: keys.authProof
  });
  assert.equal(blockedReg.status, 403);

  // 12. Logout invalidates token
  const lo = await req(env, 'POST', '/api/auth/logout', {}, token1);
  assert.equal(lo.status, 200);
  const afterLo = await req(env, 'GET', '/api/auth/me', undefined, token1);
  assert.equal(afterLo.status, 401);

  console.log('ALL CLOUD WORKER & E2EE TESTS PASSED!');
}

runTests().catch((err) => {
  console.error(err);
  process.exit(1);
});
