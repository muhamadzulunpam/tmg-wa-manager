# System Overview — TMG WA Manager

## 1. Tujuan sistem

Membantu tim TMG mengelola kontak WhatsApp, consent, template pesan, dan campaign *click-to-chat*,
lalu mencatat hasil pengiriman secara manual dengan jejak audit yang bisa dipertanggungjawabkan.

Sistem ini adalah **alat bantu kerja**, bukan pengirim pesan otomatis.

## 2. Batasan yang tidak boleh dilanggar

Aturan ini diimplementasikan di kode, bukan hanya di dokumentasi:

1. Aplikasi tidak pernah mengklaim mengirim pesan otomatis lewat aplikasi WhatsApp Business mobile.
2. Tidak ada bypass pembatasan WhatsApp: tanpa Baileys, tanpa whatsapp-web.js, tanpa automasi
   Selenium/Puppeteer, tanpa manipulasi sesi browser, tanpa rotasi akun, tanpa teknik menghindari anti-spam.
3. Semua komunikasi menghormati kebijakan WhatsApp dan consent penerima. Hanya kontak dengan
   `ConsentStatus = Granted` dan tidak opt-out yang boleh menjadi penerima campaign.
4. Membuka tautan click-to-chat **tidak** menandai pesan terkirim. Yang tercatat hanyalah `ChatOpened`.
5. `SentManually` hanya tercatat setelah admin menekan tombol konfirmasi secara eksplisit.
6. Tidak ada status `Delivered` atau `Read` — keduanya tidak bisa dibuktikan pada mode manual.
7. Tidak ada kredensial yang di-hardcode. `Jwt:Key` dan password admin berasal dari
   `dotnet user-secrets` / environment variable.
8. Tidak ada fitur Cloud API palsu. Kanal dilaporkan apa adanya: ClickToChat tersedia,
   Cloud API "Belum diimplementasikan".

## 3. Arsitektur

```
Browser (Angular SPA, signal, zoneless)
   │  fetch + JWT (Authorization: Bearer)
   ▼
ASP.NET Core Web API
   ├─ Middleware  : ExceptionHandlingMiddleware → { message, fields }
   ├─ Controllers : auth, contacts, contact-groups, templates, campaigns,
   │                campaign-recipients, sending-activities, reports
   ├─ Services    : AuthService, ContactService, CampaignService, SendingActivityService,
   │                ReportService, AuditService, TemplateRendererService,
   │                PhoneNormalizationService, ClickToChatDeliveryService
   ├─ Repositories: Repository<T> + ContactRepository, CampaignRepository, SendingActivityRepository
   └─ EF Core     : TmgWaManagerDbContext
                     ▼
                  SQL Server 2022 (TmgWaManagerDb)
```

Lapisan frontend:

- `core/auth.service.ts` — gateway HTTP berbasis `Promise`/`firstValueFrom`, menyimpan JWT,
  memanggil `/api/auth/me`, dan logout otomatis bila token ditolak.
- `core/api.services.ts` — satu objek fungsi per grup endpoint (contacts, groups, templates, campaigns,
  activities, reports).
- `shared/` — `ChartComponent` (pembungkus Chart.js), komponen presentational, dan pipe status/label.
- `layouts/shell/` — sidebar, topbar, toast global, dialog konfirmasi global.
- `features/` — 13 halaman, semuanya lazy-loaded lewat `loadComponent`.

## 4. Modul fungsional

| Modul | Isi | Halaman |
|---|---|---|
| A. Dashboard | 4 kartu statistik (Total Kontak, Sudah Terkirim, Tidak Terkirim, Campaign Berjalan), 3 chart, aktivitas terbaru, catatan cara baca angka | `/dashboard` |
| B. Kontak | CRUD, filter grup/consent/opt-out, pencarian, detail + riwayat consent, opt-out/opt-in | `/contacts` |
| C. Import Excel | baca file di browser (SheetJS), pemetaan kolom, pratinjau validasi, commit | `/import` |
| D. Grup Kontak | CRUD grup, tambah/keluar anggota massal | `/groups` |
| E. Template Pesan | CRUD template, deteksi variabel, pratinjau render per kontak nyata | `/templates` |
| F. Campaign | CRUD campaign, snapshot template, tambah penerima dari grup/kontak, status, filter bulan/tahun/campaign | `/campaigns`, `/campaigns/:id` |
| G. Proses Click-to-Chat | antrean satu-per-satu, buka `wa.me`, konfirmasi terkirim, gagal, lewati | `/campaigns/:id/process` |
| H. Riwayat Aktivitas | log append-only per perubahan status + snapshot pesan | `/history` |
| I. Laporan & Export | rekap per campaign, chart, export Excel, cetak, audit log | `/reports` |
| J. Opt-Out | daftar hitam pengiriman + cabut opt-out | `/opt-outs` |
| Sistem | status kanal, profil, checklist operasional | `/settings` |
| Autentikasi | login JWT | `/login` |

## 5. Alur bisnis utama

### 5.1 Consent dan kelayakan kirim

Sebuah kontak dianggap penerima yang sah hanya bila:

```
ConsentStatus == Granted
&& !IsOptedOut
&& PhoneNumber valid (dinormalisasi ke 62…)
```

