# TMG WA Manager

Alat bantu manajemen pesan WhatsApp untuk tim TMG. Aplikasi ini **tidak mengirim pesan secara otomatis**.
Ia menyiapkan pesan yang sudah terisi per penerima beserta tautan *click-to-chat* (`wa.me`), lalu admin mengirim
sendiri lewat WhatsApp dan mencatat hasilnya secara manual.

> Penting: status **Terkirim (manual)** berarti admin menekan tombol konfirmasi. Sistem tidak menerima laporan
> delivery dari WhatsApp, jadi angka tersebut bukan bukti pesan sampai ke ponsel penerima.

---

## Tampilan Aplikasi

### Halaman Login

![Halaman Login](docs/screenshots/login.png)

### Dashboard

![Dashboard](docs/screenshots/dashboard.png)

---

## Tech stack

| Lapisan | Teknologi |
|---|---|
| Frontend | Angular 21 (standalone component, signal, zoneless), Bootstrap 5, Chart.js, SheetJS |
| Backend | ASP.NET Core Web API (.NET 10), controller + service + repository + DTO |
| Database | SQL Server 2022 + Entity Framework Core 10 (Code First, migrasi) |
| Autentikasi | JWT Bearer, password di-hash PBKDF2-HMACSHA256 |
| Dokumentasi API | Swagger / OpenAPI |

## Struktur proyek

```
TMG WA Manager/
  backend/TmgWaManager.Api/     ASP.NET Core Web API
    Controllers/                endpoint auth, kontak, grup, template, campaign, aktivitas, laporan
    Services/                   logika domain (campaign, kontak, report, audit, click-to-chat)
    Repositories/                akses data
    Entities/                    entity + enum
    Data/                        DbContext, migrasi, seeder
    Middleware/                  penanganan exception terpusat
    smoke-test.mjs              63 asersi end-to-end terhadap API
  frontend/                     Angular SPA
    src/app/core/               gateway HTTP, auth, model, toast/confirm
    src/app/shared/             komponen presentational, chart, pipe status
    src/app/layouts/shell/      sidebar + topbar + dialog global
    src/app/features/           13 halaman (login, dashboard, contacts, import, groups,
                                templates, campaigns, detail, process, history, reports,
                                settings, opt-outs)
  docs/                         dokumentasi sistem
    screenshots/                login.png, dashboard.png, kampanye.png, proses.png
```

## Prasyarat

- .NET SDK 10
- SQL Server 2022 (Developer/Express) berjalan di `localhost`, Windows Authentication
- Node.js 20+ dan npm
- EF Core tools: `dotnet tool install --global dotnet-ef`

## Menjalankan backend

```bash
cd backend/TmgWaManager.Api

# 1. Isi rahasia lokal (TIDAK masuk repo)
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "<string acak minimal 32 karakter>"
dotnet user-secrets set "SeedAdmin:Email" "admin@tmg.local"
dotnet user-secrets set "SeedAdmin:Password" "<password kuat pilihan Anda>"

# 2. Jalankan — migrasi diterapkan otomatis saat Database:AutoMigrate = true
dotnet run
```

API aktif di `http://localhost:5199`, Swagger di `http://localhost:5199/swagger`.

`Jwt:Key` divalidasi saat startup: jika kosong atau kurang dari 32 karakter, aplikasi menolak start.
String acak dapat dibuat dengan `openssl rand -base64 48` atau PowerShell
`[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Max 256 }))`.

### Konfigurasi produksi

`appsettings.json` sengaja tidak berisi connection string. Untuk produksi, isi melalui environment
variable atau file `appsettings.Production.json` (file ini di-`.gitignore`):

```
ConnectionStrings__TmgWaManager=Server=...;Database=TmgWaManagerDb;User Id=...;Password=...;TrustServerCertificate=True
Jwt__Key=<rahasia >= 32 karakter>
Database__AutoMigrate=false
```

Dengan `AutoMigrate=false`, terapkan skema lewat
`dotnet ef database update` sebagai bagian deployment.

## Menjalankan frontend

```bash
cd frontend
npm install
npm start          # dev server http://localhost:4200, API ke http://localhost:5199
npm run build      # build produksi ke frontend/dist/tmg-wa-manager
```

Build produksi memakai `apiUrl: ""` (API dianggap satu origin dengan SPA). Untuk hosting terpisah,
ubah `frontend/src/environments/environment.prod.ts` lalu build ulang, atau izinkan origin SPA
lewat `Cors:AllowedOrigins` di backend.

## Login awal

Akun pertama dibuat oleh seeder dari nilai `SeedAdmin:Email` dan `SeedAdmin:Password` di user-secrets.
Kredensial tersebut tidak pernah ditulis ke dalam repo maupun dokumentasi. Setelah login pertama,
segera ganti password admin.

## Verifikasi

```bash
# backend harus sudah berjalan
cd backend && node smoke-test.mjs        # 63 asersi API end-to-end
cd backend/TmgWaManager.Api && dotnet build
cd frontend && npx ng build
```

## Dokumentasi

- [docs/SYSTEM_OVERVIEW.md](docs/SYSTEM_OVERVIEW.md) — arsitektur, modul, dan aturan bisnis
- [docs/DATABASE_DESIGN.md](docs/DATABASE_DESIGN.md) — skema, relasi, dan alasan desain
- [docs/API_DOCUMENTATION.md](docs/API_DOCUMENTATION.md) — 47 endpoint beserta aturan aksesnya
- [docs/USER_GUIDE.md](docs/USER_GUIDE.md) — panduan pemakaian per halaman

## Batasan yang disengaja

- WhatsApp Cloud API **belum diimplementasikan** (bukan sekadar belum dikonfigurasi). Dibutuhkan langganan
  Meta Business, nomor terverifikasi, dan template yang disetujui Meta.
- Tidak ada automasi browser, tidak ada pembacaan sesi WhatsApp Web, tidak ada rotasi akun.
- Status `Delivered` dan `Read` tidak pernah ditampilkan karena tidak dapat dibuktikan pada mode manual.
- Pengiriman dilakukan satu penerima pada satu waktu; tidak ada broadcast massal.