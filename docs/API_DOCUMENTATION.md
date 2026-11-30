# API Documentation — TMG WA Manager

**Base URL**: `http://localhost:5199` · **Swagger**: `/swagger` · **Total endpoint**: 47
**Format**: JSON, `Content-Type: application/json`. Semua waktu UTC.

## 1. Autentikasi

| | |
|---|---|
| Skema | `Authorization: Bearer <jwt>` |
| Diperoleh dari | `POST /api/auth/login` |
| Masa berlaku | 480 menit (`Jwt:ExpiryMinutes`) |
| Peran | `Admin` untuk seluruh endpoint bisnis |

Anonim hanya dua: `POST /api/auth/login` dan `GET /api/reports/system`.

```bash
TOKEN=$(curl -s -X POST http://localhost:5199/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@tmg.local","password":"<isi dari user-secrets>"}' | jq -r .token)

curl -H "Authorization: Bearer $TOKEN" http://localhost:5199/api/contacts?pageSize=5
```

## 2. Bentuk respons error

| Status | Kapan | Body |
|---|---|---|
| 400 | Validasi model gagal | `{ "message": "…", "fields": { "PhoneNumber": ["Nomor HP wajib diisi"] } }` |
| 400 | Aturan bisnis ditolak (`ArgumentException`) | `{ "message": "…" }` |
| 401 | Token hilang/kedaluwarsa | kosong |
| 403 | Token valid tapi bukan Admin | kosong |
| 404 | Entitas tidak ditemukan | `{ "message": "…" }` |
| 409 | Konflik (mis. hapus kontak yang sudah jadi penerima) | `{ "message": "…" }` |
| 500 | Error tak terduga | pesan generik; detail hanya di log server |

Pesan backend sudah berbahasa Indonesia dan ditampilkan apa adanya oleh SPA.

## 3. Auth — `/api/auth`

| Method | Path | Akses | Keterangan |
|---|---|---|---|
| POST | `/api/auth/login` | Anonim | Body `LoginRequestDto`. Balas `AuthResponseDto` (`token`, `expiresAtUtc`, `user`) |
| GET | `/api/auth/me` | Bearer | Profil user aktif (`UserProfileDto`); 401 bila token tidak lagi valid |

`POST /api/auth/login`
```json
{ "email": "admin@tmg.local", "password": "…" }
```
```json
{
  "token": "eyJ…",
  "expiresAtUtc": "2026-11-25T16:10:12",
  "user": { "id": 1, "email": "admin@tmg.local", "displayName": "Administrator TMG", "role": "Admin", "lastLoginAt": "2026-11-25T08:10:12" }
}
```

 percobaan gagal dicatat sebagai `AuditAction.LoginFailed`; password tidak pernah dikembalikan.

## 4. Kontak — `/api/contacts` (Admin)

| Method | Path | Keterangan |
|---|---|---|
| GET | `/` | Query: `search`, `groupId`, `consentStatus`, `optedOut`, `page=1`, `pageSize=20` → `PagedResultDto<ContactResponseDto>` |
| GET | `/eligible` | Query `groupId`. Hanya kontak layak kirim (consent Granted, tidak opt-out, nomor valid) — untuk pemilih penerima |
| GET | `/opted-out` | Halaman daftar opt-out |
| GET | `/{id}` | Detail satu kontak |
| POST | `/` | Buat kontak → 201 |
| PUT | `/{id}` | Ubah kontak |
| DELETE | `/{id}` | Hapus. **409** bila sudah terlibat campaign |
| GET | `/{id}/consent-history` | Timeline perubahan consent |
| POST | `/{id}/opt-out` | Tandai opt-out |
| POST | `/{id}/opt-in` | Cabut opt-out |
| POST | `/import` | Import baris hasil parsing SheetJS |

`POST /api/contacts`
```json
{
  "fullName": "Rina Wijaya",
  "phoneNumber": "0812-3456-7890",
  "email": "rina@example.com",
  "company": "TMG Retail",
  "category": "Prospect",
  "notes": "",
  "consentStatus": "Granted",
  "consentSource": "ManualInput",
  "consentAt": "2026-11-25T00:00:00",
  "groupIds": [2]
}
```

Nomor selalu dinormalisasi server menjadi `62…` (`0812-3456-7890` → `6281234567890`).
`ContactResponseDto` memuat `isEligibleRecipient`, `groups[]`, dan seluruh field consent/opt-out.

`POST /api/contacts/{id}/opt-out`
```json
{ "source": "PhoneCall", "reason": "Menolak via telepon ke CS", "occurredAt": null }
```
`source` wajib salah satu dari `DirectReply | PhoneCall | Email | InPerson | AdminDecision | Import`.
Nilai di luar itu → 400 `Sumber opt-out tidak dikenal.` Efeknya: `isOptedOut = true`,
`consentStatus` menjadi `Declined`, dan satu entri riwayat consent ditulis.

