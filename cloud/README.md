# RobloxMulti Cloud Vault (Cloudflare Workers + D1)

เซิร์ฟเวอร์สำหรับระบบ **บัญชีคลาวด์ + คลังรหัสผ่าน & ซิงก์ข้ามเครื่อง (Zero-Knowledge E2EE)** ของ RobloxMulti รันฟรีบน **Cloudflare Workers + D1** พร้อมหน้า **Web Vault** ในตัว (เปิดดูบัญชี/รหัสผ่าน/โน้ต/Preset จากมือถือหรือเบราว์เซอร์ได้ทุกที่)

## ความปลอดภัย (Zero-Knowledge End-to-End Encryption)

- รหัสผ่านหลัก (**Master Password**) ไม่เคยถูกส่งออกจากเครื่องของคุณ
- แอป Windows (`RobloxMulti.exe`) และหน้าเว็บ (`Web Vault`) ใช้การเข้ารหัสแบบเดียวกันทุกไบต์:
  - **KDF**: `PBKDF2-HMAC-SHA256` (120,000 รอบ, salt 16 ไบต์) แยกกุญแจยืนยันตัวตน (`authKey`) และกุญแจเข้ารหัสข้อมูล (`vaultMasterKey`) ออกจากกัน
  - **Authentication**: ส่งเฉพาะ `authProof = HMAC-SHA256(authKey, "robloxmulti-auth-v1:" + username)` ให้เซิร์ฟเวอร์ และเซิร์ฟเวอร์แฮชซ้ำด้วย `PBKDF2-HMAC-SHA256` (100,000 รอบ + random salt) ก่อนเก็บลง D1
  - **Encryption**: ข้อมูลทั้งหมด (บัญชี Roblox, Cookie, รหัสผ่าน, อีเมล, 2FA Backup, โน้ต, Preset, ตั้งค่า) ถูกเข้ารหัสด้วย `AES-256-CBC` + `HMAC-SHA256` (Encrypt-then-MAC) บนเครื่องก่อนอัปโหลด
  - เซิร์ฟเวอร์ Cloudflare D1 เก็บเฉพาะข้อมูลที่เข้ารหัสแล้ว (`envelope_json`) เท่านั้น — แม้ฐานข้อมูลรั่วก็ไม่สามารถอ่านรหัสผ่านหรือ Cookie ได้

## วิธี Deploy บน Cloudflare (ฟรี, ใช้เวลา ~2 นาที)

ต้องมี Node.js และบัญชี Cloudflare ฟรี (https://dash.cloudflare.com)

1. ล็อกอิน Wrangler (ครั้งแรกครั้งเดียว):

```bash
cd cloud
npx wrangler login
```

2. สร้างฐานข้อมูล D1:

```bash
npx wrangler d1 create robloxmulti-vault
```

คัดลอกค่า `database_id` ที่ได้ไปแทนที่ `REPLACE_WITH_YOUR_D1_DATABASE_ID` ในไฟล์ `cloud/wrangler.toml`

3. สร้างตารางในฐานข้อมูล D1:

```bash
npx wrangler d1 execute robloxmulti-vault --remote --file=./schema.sql
```

4. Deploy Worker:

```bash
npx wrangler deploy
```

เสร็จแล้วคุณจะได้ URL เช่น `https://robloxmulti-vault.<your-subdomain>.workers.dev`

- เปิด URL นี้ในเบราว์เซอร์หรือมือถือเพื่อใช้งาน **Web Vault** และสมัครบัญชีใหม่ได้ทันที
- นำ URL เดียวกันไปวางในช่อง **"URL เซิร์ฟเวอร์ Cloud Vault"** ในหน้า **"บัญชีคลาวด์ / ซิงก์"** ของโปรแกรม `RobloxMulti.exe` แล้วล็อกอินด้วยบัญชีเดียวกันได้เลย!

### โหมดใช้งานส่วนตัว (แนะนำหลังสมัครบัญชีเสร็จ)

หลังจากสมัครบัญชีของคุณเรียบร้อยแล้ว ให้แก้ `cloud/wrangler.toml`:

```toml
ALLOW_REGISTRATION = "false"
```

แล้วรัน `npx wrangler deploy` อีกครั้ง เพื่อปิดไม่ให้คนอื่นมาสมัครบัญชีเพิ่มบนเซิร์ฟเวอร์ของคุณครับ

## รันการทดสอบอัตโนมัติ (Node.js)

```bash
cd cloud
npm test
```