Kontak yang tidak memenuhi akan **dilewati otomatis** saat ditambahkan ke campaign, dan jumlah yang
dilewati dilaporkan ke admin beserta alasannya (opt-out / belum consent / nomor tidak valid / sudah ada).

### 5.2 Normalisasi nomor

`PhoneNormalizationService` mengubah `08xx`, `+62`, `62`, dan pemisah (`-`, spasi) menjadi satu bentuk
`62…`. Kolom `Contacts.PhoneNumber` sepanjang 20 karakter menyimpan hasil normalisasi, sehingga
pencocokan duplikat bersifat eksak, bukan berdasarkan penulisan.

### 5.3 Template dan snapshot

`TemplateRendererService` mengganti `{{name}}`, `{{phone}}`, `{{company}}` dan variabel lain milik kontak.
Isi template disalin menjadi snapshot pada dua level:

- `Campaign.TemplateContentSnapshot` — isi template saat campaign dibuat/diubah.
- `CampaignRecipient.MessageSnapshot` — pesan yang sudah dirender untuk satu penerima.
- `SendingActivity.MessageSnapshot` — pesan pada saat status dicatat.

Karena itu mengubah template tidak mengubah riwayat campaign lama.

### 5.4 Siklus status pengiriman

```
Pending ──(klik tautan)──► ChatOpened ──(konfirmasi admin)──► SentManually
   │                                                           
   ├────────────────(admin)──────────────────────────────────► Skipped
   └────────────────(admin + catatan wajib)───────────────────► Failed
```

Perpindahan status menulis dua hal:

1. `CampaignRecipients.ActivityStatus` — status terkini (mutable).
2. `SendingActivities` — satu baris log append-only untuk setiap aksi, lengkap dengan siapa dan kapan.

`SentManually` tidak bisa ditulis tanpa melewati dialog konfirmasi di layar proses, dan ditolak oleh API
bila penerimanya opt-out.

### 5.5 Siklus campaign

```
Draft → Ready → InProgress → Completed
                          └─► Cancelled
```

Campaign hanya bisa `Completed` bila tidak ada tersisa penerima berstatus `Pending`
(API menolak dengan pesan yang menjelaskan sisa penerimanya).

## 6. Autentikasi dan otorisasi

- Login menghasilkan JWT (issuer `TmgWaManager.Api`, audience `TmgWaManager.Web`, default 480 menit).
- Password disimpan sebagai hash PBKDF2-HMACSHA256, bukan plaintext dan bukan reversible.
- Semua endpoint bisnis memakai `[Authorize(Roles = "Admin")]`. Yang anonim hanya
  `POST /api/auth/login` dan `GET /api/reports/system`.
- Token disimpan di `localStorage` dan kedaluwarsa otomatis; SPA logout sendiri bila API menjawab 401.

## 7. Audit trail

`AuditService` mencatat login, login gagal, create/update/delete, import, mulai/batal/selesai campaign,
perubahan status pengiriman, serta opt-out/opt-in. Entri audit bersifat append-only dan ditampilkan di
halaman Laporan. Halaman Opt-Out dan Kontak membaca riwayat consent per kontak dari
`ContactConsentHistories`, yang menyimpan status sebelum dan sesudah perubahan.

## 8. Penanganan error

`ExceptionHandlingMiddleware` memetakan exception ke respons JSON seragam:

| Kasus | Status | Body |
|---|---|---|
| Validation model gagal | 400 | `{ message, fields }` |
| `ArgumentException` (aturan bisnis) | 400 | `{ message }` |
| `KeyNotFoundException` | 404 | `{ message }` |
| Konflik (mis. hapus kontak yang sudah dipakai campaign) | 409 | `{ message }` |
| Exception tak terduga | 500 | pesan generik, detail hanya di log server |

Frontend menampilkan pesan tersebut sebagai toast, tanpa menerjemahkan ulang pesan backend.

## 9. Konfigurasi dan environment

| Kunci | Fungsi | Produksi |
|---|---|---|
| `ConnectionStrings:TmgWaManager` | SQL Server | wajib diisi |
| `Jwt:Key` | tanda tangan token, minimal 32 karakter | wajib, dari secrets |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:ExpiryMinutes` | validasi token | opsional |
| `SeedAdmin:Email` / `SeedAdmin:Password` | akun admin pertama | dari secrets, wajib |
| `Database:AutoMigrate` | terapkan migrasi saat start | `false` |
| `Cors:AllowedOrigins` | origin SPA yang diizinkan | isi bila SPA dipisah |

Dev frontend memakai `apiUrl = http://localhost:5199` sehingga jalur CORS ikut teruji; build produksi
memakai `apiUrl = ""` (satu origin).

## 10. Yang sengaja belum dibuat

- Integrasi WhatsApp Cloud API (Meta): belum diimplementasikan, bukan sekadar belum dikonfigurasi.
- Scheduler pengiriman otomatis pada `ScheduledAt`. Field ini murni catatan internal.
- Manajemen multi-user dan peran lain selain Admin.
- Pelaporan `delivered`/`read`, dan pengukuran link.
- Hapus data kontak otomatis (right-to-be-forgotten); saat ini opt-out menyimpan data untuk audit.