`POST /api/contacts/{id}/opt-in` — body `{ "reason": "…" }` (opsional). Mengembalikan kontak ke
`ConsentStatus.Unknown` (tidak otomatis `Granted`; izin harus diberikan ulang secara sadar).

`POST /api/contacts/import`
```json
{
  "rows": [ { "rowNumber": 1, "name": "Andi", "phoneNumber": "0811-2233-4401", "email": "", "group": "Customers" } ],
  "defaultGroupId": null,
  "consentStatus": "Unknown",
  "dryRun": true
}
```
Respons `ImportPreviewResponseDto`: `totalRows`, `validRows`, `invalidRows`, `duplicateRows`,
`importedRows`, `createdGroups`, `rows[]` dengan `decision` ∈ `Valid | Invalid | Duplicate | WillImport`.

- `dryRun: true` tidak menulis apa pun — dipakai untuk pratinjau.
- Duplikat dikenali dua arah: nomor sudah ada di database, atau nomor sama di dalam file yang sama
  (baris pertama yang dipakai).
- Grup pada kolom `group` dibuat otomatis bila belum ada (`createdGroups`).
- Baris baru masuk dengan `consentStatus` sesuai permintaan; tidak ada baris yang otomatis
  dianggap sudah memberi izin.

## 5. Grup — `/api/contact-groups` (Admin)

| Method | Path | Keterangan |
|---|---|---|
| GET | `/` | Semua grup + `memberCount` |
| POST | `/` | Buat grup (`name`, `description`) |
| PUT | `/{id}` | Ubah grup |
| DELETE | `/{id}` | Hapus grup beserta keanggotaannya (kontak tidak ikut terhapus) |
| GET | `/{id}/members` | Anggota grup |
| POST | `/{id}/members` | Body `{ "contactIds": [1,2,3] }` → `{ added: n }` |
| DELETE | `/{id}/members` | Body sama → `{ removed: n }` |

Nama grup unik; duplikat → 400.

## 6. Template — `/api/templates` (Admin)

| Method | Path | Keterangan |
|---|---|---|
| GET | `/` | Semua template, termasuk `variables[]` dan `usageCount` |
| GET | `/{id}` | Satu template |
| POST | `/` | Buat (`templateName`, `messageContent` maks 4000, `description`) |
| PUT | `/{id}` | Ubah — tidak mengubah snapshot campaign lama |
| DELETE | `/{id}` | **409** bila sudah dipakai campaign |
| POST | `/preview` | Render ke kontak nyata |

`POST /api/templates/preview`
```json
{ "messageContent": "Halo {{name}} dari {{company}}", "contactIds": [3, 7] }
```
Respons: `TemplatePreviewItemDto[]` berisi `renderedMessage` dan `missingVariables`
(variabel yang datanya kosong pada kontak tersebut, mis. `company` belum diisi).
Maksimal 20 kontak per permintaan.

## 7. Campaign — `/api/campaigns` (Admin)

| Method | Path | Keterangan |
|---|---|---|
| GET | `/` | Query `status`, `search`, `month` (1–12), `year`, `campaignId` → `CampaignResponseDto[]` dengan `progress` |
| GET | `/{id}` | `CampaignDetailDto`: + `templateContent` dan `recipients[]` |
| POST | `/` | Buat campaign (status awal `Draft`) |
| PUT | `/{id}` | Ubah; snapshot template diperbarui bila template diganti |
| DELETE | `/{id}` | Hapus campaign beserta penerima dan aktivitasnya |
| POST | `/{id}/recipients` | Tambah penerima massal |
| GET | `/{id}/recipients` | Query `status` |
| DELETE | `/{id}/recipients/{recipientId}` | Hanya boleh selama status `Pending` |
| POST | `/{id}/start` | `Draft`/`Ready` → `InProgress` |
| POST | `/{id}/complete` | → `Completed`; ditolak bila masih ada `Pending` |
| POST | `/{id}/cancel` | → `Cancelled` |
| GET | `/{id}/activities` | Log aktivitas campaign ini |

Filter daftar: `month` (1–12) dan `year` dibandingkan dengan `createdAt` yang digeser ke Asia/Jakarta
(UTC+7) supaya hasilnya sama dengan kolom "Dibuat" pada tabel. `campaignId` mempersempit ke satu
campaign. Nilai di luar rentang sah (`month` < 1 atau > 12, `year` < 1900) diabaikan, bukan error.

`POST /api/campaigns`
```json
{ "campaignName": "Sapa Pagi Rina", "description": "…", "messageTemplateId": 1, "scheduledAt": null }
```
`scheduledAt` hanya catatan internal — tidak ada scheduler yang mengirim otomatis.

