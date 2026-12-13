// Built-in Zero-Knowledge E2EE Web Vault served by the Cloudflare Worker at GET /
// Uses identical PBKDF2-HMAC-SHA256 + AES-256-CBC + HMAC-SHA256 crypto as RobloxMulti.exe (C# 5).

export const WEB_VAULT_HTML = `<!DOCTYPE html>
<html lang="th">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>RobloxMulti Cloud Vault — คลังบัญชี &amp; รหัสผ่านเข้ารหัส E2EE</title>
<meta name="description" content="Zero-Knowledge End-to-End Encrypted Cloud Vault สำหรับเก็บบัญชี Roblox, รหัสผ่าน, เกมโปรด และตั้งค่า RobloxMulti ใช้งานได้ทุกที่">
<style>
  :root {
    --bg: #0d111a;
    --surface: #141a27;
    --surface-2: #1b2334;
    --surface-hover: #222c42;
    --border: rgba(255, 255, 255, 0.08);
    --border-strong: rgba(255, 255, 255, 0.14);
    --text: #eef2f9;
    --muted: #93a0b8;
    --accent: #3b82f6;
    --accent-hover: #2563eb;
    --success: #22c55e;
    --warning: #f59e0b;
    --danger: #ef4444;
    --danger-hover: #dc2626;
    --radius: 12px;
    --radius-sm: 8px;
    --font: 'Leelawadee UI', 'Segoe UI', system-ui, -apple-system, sans-serif;
    --mono: ui-monospace, 'Cascadia Mono', 'SFMono-Regular', Consolas, monospace;
  }
  * { box-sizing: border-box; }
  html, body {
    margin: 0;
    padding: 0;
    min-height: 100%;
    background: var(--bg);
    color: var(--text);
    font-family: var(--font);
    font-size: 14px;
    line-height: 1.5;
    -webkit-font-smoothing: antialiased;
  }
  button, input, textarea, select {
    font-family: inherit;
    font-size: 14px;
    color: inherit;
  }
  .hidden { display: none !important; }

  /* Layout */
  .shell {
    max-width: 1020px;
    margin: 0 auto;
    padding: 20px 18px 48px;
  }
  .topbar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 14px;
    padding: 14px 18px;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius);
    margin-bottom: 20px;
    flex-wrap: wrap;
  }
  .brand {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .brand-mark {
    width: 36px;
    height: 36px;
    border-radius: 9px;
    background: #1b2740;
    border: 1px solid var(--border-strong);
    display: grid;
    place-items: center;
    flex-shrink: 0;
  }
  .brand h1 {
    margin: 0;
    font-size: 17px;
    font-weight: 700;
    letter-spacing: -0.01em;
    line-height: 1.25;
  }
  .brand-sub {
    font-size: 12px;
    color: var(--muted);
  }
  .topbar-actions {
    display: flex;
    align-items: center;
    gap: 8px;
    flex-wrap: wrap;
  }
  .meta-text {
    font-size: 12.5px;
    color: var(--muted);
    margin-right: 4px;
  }
  .dirty-dot {
    display: inline-block;
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background: var(--warning);
    margin-right: 6px;
    vertical-align: middle;
  }

  /* Buttons */
  .btn {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: 6px;
    padding: 8px 14px;
    border-radius: var(--radius-sm);
    border: 1px solid var(--border-strong);
    background: var(--surface-2);
    color: var(--text);
    font-weight: 600;
    cursor: pointer;
    transition: background 0.14s ease, border-color 0.14s ease, transform 0.08s ease;
    white-space: nowrap;
  }
  .btn:hover:not(:disabled) { background: var(--surface-hover); }
  .btn:active:not(:disabled) { transform: translateY(1px); }
  .btn:disabled { opacity: 0.55; cursor: not-allowed; }
  .btn-primary {
    background: var(--accent);
    border-color: transparent;
    color: #fff;
  }
  .btn-primary:hover:not(:disabled) { background: var(--accent-hover); }
  .btn-danger {
    background: rgba(239, 68, 68, 0.14);
    border-color: rgba(239, 68, 68, 0.35);
    color: #fca5a5;
  }
  .btn-danger:hover:not(:disabled) { background: rgba(239, 68, 68, 0.25); }
  .btn-ghost {
    background: transparent;
    border-color: transparent;
    color: var(--muted);
  }
  .btn-ghost:hover:not(:disabled) { background: var(--surface-2); color: var(--text); }
  .btn-sm { padding: 5px 10px; font-size: 12.5px; }

  /* Auth Card */
  .auth-wrap {
    max-width: 440px;
    margin: 36px auto;
  }
  .card {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius);
    padding: 22px;
  }
  .segmented {
    display: grid;
    grid-template-columns: 1fr 1fr;
    background: var(--bg);
    padding: 4px;
    border-radius: 10px;
    border: 1px solid var(--border);
    margin-bottom: 18px;
  }
  .segmented button {
    border: 0;
    background: transparent;
    padding: 8px 10px;
    border-radius: 7px;
    font-weight: 600;
    color: var(--muted);
    cursor: pointer;
    transition: background 0.14s, color 0.14s;
  }
  .segmented button.active {
    background: var(--surface-2);
    color: var(--text);
  }
  .field { margin-bottom: 14px; }
  .field label {
    display: block;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--muted);
    margin-bottom: 5px;
  }
  .input, textarea.input, select.input {
    width: 100%;
    padding: 9px 12px;
    border-radius: var(--radius-sm);
    border: 1px solid var(--border-strong);
    background: var(--bg);
    color: var(--text);
    outline: none;
    transition: border-color 0.14s;
  }
  .input:focus { border-color: var(--accent); }
  textarea.input { min-height: 78px; resize: vertical; }
  .mono { font-family: var(--mono); font-size: 13px; }
  .note-box {
    margin-top: 14px;
    padding: 10px 12px;
    border-radius: var(--radius-sm);
    background: rgba(59, 130, 246, 0.08);
    border: 1px solid rgba(59, 130, 246, 0.22);
    color: #c7d9f8;
    font-size: 12.5px;
  }
  .alert-err {
    margin-bottom: 14px;
    padding: 10px 12px;
    border-radius: var(--radius-sm);
    background: rgba(239, 68, 68, 0.12);
    border: 1px solid rgba(239, 68, 68, 0.35);
    color: #fecaca;
    font-size: 13px;
  }

  /* Nav Tabs */
  .tabs {
    display: flex;
    gap: 6px;
    border-bottom: 1px solid var(--border);
    margin-bottom: 18px;
    overflow-x: auto;
  }
  .tab-btn {
    border: 0;
    border-bottom: 2px solid transparent;
    background: transparent;
    padding: 10px 14px;
    font-weight: 600;
    color: var(--muted);
    cursor: pointer;
    white-space: nowrap;
    transition: color 0.14s, border-color 0.14s;
  }
  .tab-btn:hover { color: var(--text); }
  .tab-btn.active {
    color: var(--text);
    border-bottom-color: var(--accent);
  }
  .tab-count {
    display: inline-block;
    margin-left: 6px;
    padding: 1px 7px;
    border-radius: 999px;
    background: var(--surface-2);
    font-size: 11.5px;
    color: var(--muted);
  }

  /* Toolbar & List */
  .toolbar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
    margin-bottom: 14px;
    flex-wrap: wrap;
  }
  .search-input {
    flex: 1 1 240px;
    max-width: 380px;
  }
  .grid-list {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(305px, 1fr));
    gap: 12px;
  }
  .item-card {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius);
    padding: 16px;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .item-head {
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: 8px;
  }
  .item-title {
    margin: 0;
    font-size: 15px;
    font-weight: 700;
    word-break: break-word;
  }
  .item-sub {
    font-size: 12.5px;
    color: var(--muted);
  }
  .badge {
    display: inline-block;
    padding: 2px 8px;
    border-radius: 6px;
    font-size: 11.5px;
    font-weight: 600;
    background: var(--surface-2);
    color: var(--muted);
    white-space: nowrap;
  }
  .badge-ok { background: rgba(34, 197, 94, 0.14); color: #86efac; }
  .badge-warn { background: rgba(245, 158, 11, 0.14); color: #fcd34d; }
  .badge-info { background: rgba(59, 130, 246, 0.16); color: #93c5fd; }

  .kv-list {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .kv-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding: 6px 9px;
    border-radius: 7px;
    background: var(--bg);
    border: 1px solid var(--border);
  }
  .kv-label {
    font-size: 11.5px;
    color: var(--muted);
    min-width: 68px;
    flex-shrink: 0;
  }
  .kv-val {
    flex: 1;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    font-size: 12.5px;
  }
  .kv-btns {
    display: flex;
    gap: 4px;
    flex-shrink: 0;
  }
  .icon-btn {
    border: 1px solid var(--border);
    background: var(--surface-2);
    color: var(--muted);
    padding: 3px 7px;
    border-radius: 6px;
    font-size: 11.5px;
    cursor: pointer;
  }
  .icon-btn:hover { color: var(--text); background: var(--surface-hover); }
  .item-notes {
    font-size: 12.5px;
    color: #c6d0e3;
    background: var(--bg);
    border: 1px solid var(--border);
    border-radius: 7px;
    padding: 7px 9px;
    white-space: pre-wrap;
    word-break: break-word;
  }
  .item-foot {
    display: flex;
    justify-content: flex-end;
    gap: 6px;
    margin-top: auto;
    padding-top: 4px;
  }
  .empty-state {
    text-align: center;
    padding: 40px 20px;
    background: var(--surface);
    border: 1px dashed var(--border-strong);
    border-radius: var(--radius);
    color: var(--muted);
  }

  /* Settings Grid */
  .settings-grid {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(300px, 1fr));
    gap: 14px;
  }
  .section-title {
    margin: 0 0 12px;
    font-size: 15px;
    font-weight: 700;
  }
  .summary-table {
    width: 100%;
    border-collapse: collapse;
    font-size: 13px;
  }
  .summary-table td {
    padding: 6px 0;
    border-bottom: 1px solid var(--border);
  }
  .summary-table td:last-child {
    text-align: right;
    color: var(--muted);
    font-family: var(--mono);
  }

  /* Modal */
  .modal-backdrop {
    position: fixed;
    inset: 0;
    background: rgba(5, 8, 15, 0.72);
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 16px;
    z-index: 50;
  }
  .modal {
    width: 100%;
    max-width: 500px;
    max-height: 90vh;
    overflow-y: auto;
    background: var(--surface);
    border: 1px solid var(--border-strong);
    border-radius: var(--radius);
    padding: 20px;
  }
  .modal h2 { margin: 0 0 14px; font-size: 16px; }
  .modal-actions {
    display: flex;
    justify-content: flex-end;
    gap: 8px;
    margin-top: 16px;
  }
  .row-2 {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 10px;
  }
  @media (max-width: 540px) {
    .row-2 { grid-template-columns: 1fr; }
    .topbar { padding: 12px 14px; }
  }

  /* Toast */
  .toast {
    position: fixed;
    right: 18px;
    bottom: 18px;
    padding: 10px 14px;
    border-radius: 9px;
    background: #1f2a40;
    border: 1px solid var(--border-strong);
    color: var(--text);
    font-size: 13px;
    font-weight: 600;
    box-shadow: 0 10px 28px rgba(0, 0, 0, 0.45);
    z-index: 90;
    opacity: 0;
    transform: translateY(8px);
    transition: opacity 0.16s ease, transform 0.16s ease;
    pointer-events: none;
  }
  .toast.show { opacity: 1; transform: translateY(0); }
</style>
</head>
<body>
<div class="shell">
  <header class="topbar">
    <div class="brand">
      <div class="brand-mark" aria-hidden="true">
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none">
          <rect x="3" y="3" width="10" height="10" rx="2" fill="#93a0b8"/>
          <rect x="11" y="11" width="10" height="10" rx="2" fill="#3b82f6"/>
        </svg>
      </div>
      <div>
        <h1>RobloxMulti Cloud Vault</h1>
        <div class="brand-sub">Zero-Knowledge E2EE &bull; ใช้บัญชี รหัสผ่าน และ Preset ได้ทุกที่</div>
      </div>
    </div>
    <div id="hdrActions" class="topbar-actions hidden">
      <span id="hdrMeta" class="meta-text"></span>
      <button id="btnPullCloud" class="btn btn-sm" type="button">ดึงล่าสุด</button>
      <button id="btnPushCloud" class="btn btn-primary btn-sm" type="button">บันทึกขึ้นคลาวด์</button>
      <button id="btnLogout" class="btn btn-ghost btn-sm" type="button">ออกจากระบบ</button>
    </div>
  </header>

  <!-- AUTH VIEW -->
  <main id="authView" class="auth-wrap">
    <section class="card">
      <div class="segmented" role="tablist">
        <button id="modeLoginBtn" class="active" type="button">เข้าสู่ระบบ</button>
        <button id="modeRegBtn" type="button">สมัครบัญชีใหม่</button>
      </div>
      <div id="authErr" class="alert-err hidden"></div>
      <form id="authForm">
        <div class="field">
          <label for="inpUser">ชื่อผู้ใช้ (Username)</label>
          <input id="inpUser" class="input" type="text" autocomplete="username" placeholder="เช่น myvault01 (3-32 ตัวอักษร)" required>
        </div>
        <div class="field">
          <label for="inpPass">รหัสผ่านหลัก (Master Password)</label>
          <input id="inpPass" class="input" type="password" autocomplete="current-password" placeholder="อย่างน้อย 8 ตัวอักษร" required>
        </div>
        <div id="confirmWrap" class="field hidden">
          <label for="inpPassConfirm">ยืนยันรหัสผ่านหลัก</label>
          <input id="inpPassConfirm" class="input" type="password" autocomplete="new-password" placeholder="พิมพ์รหัสผ่านหลักอีกครั้ง">
        </div>
        <button id="btnAuthSubmit" class="btn btn-primary" style="width:100%;padding:10px 14px;" type="submit">เข้าสู่ระบบและปลดล็อก Vault</button>
      </form>
      <div class="note-box">
        <strong>เข้ารหัสต้นทางถึงปลายทาง (AES-256 + HMAC-SHA256):</strong>
        รหัสผ่านหลักถูกใช้สร้างกุญแจบนเครื่องของคุณเท่านั้น เซิร์ฟเวอร์ไม่มีทางเห็นรหัสผ่านหรือ Cookie ที่เก็บไว้ — หากลืมรหัสผ่านหลักจะไม่สามารถกู้คืนข้อมูลได้
      </div>
    </section>
  </main>

  <!-- VAULT VIEW -->
  <main id="vaultView" class="hidden">
    <nav class="tabs" role="tablist">
      <button class="tab-btn active" data-tab="accounts" type="button">บัญชี Roblox &amp; รหัสผ่าน <span id="cntAccounts" class="tab-count">0</span></button>
      <button class="tab-btn" data-tab="presets" type="button">เกมโปรด (Presets) <span id="cntPresets" class="tab-count">0</span></button>
      <button class="tab-btn" data-tab="security" type="button">ตั้งค่า, สำรอง &amp; ความปลอดภัย</button>
    </nav>

    <!-- ACCOUNTS TAB -->
    <section id="tabAccounts">
      <div class="toolbar">
        <input id="txtSearchAcc" class="input search-input" type="search" placeholder="ค้นหาชื่อบัญชี, แท็ก, อีเมล หรือโน้ต...">
        <button id="btnAddAccount" class="btn btn-primary" type="button">+ เพิ่มบัญชี / รหัสผ่าน</button>
      </div>
      <div id="accountsGrid" class="grid-list"></div>
    </section>

    <!-- PRESETS TAB -->
    <section id="tabPresets" class="hidden">
      <div class="toolbar">
        <input id="txtSearchPreset" class="input search-input" type="search" placeholder="ค้นหาชื่อเกมโปรด หรือลิงก์...">
        <button id="btnAddPreset" class="btn btn-primary" type="button">+ เพิ่มเกมโปรด (Preset)</button>
      </div>
      <div id="presetsGrid" class="grid-list"></div>
    </section>

    <!-- SETTINGS & SECURITY TAB -->
    <section id="tabSecurity" class="hidden">
      <div class="settings-grid">
        <div class="card">
          <h2 class="section-title">สำรองและย้ายไฟล์ (.rmvault)</h2>
          <p class="item-sub" style="margin-top:0;">ไฟล์ <span class="mono">.rmvault</span> เข้ารหัสด้วยรหัสผ่านหลักเดียวกับแอป RobloxMulti สามารถนำไปเปิดใช้บนคอมพ์เครื่องอื่นได้แม้ไม่มีอินเทอร์เน็ต</p>
          <div style="display:flex;gap:8px;flex-wrap:wrap;margin-top:12px;">
            <button id="btnExportFile" class="btn" type="button">ส่งออกไฟล์ .rmvault</button>
            <button id="btnImportFile" class="btn" type="button">นำเข้าไฟล์ .rmvault</button>
            <input id="fileImportInput" type="file" accept=".rmvault,.json" class="hidden">
          </div>
          <hr style="border:0;border-top:1px solid var(--border);margin:18px 0;">
          <h2 class="section-title">การตั้งค่า RobloxMulti ที่ซิงก์ไว้</h2>
          <table id="settingsSummary" class="summary-table"></table>
        </div>

        <div class="card">
          <h2 class="section-title">เปลี่ยนรหัสผ่านหลัก (Master Password)</h2>
          <div class="field">
            <label for="inpCurPass">รหัสผ่านหลักปัจจุบัน</label>
            <input id="inpCurPass" class="input" type="password" autocomplete="current-password">
          </div>
          <div class="field">
            <label for="inpNewPass">รหัสผ่านหลักใหม่ (อย่างน้อย 8 ตัวอักษร)</label>
            <input id="inpNewPass" class="input" type="password" autocomplete="new-password">
          </div>
          <div class="field">
            <label for="inpNewPass2">ยืนยันรหัสผ่านหลักใหม่</label>
            <input id="inpNewPass2" class="input" type="password" autocomplete="new-password">
          </div>
          <button id="btnChangePass" class="btn btn-primary" type="button">บันทึกรหัสผ่านหลักใหม่</button>
          <hr style="border:0;border-top:1px solid var(--border);margin:18px 0;">
          <h2 class="section-title">จัดการเซสชันอุปกรณ์</h2>
          <p class="item-sub" style="margin-top:0;">สั่งออกจากระบบในคอมพิวเตอร์หรือเบราว์เซอร์เครื่องอื่นทั้งหมดทันที</p>
          <button id="btnRevokeOthers" class="btn btn-danger" type="button">ออกจากระบบทุกเครื่องอื่น</button>
        </div>
      </div>
    </section>
  </main>
</div>

<!-- ACCOUNT MODAL -->
<div id="accModal" class="modal-backdrop hidden" role="dialog" aria-modal="true">
  <div class="modal">
    <h2 id="accModalTitle">เพิ่มบัญชี / รหัสผ่าน</h2>
    <form id="accForm">
      <div class="row-2">
        <div class="field">
          <label for="mAccUser">Username *</label>
          <input id="mAccUser" class="input" required placeholder="ชื่อผู้ใช้ Roblox">
        </div>
        <div class="field">
          <label for="mAccDisplay">Display Name</label>
          <input id="mAccDisplay" class="input" placeholder="ชื่อแสดงผล">
        </div>
      </div>
      <div class="row-2">
        <div class="field">
          <label for="mAccPass">รหัสผ่าน (Password)</label>
          <input id="mAccPass" class="input mono" type="password" placeholder="เก็บแบบเข้ารหัส E2EE">
        </div>
        <div class="field">
          <label for="mAccEmail">อีเมลผูกบัญชี</label>
          <input id="mAccEmail" class="input" type="email" placeholder="name@example.com">
        </div>
      </div>
      <div class="row-2">
        <div class="field">
          <label for="mAccTag">กลุ่ม / แท็ก</label>
          <input id="mAccTag" class="input" placeholder="เช่น Main, Farm, VIP">
        </div>
        <div class="field">
          <label for="mAccUid">Roblox User ID (ไม่บังคับ)</label>
          <input id="mAccUid" class="input mono" type="number" min="0" placeholder="0">
        </div>
      </div>
      <div class="field">
        <label for="mAcc2fa">2FA Backup Code / รหัสกู้คืน</label>
        <input id="mAcc2fa" class="input mono" placeholder="เก็บไว้กันลืม">
      </div>
      <div class="field">
        <label for="mAccCookie">.ROBLOSECURITY Cookie (ไม่บังคับ — ใช้เปิดเกมทันทีใน RobloxMulti)</label>
        <input id="mAccCookie" class="input mono" type="password" placeholder="เว้นว่างได้หากต้องการเก็บแค่รหัสผ่าน">
      </div>
      <div class="field">
        <label for="mAccNotes">โน้ตเพิ่มเติม</label>
        <textarea id="mAccNotes" class="input" placeholder="รายละเอียดเพิ่มเติม เช่น ของในตัว, เซิฟประจำ"></textarea>
      </div>
      <div class="modal-actions">
        <button id="btnCancelAcc" class="btn" type="button">ยกเลิก</button>
        <button class="btn btn-primary" type="submit">บันทึก</button>
      </div>
    </form>
  </div>
</div>

<!-- PRESET MODAL -->
<div id="presetModal" class="modal-backdrop hidden" role="dialog" aria-modal="true">
  <div class="modal">
    <h2 id="presetModalTitle">เพิ่มเกมโปรด (Preset)</h2>
    <form id="presetForm">
      <div class="field">
        <label for="mPreName">ชื่อ Preset *</label>
        <input id="mPreName" class="input" required placeholder="เช่น Blox Fruits VIP">
      </div>
      <div class="row-2">
        <div class="field">
          <label for="mPreMode">โหมดเซิฟเวอร์</label>
          <select id="mPreMode" class="input">
            <option value="0">เซิฟปกติ (Normal)</option>
            <option value="1">เซิฟ VIP (Private Server)</option>
          </select>
        </div>
        <div class="field">
          <label for="mPreJob">Job ID / LinkCode (ไม่บังคับ)</label>
          <input id="mPreJob" class="input mono" placeholder="เว้นว่างได้">
        </div>
      </div>
      <div class="field">
        <label for="mPreInput">Place ID หรือ ลิงก์เกม / ลิงก์ VIP *</label>
        <input id="mPreInput" class="input mono" required placeholder="https://www.roblox.com/games/... หรือ ลิงก์แชร์ VIP">
      </div>
      <div class="modal-actions">
        <button id="btnCancelPreset" class="btn" type="button">ยกเลิก</button>
        <button class="btn btn-primary" type="submit">บันทึก</button>
      </div>
    </form>
  </div>
</div>

<div id="toast" class="toast" role="status" aria-live="polite"></div>

<script>
(function() {
  'use strict';

  const KDF_ITERATIONS = 120000;
  const te = new TextEncoder();
  const td = new TextDecoder();

  const state = {
    mode: 'login',
    token: null,
    username: '',
    kdfSalt: '',
    kdfIterations: KDF_ITERATIONS,
    keys: null, // { authProof, encKey, macKey }
    revision: 0,
    updatedAt: null,
    dirty: false,
    editingAccIdx: -1,
    editingPresetIdx: -1,
    vault: emptyVault()
  };

  function emptyVault() {
    return {
      schemaVersion: 1,
      updatedUtc: new Date().toISOString(),
      deviceName: 'Web Vault',
      accounts: [],
      presets: [],
      settings: null
    };
  }

  function $(id) { return document.getElementById(id); }

  let toastTimer = null;
  function showToast(msg) {
    const el = $('toast');
    el.textContent = msg;
    el.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove('show'), 2600);
  }

  function bytesToB64(bytes) {
    let bin = '';
    const chunk = 0x8000;
    for (let i = 0; i < bytes.length; i += chunk) {
      bin += String.fromCharCode(...bytes.subarray(i, i + chunk));
    }
    return btoa(bin);
  }

  function b64ToBytes(b64) {
    const bin = atob(b64);
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    return out;
  }

  function ctEqual(a, b) {
    if (!a || !b || a.length !== b.length) return false;
    let diff = 0;
    for (let i = 0; i < a.length; i++) diff |= a[i] ^ b[i];
    return diff === 0;
  }

  async function hmacSha256(keyBytes, msgBytes) {
    const key = await crypto.subtle.importKey('raw', keyBytes, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const sig = await crypto.subtle.sign('HMAC', key, msgBytes);
    return new Uint8Array(sig);
  }

  async function deriveKeys(username, password, kdfSaltB64, iterations) {
    const saltBytes = b64ToBytes(kdfSaltB64);
    const baseKey = await crypto.subtle.importKey('raw', te.encode(password), { name: 'PBKDF2' }, false, ['deriveBits']);
    const masterBits = await crypto.subtle.deriveBits(
      { name: 'PBKDF2', salt: saltBytes, iterations: iterations, hash: 'SHA-256' },
      baseKey,
      512
    );
    const master = new Uint8Array(masterBits);
    const authKey = master.subarray(0, 32);
    const vaultMaster = master.subarray(32, 64);

    const authProofBytes = await hmacSha256(authKey, te.encode('robloxmulti-auth-v1:' + username.trim().toLowerCase()));
    const encKey = await hmacSha256(vaultMaster, te.encode('robloxmulti-enc-v1'));
    const macKey = await hmacSha256(vaultMaster, te.encode('robloxmulti-mac-v1'));
    return {
      authProof: bytesToB64(authProofBytes),
      encKey,
      macKey
    };
  }

  async function encryptVault(vaultObj, encKey, macKey) {
    const plain = te.encode(JSON.stringify(vaultObj));
    const iv = new Uint8Array(16);
    crypto.getRandomValues(iv);
    const aesKey = await crypto.subtle.importKey('raw', encKey, { name: 'AES-CBC' }, false, ['encrypt']);
    const ctBuf = await crypto.subtle.encrypt({ name: 'AES-CBC', iv }, aesKey, plain);
    const ivB64 = bytesToB64(iv);
    const ctB64 = bytesToB64(new Uint8Array(ctBuf));
    const macBytes = await hmacSha256(macKey, te.encode('v1|' + ivB64 + '|' + ctB64));
    return { v: 1, alg: 'A256CBC-HS256', iv: ivB64, ct: ctB64, mac: bytesToB64(macBytes) };
  }

  async function decryptVault(envelope, encKey, macKey) {
    if (!envelope || envelope.v !== 1 || envelope.alg !== 'A256CBC-HS256') {
      throw new Error('รูปแบบข้อมูลเข้ารหัสไม่รองรับ');
    }
    const expectedMac = await hmacSha256(macKey, te.encode('v1|' + envelope.iv + '|' + envelope.ct));
    const actualMac = b64ToBytes(envelope.mac);
    if (!ctEqual(expectedMac, actualMac)) {
      throw new Error('รหัสผ่านหลักไม่ถูกต้อง หรือข้อมูลถูกแก้ไข');
    }
    const aesKey = await crypto.subtle.importKey('raw', encKey, { name: 'AES-CBC' }, false, ['decrypt']);
    const plainBuf = await crypto.subtle.decrypt(
      { name: 'AES-CBC', iv: b64ToBytes(envelope.iv) },
      aesKey,
      b64ToBytes(envelope.ct)
    );
    const parsed = JSON.parse(td.decode(plainBuf));
    if (!Array.isArray(parsed.accounts)) parsed.accounts = [];
    if (!Array.isArray(parsed.presets)) parsed.presets = [];
    return parsed;
  }

  async function api(method, path, body) {
    const headers = { 'Content-Type': 'application/json' };
    if (state.token) headers['Authorization'] = 'Bearer ' + state.token;
    const res = await fetch(path, {
      method,
      headers,
      body: body !== undefined ? JSON.stringify(body) : undefined
    });
    const data = await res.json().catch(() => ({}));
    return { ok: res.ok, status: res.status, data };
  }

  function showAuthError(msg) {
    const el = $('authErr');
    if (!msg) { el.classList.add('hidden'); el.textContent = ''; return; }
    el.textContent = msg;
    el.classList.remove('hidden');
  }

  function setAuthMode(mode) {
    state.mode = mode;
    showAuthError('');
    $('modeLoginBtn').classList.toggle('active', mode === 'login');
    $('modeRegBtn').classList.toggle('active', mode === 'register');
    $('confirmWrap').classList.toggle('hidden', mode !== 'register');
    $('btnAuthSubmit').textContent = mode === 'register' ? 'สร้างบัญชี Cloud Vault' : 'เข้าสู่ระบบและปลดล็อก Vault';
    $('inpPass').setAttribute('autocomplete', mode === 'register' ? 'new-password' : 'current-password');
  }

  $('modeLoginBtn').onclick = () => setAuthMode('login');
  $('modeRegBtn').onclick = () => setAuthMode('register');

  $('authForm').onsubmit = async (e) => {
    e.preventDefault();
    showAuthError('');
    const username = $('inpUser').value.trim();
    const password = $('inpPass').value;
    if (!/^[a-zA-Z0-9._-]{3,32}$/.test(username)) {
      return showAuthError('ชื่อผู้ใช้ต้องยาว 3–32 ตัวอักษร (a-z, A-Z, 0-9, ., _, -)');
    }
    if (password.length < 8) {
      return showAuthError('รหัสผ่านหลักต้องมีอย่างน้อย 8 ตัวอักษร');
    }
    if (state.mode === 'register' && password !== $('inpPassConfirm').value) {
      return showAuthError('รหัสผ่านหลักทั้งสองช่องไม่ตรงกัน');
    }

    const btn = $('btnAuthSubmit');
    btn.disabled = true;
    btn.textContent = 'กำลังเข้ารหัสและเชื่อมต่อ...';
    try {
      const deviceName = 'Web (' + (navigator.platform || 'Browser') + ')';
      if (state.mode === 'register') {
        const saltBytes = new Uint8Array(16);
        crypto.getRandomValues(saltBytes);
        const kdfSalt = bytesToB64(saltBytes);
        const keys = await deriveKeys(username, password, kdfSalt, KDF_ITERATIONS);
        const r = await api('POST', '/api/auth/register', {
          username, kdfSalt, kdfIterations: KDF_ITERATIONS, authProof: keys.authProof, deviceName
        });
        if (!r.ok) return showAuthError(r.data.error || 'สมัครสมาชิกไม่สำเร็จ');
        state.token = r.data.token;
        state.username = r.data.username;
        state.kdfSalt = r.data.kdfSalt;
        state.kdfIterations = r.data.kdfIterations;
        state.keys = keys;
        state.revision = 0;
        state.updatedAt = null;
        state.vault = emptyVault();
        state.dirty = false;
        enterVault();
        showToast('สร้างบัญชี Cloud Vault สำเร็จ!');
      } else {
        const pr = await api('POST', '/api/auth/params', { username });
        if (!pr.ok) return showAuthError(pr.data.error || 'ไม่สามารถเชื่อมต่อเซิร์ฟเวอร์ได้');
        const keys = await deriveKeys(username, password, pr.data.kdfSalt, pr.data.kdfIterations);
        const lr = await api('POST', '/api/auth/login', {
          username, authProof: keys.authProof, deviceName
        });
        if (!lr.ok) return showAuthError(lr.data.error || 'เข้าสู่ระบบไม่สำเร็จ');
        state.token = lr.data.token;
        state.username = lr.data.username;
        state.kdfSalt = lr.data.kdfSalt;
        state.kdfIterations = lr.data.kdfIterations;
        state.keys = keys;
        state.revision = lr.data.revision || 0;
        state.updatedAt = lr.data.updatedAt || null;
        await pullFromCloud(true);
        enterVault();
        showToast('ปลดล็อก Vault สำเร็จ');
      }
      $('inpPass').value = '';
      $('inpPassConfirm').value = '';
    } catch (err) {
      showAuthError(err && err.message ? err.message : 'เกิดข้อผิดพลาดในการเชื่อมต่อ');
    } finally {
      btn.disabled = false;
      setAuthMode(state.mode);
    }
  };

  function enterVault() {
    $('authView').classList.add('hidden');
    $('vaultView').classList.remove('hidden');
    $('hdrActions').classList.remove('hidden');
    renderAll();
  }

  function exitVault() {
    state.token = null;
    state.keys = null;
    state.vault = emptyVault();
    state.dirty = false;
    $('vaultView').classList.add('hidden');
    $('hdrActions').classList.add('hidden');
    $('authView').classList.remove('hidden');
  }

  async function pullFromCloud(silent) {
    const r = await api('GET', '/api/vault');
    if (!r.ok) {
      if (r.status === 401) { exitVault(); showAuthError('เซสชันหมดอายุ กรุณาเข้าสู่ระบบใหม่'); return; }
      throw new Error(r.data.error || 'ดึงข้อมูลไม่สำเร็จ');
    }
    state.revision = r.data.revision || 0;
    state.updatedAt = r.data.updatedAt || null;
    if (r.data.exists && r.data.envelope) {
      state.vault = await decryptVault(r.data.envelope, state.keys.encKey, state.keys.macKey);
    } else {
      state.vault = emptyVault();
    }
    state.dirty = false;
    renderAll();
    if (!silent) showToast('ดึงข้อมูลล่าสุดจากคลาวด์แล้ว (Rev #' + state.revision + ')');
  }

  async function pushToCloud(force) {
    state.vault.updatedUtc = new Date().toISOString();
    state.vault.deviceName = 'Web Vault';
    const envelope = await encryptVault(state.vault, state.keys.encKey, state.keys.macKey);
    const r = await api('PUT', '/api/vault', {
      expectedRevision: state.revision,
      deviceName: 'Web Vault',
      envelope,
      force: !!force
    });
    if (r.status === 409) {
      if (confirm('ข้อมูลบนคลาวด์ถูกอัปเดตจากอุปกรณ์อื่นแล้ว (Rev #' + (r.data.revision || '?') + ')\\nต้องการเขียนทับข้อมูลบนคลาวด์ด้วยหน้านี้หรือไม่? (กด Cancel แล้วกด "ดึงล่าสุด" เพื่อโหลดของใหม่ก่อน)')) {
        return await pushToCloud(true);
      }
      return;
    }
    if (!r.ok) throw new Error(r.data.error || 'บันทึกขึ้นคลาวด์ไม่สำเร็จ');
    state.revision = r.data.revision;
    state.updatedAt = r.data.updatedAt;
    state.dirty = false;
    renderHeaderMeta();
    showToast('บันทึกขึ้นคลาวด์เรียบร้อย (Rev #' + state.revision + ')');
  }

  $('btnPullCloud').onclick = async () => {
    if (state.dirty && !confirm('มีการแก้ไขที่ยังไม่บันทึกขึ้นคลาวด์ ต้องการดึงข้อมูลล่าสุดมาทับหรือไม่?')) return;
    try { await pullFromCloud(false); } catch (e) { showToast(e.message || 'ดึงข้อมูลไม่สำเร็จ'); }
  };

  $('btnPushCloud').onclick = async () => {
    $('btnPushCloud').disabled = true;
    try { await pushToCloud(false); } catch (e) { showToast(e.message || 'บันทึกไม่สำเร็จ'); }
    finally { $('btnPushCloud').disabled = false; }
  };

  $('btnLogout').onclick = async () => {
    if (state.dirty && !confirm('ยังไม่ได้บันทึกการแก้ไขขึ้นคลาวด์ ต้องการออกจากระบบหรือไม่?')) return;
    try { await api('POST', '/api/auth/logout'); } catch {}
    exitVault();
    showToast('ออกจากระบบแล้ว');
  };

  // Tabs
  document.querySelectorAll('.tab-btn').forEach((btn) => {
    btn.onclick = () => {
      document.querySelectorAll('.tab-btn').forEach((b) => b.classList.remove('active'));
      btn.classList.add('active');
      const t = btn.dataset.tab;
      $('tabAccounts').classList.toggle('hidden', t !== 'accounts');
      $('tabPresets').classList.toggle('hidden', t !== 'presets');
      $('tabSecurity').classList.toggle('hidden', t !== 'security');
    };
  });

  function renderHeaderMeta() {
    const el = $('hdrMeta');
    el.innerHTML = '';
    if (state.dirty) {
      const dot = document.createElement('span');
      dot.className = 'dirty-dot';
      el.appendChild(dot);
    }
    const label = state.username + ' • Rev #' + state.revision + (state.dirty ? ' (ยังไม่บันทึก)' : '');
    el.appendChild(document.createTextNode(label));
  }

  async function copyText(val, label) {
    try {
      await navigator.clipboard.writeText(val);
      showToast('คัดลอก ' + label + ' แล้ว');
    } catch {
      showToast('ไม่สามารถคัดลอกได้ (เบราว์เซอร์ไม่อนุญาต)');
    }
  }

  function makeKvRow(label, value, isSecret) {
    const row = document.createElement('div');
    row.className = 'kv-row';
    const lbl = document.createElement('span');
    lbl.className = 'kv-label';
    lbl.textContent = label;

    const val = document.createElement('span');
    val.className = 'kv-val mono';
    let revealed = !isSecret;
    val.textContent = revealed ? value : '••••••••••••';

    const btns = document.createElement('div');
    btns.className = 'kv-btns';

    if (isSecret) {
      const eye = document.createElement('button');
      eye.type = 'button';
      eye.className = 'icon-btn';
      eye.textContent = 'ดู';
      eye.onclick = () => {
        revealed = !revealed;
        val.textContent = revealed ? value : '••••••••••••';
        eye.textContent = revealed ? 'ซ่อน' : 'ดู';
      };
      btns.appendChild(eye);
    }

    const cp = document.createElement('button');
    cp.type = 'button';
    cp.className = 'icon-btn';
    cp.textContent = 'คัดลอก';
    cp.onclick = () => copyText(value, label);
    btns.appendChild(cp);

    row.appendChild(lbl);
    row.appendChild(val);
    row.appendChild(btns);
    return row;
  }

  function renderAccounts() {
    const q = $('txtSearchAcc').value.trim().toLowerCase();
    const list = state.vault.accounts || [];
    $('cntAccounts').textContent = String(list.length);
    const grid = $('accountsGrid');
    grid.innerHTML = '';

    const filtered = list
      .map((acc, idx) => ({ acc, idx }))
      .filter(({ acc }) => {
        if (!q) return true;
        const hay = [acc.username, acc.displayName, acc.email, acc.tag, acc.notes].join(' ').toLowerCase();
        return hay.includes(q);
      });

    if (filtered.length === 0) {
      const empty = document.createElement('div');
      empty.className = 'empty-state';
      empty.style.gridColumn = '1 / -1';
      empty.textContent = list.length === 0
        ? 'ยังไม่มีบัญชีที่บันทึกไว้ — กด "+ เพิ่มบัญชี / รหัสผ่าน" หรือซิงก์จากแอป RobloxMulti บน Windows'
        : 'ไม่พบบัญชีที่ตรงกับคำค้นหา';
      grid.appendChild(empty);
      return;
    }

    filtered.forEach(({ acc, idx }) => {
      const card = document.createElement('article');
      card.className = 'item-card';

      const head = document.createElement('div');
      head.className = 'item-head';
      const titleBox = document.createElement('div');
      const h = document.createElement('h3');
      h.className = 'item-title';
      h.textContent = acc.displayName || acc.username || ('ID: ' + (acc.userId || 0));
      const sub = document.createElement('div');
      sub.className = 'item-sub';
      sub.textContent = (acc.username ? '@' + acc.username : '') + (acc.userId > 0 ? ' • ID ' + acc.userId : '');
      titleBox.appendChild(h);
      titleBox.appendChild(sub);

      const badges = document.createElement('div');
      badges.style.display = 'flex';
      badges.style.gap = '4px';
      badges.style.flexWrap = 'wrap';
      if (acc.tag) {
        const tb = document.createElement('span');
        tb.className = 'badge badge-info';
        tb.textContent = acc.tag;
        badges.appendChild(tb);
      }
      const cb = document.createElement('span');
      const hasCookie = !!(acc.cookie && acc.cookie.trim());
      cb.className = 'badge ' + (hasCookie ? 'badge-ok' : 'badge-warn');
      cb.textContent = hasCookie ? 'มี Cookie' : 'เฉพาะรหัสผ่าน';
      badges.appendChild(cb);

      head.appendChild(titleBox);
      head.appendChild(badges);
      card.appendChild(head);

      const kv = document.createElement('div');
      kv.className = 'kv-list';
      if (acc.username) kv.appendChild(makeKvRow('Username', acc.username, false));
      if (acc.loginPassword) kv.appendChild(makeKvRow('Password', acc.loginPassword, true));
      if (acc.email) kv.appendChild(makeKvRow('Email', acc.email, false));
      if (acc.twoFactorBackup) kv.appendChild(makeKvRow('2FA Code', acc.twoFactorBackup, true));
      if (hasCookie) kv.appendChild(makeKvRow('Cookie', acc.cookie, true));
      card.appendChild(kv);

      if (acc.notes) {
        const n = document.createElement('div');
        n.className = 'item-notes';
        n.textContent = acc.notes;
        card.appendChild(n);
      }

      const foot = document.createElement('div');
      foot.className = 'item-foot';
      const bEdit = document.createElement('button');
      bEdit.type = 'button';
      bEdit.className = 'btn btn-sm';
      bEdit.textContent = 'แก้ไข';
      bEdit.onclick = () => openAccModal(idx);

      const bDel = document.createElement('button');
      bDel.type = 'button';
      bDel.className = 'btn btn-danger btn-sm';
      bDel.textContent = 'ลบ';
      bDel.onclick = () => {
        if (!confirm('ลบบัญชี "' + (acc.username || acc.displayName || 'นี้') + '" ออกจาก Vault?')) return;
        state.vault.accounts.splice(idx, 1);
        state.dirty = true;
        renderAll();
      };
      foot.appendChild(bEdit);
      foot.appendChild(bDel);
      card.appendChild(foot);
      grid.appendChild(card);
    });
  }

  function renderPresets() {
    const q = $('txtSearchPreset').value.trim().toLowerCase();
    const list = state.vault.presets || [];
    $('cntPresets').textContent = String(list.length);
    const grid = $('presetsGrid');
    grid.innerHTML = '';

    const filtered = list
      .map((p, idx) => ({ p, idx }))
      .filter(({ p }) => !q || (p.name + ' ' + p.gameInput + ' ' + (p.jobId || '')).toLowerCase().includes(q));

    if (filtered.length === 0) {
      const empty = document.createElement('div');
      empty.className = 'empty-state';
      empty.style.gridColumn = '1 / -1';
      empty.textContent = list.length === 0 ? 'ยังไม่มีเกมโปรด (Preset) ที่บันทึกไว้' : 'ไม่พบ Preset ที่ตรงกับคำค้นหา';
      grid.appendChild(empty);
      return;
    }

    filtered.forEach(({ p, idx }) => {
      const card = document.createElement('article');
      card.className = 'item-card';

      const head = document.createElement('div');
      head.className = 'item-head';
      const title = document.createElement('h3');
      title.className = 'item-title';
      title.textContent = p.name || 'Preset';
      const badge = document.createElement('span');
      badge.className = 'badge ' + (p.serverMode === 1 ? 'badge-info' : '');
      badge.textContent = p.serverMode === 1 ? 'VIP Server' : 'Normal';
      head.appendChild(title);
      head.appendChild(badge);
      card.appendChild(head);

      const kv = document.createElement('div');
      kv.className = 'kv-list';
      if (p.gameInput) kv.appendChild(makeKvRow('ลิงก์/ID', p.gameInput, false));
      if (p.jobId) kv.appendChild(makeKvRow('Job/Code', p.jobId, false));
      card.appendChild(kv);

      const sub = document.createElement('div');
      sub.className = 'item-sub';
      const nAcc = Array.isArray(p.accountIds) ? p.accountIds.length : 0;
      sub.textContent = nAcc > 0 ? ('ผูกไว้ ' + nAcc + ' บัญชี') : 'ใช้บัญชีที่ติ๊กอยู่ปัจจุบัน';
      card.appendChild(sub);

      const foot = document.createElement('div');
      foot.className = 'item-foot';
      const bEdit = document.createElement('button');
      bEdit.type = 'button';
      bEdit.className = 'btn btn-sm';
      bEdit.textContent = 'แก้ไข';
      bEdit.onclick = () => openPresetModal(idx);

      const bDel = document.createElement('button');
      bDel.type = 'button';
      bDel.className = 'btn btn-danger btn-sm';
      bDel.textContent = 'ลบ';
      bDel.onclick = () => {
        if (!confirm('ลบ Preset "' + (p.name || '') + '"?')) return;
        state.vault.presets.splice(idx, 1);
        state.dirty = true;
        renderAll();
      };
      foot.appendChild(bEdit);
      foot.appendChild(bDel);
      card.appendChild(foot);
      grid.appendChild(card);
    });
  }

  function renderSettingsSummary() {
    const tbl = $('settingsSummary');
    tbl.innerHTML = '';
    const s = state.vault.settings;
    if (!s) {
      const tr = document.createElement('tr');
      const td1 = document.createElement('td');
      td1.colSpan = 2;
      td1.style.color = 'var(--muted)';
      td1.textContent = 'ยังไม่มีค่าตั้งค่าจากแอป RobloxMulti ซิงก์ขึ้นมา';
      tr.appendChild(td1);
      tbl.appendChild(tr);
      return;
    }
    const rows = [
      ['Anti-AFK', (s.afkEnabled ? 'เปิด' : 'ปิด') + ' (' + (s.afkIntervalMinutes || 14) + ' นาที)'],
      ['Auto-Rejoin', s.autoRejoin ? 'เปิด' : 'ปิด'],
      ['RAM Mode', 'Mode #' + (s.ramMode !== undefined ? s.ramMode : 4)],
      ['Resource Saver', s.resourceSaverEnabled ? 'เปิด' : 'ปิด'],
      ['จัดหน้าต่างอัตโนมัติ', s.autoArrangeAfterLaunch ? 'เปิด' : 'ปิด'],
      ['เปลี่ยนชื่อหน้าต่างตามบัญชี', s.renameWindowsToAccount !== false ? 'เปิด' : 'ปิด']
    ];
    rows.forEach(([k, v]) => {
      const tr = document.createElement('tr');
      const c1 = document.createElement('td'); c1.textContent = k;
      const c2 = document.createElement('td'); c2.textContent = v;
      tr.appendChild(c1); tr.appendChild(c2);
      tbl.appendChild(tr);
    });
  }

  function renderAll() {
    renderHeaderMeta();
    renderAccounts();
    renderPresets();
    renderSettingsSummary();
  }

  $('txtSearchAcc').oninput = renderAccounts;
  $('txtSearchPreset').oninput = renderPresets;

  // Account Modal
  function openAccModal(idx) {
    state.editingAccIdx = idx;
    const isEdit = idx >= 0;
    const a = isEdit ? state.vault.accounts[idx] : {};
    $('accModalTitle').textContent = isEdit ? 'แก้ไขบัญชี / รหัสผ่าน' : 'เพิ่มบัญชี / รหัสผ่าน';
    $('mAccUser').value = a.username || '';
    $('mAccDisplay').value = a.displayName || '';
    $('mAccPass').value = a.loginPassword || '';
    $('mAccEmail').value = a.email || '';
    $('mAccTag').value = a.tag || '';
    $('mAccUid').value = a.userId || 0;
    $('mAcc2fa').value = a.twoFactorBackup || '';
    $('mAccCookie').value = a.cookie || '';
    $('mAccNotes').value = a.notes || '';
    $('accModal').classList.remove('hidden');
    $('mAccUser').focus();
  }

  $('btnAddAccount').onclick = () => openAccModal(-1);
  $('btnCancelAcc').onclick = () => $('accModal').classList.add('hidden');
  $('accForm').onsubmit = (e) => {
    e.preventDefault();
    const prev = state.editingAccIdx >= 0 ? state.vault.accounts[state.editingAccIdx] : {};
    const entry = {
      userId: Number($('mAccUid').value) || 0,
      username: $('mAccUser').value.trim(),
      displayName: $('mAccDisplay').value.trim() || $('mAccUser').value.trim(),
      cookie: $('mAccCookie').value.trim(),
      checked: prev.checked !== undefined ? !!prev.checked : true,
      addedUtcTicks: prev.addedUtcTicks || 0,
      lastValidatedUtcTicks: prev.lastValidatedUtcTicks || 0,
      loginPassword: $('mAccPass').value,
      email: $('mAccEmail').value.trim(),
      twoFactorBackup: $('mAcc2fa').value.trim(),
      notes: $('mAccNotes').value.trim(),
      tag: $('mAccTag').value.trim()
    };
    if (state.editingAccIdx >= 0) state.vault.accounts[state.editingAccIdx] = entry;
    else state.vault.accounts.push(entry);
    state.dirty = true;
    $('accModal').classList.add('hidden');
    renderAll();
    showToast('บันทึกในหน้านี้แล้ว — กด "บันทึกขึ้นคลาวด์" เพื่อซิงก์');
  };

  // Preset Modal
  function openPresetModal(idx) {
    state.editingPresetIdx = idx;
    const isEdit = idx >= 0;
    const p = isEdit ? state.vault.presets[idx] : {};
    $('presetModalTitle').textContent = isEdit ? 'แก้ไขเกมโปรด (Preset)' : 'เพิ่มเกมโปรด (Preset)';
    $('mPreName').value = p.name || '';
    $('mPreMode').value = String(p.serverMode === 1 ? 1 : 0);
    $('mPreJob').value = p.jobId || '';
    $('mPreInput').value = p.gameInput || '';
    $('presetModal').classList.remove('hidden');
    $('mPreName').focus();
  }

  $('btnAddPreset').onclick = () => openPresetModal(-1);
  $('btnCancelPreset').onclick = () => $('presetModal').classList.add('hidden');
  $('presetForm').onsubmit = (e) => {
    e.preventDefault();
    const prev = state.editingPresetIdx >= 0 ? state.vault.presets[state.editingPresetIdx] : {};
    const nowIso = new Date().toISOString();
    const entry = {
      id: prev.id || (crypto.randomUUID ? crypto.randomUUID() : String(Date.now())),
      name: $('mPreName').value.trim(),
      serverMode: Number($('mPreMode').value) === 1 ? 1 : 0,
      gameInput: $('mPreInput').value.trim(),
      jobId: $('mPreJob').value.trim(),
      accountIds: Array.isArray(prev.accountIds) ? prev.accountIds : [],
      createdUtc: prev.createdUtc || nowIso,
      lastUsedUtc: nowIso
    };
    if (state.editingPresetIdx >= 0) state.vault.presets[state.editingPresetIdx] = entry;
    else state.vault.presets.push(entry);
    state.dirty = true;
    $('presetModal').classList.add('hidden');
    renderAll();
    showToast('บันทึก Preset แล้ว — กด "บันทึกขึ้นคลาวด์" เพื่อซิงก์');
  };

  // Export / Import .rmvault
  $('btnExportFile').onclick = async () => {
    try {
      const env = await encryptVault(state.vault, state.keys.encKey, state.keys.macKey);
      const bundle = {
        format: 'RobloxMultiVault',
        version: 1,
        exportedUtc: new Date().toISOString(),
        kdf: 'PBKDF2-HMAC-SHA256',
        kdfIterations: state.kdfIterations,
        kdfSalt: state.kdfSalt,
        envelope: env
      };
      const blob = new Blob([JSON.stringify(bundle, null, 2)], { type: 'application/json' });
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = 'robloxmulti-' + state.username + '.rmvault';
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 5000);
      showToast('ส่งออกไฟล์ .rmvault เรียบร้อย');
    } catch (e) {
      showToast('ส่งออกไม่สำเร็จ: ' + e.message);
    }
  };

  $('btnImportFile').onclick = () => $('fileImportInput').click();
  $('fileImportInput').onchange = async (e) => {
    const file = e.target.files && e.target.files[0];
    e.target.value = '';
    if (!file) return;
    try {
      const text = await file.text();
      const bundle = JSON.parse(text);
      if (bundle.format !== 'RobloxMultiVault' || !bundle.envelope || !bundle.kdfSalt) {
        throw new Error('ไม่ใช่ไฟล์ .rmvault ที่ถูกต้อง');
      }
      const pass = prompt('กรอกรหัสผ่านหลักของไฟล์ .rmvault นี้เพื่อถอดรหัส:');
      if (!pass) return;
      const keys = await deriveKeys('', pass, bundle.kdfSalt, bundle.kdfIterations || KDF_ITERATIONS);
      const imported = await decryptVault(bundle.envelope, keys.encKey, keys.macKey);
      state.vault = imported;
      state.dirty = true;
      renderAll();
      showToast('นำเข้าข้อมูลสำเร็จ — กด "บันทึกขึ้นคลาวด์" เพื่อซิงก์');
    } catch (err) {
      showToast('นำเข้าไม่สำเร็จ: ' + (err.message || 'รหัสผ่านผิดหรือไฟล์เสีย'));
    }
  };

  // Change Master Password
  $('btnChangePass').onclick = async () => {
    const cur = $('inpCurPass').value;
    const nw = $('inpNewPass').value;
    const nw2 = $('inpNewPass2').value;
    if (!cur || nw.length < 8) return showToast('รหัสผ่านใหม่ต้องมีอย่างน้อย 8 ตัวอักษร');
    if (nw !== nw2) return showToast('รหัสผ่านใหม่ทั้งสองช่องไม่ตรงกัน');

    $('btnChangePass').disabled = true;
    try {
      const curKeys = await deriveKeys(state.username, cur, state.kdfSalt, state.kdfIterations);
      const newSaltBytes = new Uint8Array(16);
      crypto.getRandomValues(newSaltBytes);
      const newSalt = bytesToB64(newSaltBytes);
      const newKeys = await deriveKeys(state.username, nw, newSalt, KDF_ITERATIONS);
      state.vault.updatedUtc = new Date().toISOString();
      const newEnvelope = await encryptVault(state.vault, newKeys.encKey, newKeys.macKey);
      const r = await api('POST', '/api/auth/change-password', {
        currentAuthProof: curKeys.authProof,
        newKdfSalt: newSalt,
        newKdfIterations: KDF_ITERATIONS,
        newAuthProof: newKeys.authProof,
        expectedRevision: state.revision,
        deviceName: 'Web Vault',
        envelope: newEnvelope
      });
      if (!r.ok) return showToast(r.data.error || 'เปลี่ยนรหัสผ่านไม่สำเร็จ');
      state.kdfSalt = newSalt;
      state.kdfIterations = KDF_ITERATIONS;
      state.keys = newKeys;
      state.revision = r.data.revision;
      state.dirty = false;
      $('inpCurPass').value = '';
      $('inpNewPass').value = '';
      $('inpNewPass2').value = '';
      renderHeaderMeta();
      showToast('เปลี่ยนรหัสผ่านหลักและเข้ารหัส Vault ใหม่เรียบร้อย');
    } catch (e) {
      showToast('เกิดข้อผิดพลาด: ' + e.message);
    } finally {
      $('btnChangePass').disabled = false;
    }
  };

  $('btnRevokeOthers').onclick = async () => {
    if (!confirm('ต้องการออกจากระบบบนอุปกรณ์อื่นทั้งหมดใช่หรือไม่?')) return;
    const r = await api('POST', '/api/auth/revoke-others');
    showToast(r.ok ? 'ออกจากระบบอุปกรณ์อื่นทั้งหมดแล้ว' : (r.data.error || 'ดำเนินการไม่สำเร็จ'));
  };
})();
</script>
</body>
</html>`;