`POST /api/campaigns/{id}/recipients`
```json
{ "contactIds": [3], "groupIds": [2] }
```
Respons `AddRecipientsResultDto` — dan inilah inti kejujuran sistem:
```json
{
  "added": 3,
  "skippedAlreadyExist": 0,
  "skippedOptedOut": 0,
  "skippedNoConsent": 1,
  "skippedInvalidPhone": 0,
  "warnings": ["1 kontak dilewati karena consent belum Granted."]
}
```
Setiap penerima yang jadi menyimpan `messageSnapshot` hasil render, sehingga isi pesan tidak berubah
walau template atau kontak diedit kemudian.

`POST /api/campaigns/{id}/complete` bila masih ada `Pending`:
```json
{ "message": "2 penerima masih Pending. Proses atau tandai Skipped terlebih dahulu sebelum menyelesaikan campaign." }
```

## 8. Pencatatan status — `/api/campaign-recipients` (Admin)

Empat endpoint ini **tidak mengirim apa pun ke WhatsApp**. Fungsinya hanya mencatat aksi admin.

| Method | Path | Status yang ditulis |
|---|---|---|
| POST | `/{id}/opened` | `ChatOpened` — berarti tautan diklik, **bukan** terkirim |
| POST | `/{id}/confirm-sent` | `SentManually` — satu-satunya jalur menuju status terkirim |
| POST | `/{id}/failed` | `Failed` — `notes` wajib |
| POST | `/{id}/skip` | `Skipped` |

Body opsional `{ "notes": "…" }`. Setiap panggilan menambah satu baris `SendingActivities`
(append-only) sekaligus memperbarui `CampaignRecipients.ActivityStatus`.

Guard yang ditegakkan server:
- `confirm-sent` pada kontak yang sedang opt-out → ditolak.
- `failed` tanpa catatan → 400 (`Catatan alasan gagal wajib diisi`).
- Aksi pada penerima yang sudah `Completed`/campaign `Cancelled` → ditolak.

`CampaignRecipientDto` yang dikembalikan membawa `clickToChatUrl` (dibuat server dengan
`Uri.EscapeDataString`, konsisten dan bebas XSS), `canProcess`, dan seluruh snapshot.

## 9. Riwayat & Laporan — `/api/sending-activities`, `/api/reports`

| Method | Path | Keterangan |
|---|---|---|
| GET | `/api/sending-activities` | Query: `campaignId`, `search`, `status`, `from`, `to`, `page=1`, `pageSize=25` |
| GET | `/api/reports/dashboard` | `DashboardDto`: summary 17 angka — termasuk `totalRecipients`, `notSentRecipients`, `sentPercentage` untuk kartu Sudah Terkirim / Tidak Terkirim — plus `activityByCampaign[]`, `statusDistribution[]`, `monthlyTrend[]`, `recentActivities[]` |
| GET | `/api/reports/campaigns` | Query `from`, `to`, `campaignId` → `CampaignReportDto` (`meta`, `rows[]`, `totals`) |
| GET | `/api/reports/audit-logs` | Query `page`, `pageSize=25` → entri audit |
| GET | `/api/reports/system` | **Anonim.** `SystemInfoDto` |

`GET /api/reports/system`
```json
{
  "applicationName": "TMG WA Manager",
  "version": "1.0.0",
  "activeDeliveryChannel": "ClickToChat",
  "cloudApiConfigured": false,
  "channels": [
    { "key": "ClickToChat", "label": "WhatsApp Business + Click to Chat", "isImplemented": true,  "description": "…" },
    { "key": "CloudApi",    "label": "WhatsApp Cloud API (Meta)",         "isImplemented": false, "description": "…" }
  ]
}
```
`cloudApiConfigured` adalah nilai sebenarnya, bukan placeholder: `false` berarti integrasi memang belum
diimplementasikan.

`CampaignReportDto.meta` selalu membawa disclaimer:
`"Angka Sent/Failed/Skipped adalah catatan manual admin, bukan konfirmasi delivery resmi dari WhatsApp."`

## 10. Paginasi

Semua endpoint berpaginasi membalut hasil dalam `PagedResultDto<T>`:

```json
{ "items": [], "totalCount": 22, "page": 1, "pageSize": 20, "totalPages": 2, "hasPrevious": false, "hasNext": true }
```

## 11. Smoke test

`backend/smoke-test.mjs` menjalankan 63 asersi terhadap API yang sedang berjalan: login, CRUD kontak,
normalisasi nomor, opt-out/opt-in, riwayat consent, CRUD grup dan keanggotaan, template + preview,
import (dry-run lalu commit), siklus campaign, empat aksi pencatatan status, penolakan `complete`
saat masih `Pending`, penolakan hapus kontak dalam campaign, dashboard, laporan, system info, dan audit log.

```bash
node backend/smoke-test.mjs     # === 63/63 smoke test lulus ===
```

Skrip membaca kredensial dari environment variable (`TMG_ADMIN_EMAIL`, `TMG_ADMIN_PASSWORD`) sehingga
tidak ada kata sandi yang tertulis di kode.
