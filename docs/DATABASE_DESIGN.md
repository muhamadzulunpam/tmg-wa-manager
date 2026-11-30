# Database Design — TMG WA Manager

**Engine**: SQL Server 2022 · **ORM**: EF Core 10 Code First · **Database**: `TmgWaManagerDb`
**Migrasi aktif**: `20261125072007_InitialCreate` (1 migrasi, status *up to date*)

## 1. Konvensi global

- Semua tabel mewarisi `EntityBase`: `Id` (int identity), `CreatedAt` (default UTC sekarang), `UpdatedAt`.
- `SaveChangesAsync` overridden untuk mengisi `CreatedAt` saat insert dan `UpdatedAt` saat update,
  sehingga kolom waktu tidak bergantung pada trigger database.
- **Semua enum disimpan sebagai teks** (`nvarchar(40)`) lewat `ConfigureConventions`:

  ```csharp
  configurationBuilder.Properties<Enum>().HaveConversion<string>();
  configurationBuilder.Properties<Enum>().HaveMaxLength(40);
  ```

  Alasan: query ad-hoc, view, dan laporan yang ditulis langsung di SQL Server tetap terbaca manusia
  (`'SentManually'` lebih bermakna daripada `2`). Konsekuensinya, nilai enum tidak boleh di-rename
  tanpa migrasi data.
- Waktu selalu disimpan dalam **UTC**. Konversi ke WIB (`Asia/Jakarta`) terjadi di tampilan
  (`DateTimePipe` memperlakukan datetime tanpa penanda zona sebagai UTC).
- Tidak ada schema/namespace terpisah; semua tabel di `dbo`.

## 2. Diagram relasi

```
Users 1───< Campaigns (CreatedByUser)
Users 1───< SendingActivities (PerformedByUser, SetNull)
Users 1───< ContactConsentHistories (ChangedByUser, SetNull)
Users 1───< AuditLogs (UserId, SetNull)

MessageTemplates 1──Restrict──< Campaigns 1──Cascade──< CampaignRecipients >──Restrict──1 Contacts
                                     │                        │
                                     └──Restrict──< SendingActivities >──Restrict──1 Contacts
Contacts 1──Cascade──< ContactGroupMembers >──Cascade──1 ContactGroups
Contacts 1──Cascade──< ContactConsentHistories
```

## 3. Tabel

### 3.1 `Users`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| Email | nvarchar(200) | **unique**, login |
| DisplayName | nvarchar(150) | |
| PasswordHash | nvarchar(500) | PBKDF2-HMACSHA256, tidak pernah plaintext |
| Role | nvarchar(40) | enum `UserRole` (saat ini hanya `Admin`) |
| IsActive | bit | akun nonaktif ditolak saat login |
| LastLoginAt | datetime2 | |
| CreatedAt / UpdatedAt | datetime2 | |

### 3.2 `Contacts`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| FullName | nvarchar(200) | wajib |
| PhoneNumber | nvarchar(20) | **unique**, selalu hasil normalisasi `62…` |
| Email | nvarchar(200) | |
| Company | nvarchar(200) | variabel template `{{company}}` |
| Category | nvarchar(100) | |
| Notes | nvarchar(2000) | |
| ConsentStatus | nvarchar(40) | `Unknown` / `Granted` / `Declined` |
| ConsentSource | nvarchar(40) | `NotDocumented` / `ManualInput` / `ExcelImport` / `DirectReply` / `Form` |
| ConsentAt | datetime2 | kapan izin diberikan |
| IsOptedOut | bit | gerbang utama pengecualian kirim |
| OptedOutAt | datetime2 | |
| OptedOutSource | nvarchar(40) | `DirectReply` / `PhoneCall` / `Email` / `InPerson` / `AdminDecision` / `Import` |
| OptOutReason | nvarchar(1000) | |
| SourceChannel | nvarchar(100) | asal data: `Manual`, `ExcelImport`, `Form` |
| CreatedAt / UpdatedAt | datetime2 | |

Indeks: `PhoneNumber` (unique), `(IsOptedOut, ConsentStatus)` untuk query kelayakan kirim, `CreatedAt`
untuk urutan daftar.

Kelayakan kirim diekspos sebagai computed `IsEligibleRecipient = ConsentStatus == Granted && !IsOptedOut
&& nomor valid` — dihitung di service, bukan kolom computed SQL, agar aturannya tinggal satu tempat.

### 3.3 `ContactGroups`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| Name | nvarchar(150) | **unique** |
| Description | nvarchar(1000) | |

### 3.4 `ContactGroupMembers`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| ContactGroupId | int | FK → ContactGroups, **cascade** |
| ContactId | int | FK → Contacts, **cascade** |

Indeks unique `(ContactGroupId, ContactId)` — satu kontak tidak bisa masuk grup yang dua kali.
Grup boleh kosong (`Event Participants` 0 anggota tetap tampil di daftar).

### 3.5 `MessageTemplates`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| TemplateName | nvarchar(150) | **unique** |
| MessageContent | nvarchar(4000) | memuat placeholder `{{name}}`, `{{phone}}`, `{{company}}` |
| Description | nvarchar(1000) | |

`UsageCount` dan `Variables` bukan kolom — dihitung dari campaign dan isi template saat read.

### 3.6 `Campaigns`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| CampaignName | nvarchar(200) | **unique** |
| Description | nvarchar(2000) | |
| MessageTemplateId | int | FK → MessageTemplates, **Restrict** |
| Status | nvarchar(40) | `Draft` / `Ready` / `InProgress` / `Completed` / `Cancelled` |
| ScheduledAt | datetime2 | murni catatan internal, **tidak** ada scheduler |
| StartedAt / CompletedAt | datetime2 | |
| TemplateContentSnapshot | nvarchar(4000) | isi template saat campaign dibuat |
| CreatedByUserId | int | FK → Users, Restrict |

Indeks: `Status`, `CreatedAt`.

`MessageTemplateId` memakai **Restrict** supaya template yang sudah dipakai campaign tidak bisa dihapus
tanpa merusak jejak historis.

### 3.7 `CampaignRecipients` (status terkini, mutable)

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| CampaignId | int | FK → Campaigns, **cascade** |
| ContactId | int | FK → Contacts, **Restrict** |
| RecipientNameSnapshot | nvarchar(200) | |
| RecipientPhoneSnapshot | nvarchar(20) | |
| MessageSnapshot | nvarchar(4000) | pesan yang sudah dirender untuk penerima ini |
| ActivityStatus | nvarchar(40) | `Pending` / `ChatOpened` / `SentManually` / `Failed` / `Skipped` |
| OpenedAt | datetime2 | kapan tautan click-to-chat diklik |
| ManuallyConfirmedAt | datetime2 | kapan admin mengonfirmasi terkirim |
| Notes | nvarchar(2000) | wajib diisi untuk status `Failed` |

Indeks unique `(CampaignId, ContactId)` — satu kontak hanya sekali per campaign.
Indeks `ActivityStatus` untuk statistik dashboard/laporan.

`ContactId` **Restrict**: kontak yang sudah jadi penerima tidak bisa dihapus (API menjawab 409 dan
mengarahkan admin memakai opt-out agar riwayat tetap utuh).

### 3.8 `SendingActivities` (log append-only)

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| CampaignId | int | FK → Campaigns, **Restrict** |
| CampaignRecipientId | int | FK → CampaignRecipients, **Restrict** |
| ContactId | int | FK → Contacts, **Restrict** |
| RecipientNameSnapshot / RecipientPhoneSnapshot | nvarchar | |
| MessageSnapshot | nvarchar(4000) | pesan pada saat status dicatat |
| ActivityStatus | nvarchar(40) | status hasil aksi ini |
| OpenedAt / ManuallyConfirmedAt | datetime2 | |
| Notes | nvarchar(2000) | |
| PerformedByUserId | int | FK → Users, **SetNull** |

Indeks: `(CampaignId, CreatedAt)`, `ActivityStatus`.

Baris ini **tidak pernah di-update**. Setiap aksi menambah satu baris, sehingga riwayat lengkap
"siapa mengubah apa, kapan, dan pesan versi mana" tetap tersedia walau status terkini berubah.

Catatan desain (ada di kode sebagai komentar): `Restrict` dipakai, bukan `Cascade`, karena SQL Server
menolak multi-cascade path (error 1785) pada dua jalur sekaligus
(`Campaign → CampaignRecipients → SendingActivities` dan `Campaign → SendingActivities`).
Penghapusan anak dilakukan eksplisit di `CampaignService`.

### 3.9 `ContactConsentHistories`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| ContactId | int | FK → Contacts, **cascade** |
| FromConsentStatus / ToConsentStatus | nvarchar(40) | |
| FromIsOptedOut / ToIsOptedOut | bit | |
| Source | nvarchar(100) | |
| Reason | nvarchar(1000) | |
| ChangedByUserId | int | FK → Users, SetNull |

Indeks `ContactId`. Ditampilkan sebagai timeline "Riwayat consent" di modal detail kontak.

### 3.10 `AuditLogs`

| Kolom | Tipe | Catatan |
|---|---|---|
| Id | int identity | PK |
| UserId | int | FK → Users, **SetNull** |
| Action | nvarchar(40) | `Login` … `OptIn` (13 nilai) |
| EntityType | nvarchar(100) | `Contact`, `Campaign`, `CampaignRecipient`, … |
| EntityId | nvarchar(50) | disimpan sebagai teks (bisa id atau penanda) |
| Summary | nvarchar(2000) | kalimat Bahasa Indonesia hasil aksi |

Indeks `CreatedAt`. Append-only; entri audit tidak dihapus ketika entri bisnisnya dibersihkan, sehingga
jejak historis tetap ada.

## 4. Integritas data

| Aturan | Penegakan |
|---|---|
| Nomor telepon unik | unique index `Contacts.PhoneNumber` |
| Nama grup / template / campaign unik | unique index per kolom |
| Satu kontak satu kali per campaign | unique index `(CampaignId, ContactId)` |
| Satu kontak satu kali per grup | unique index `(ContactGroupId, ContactId)` |
| Campaign tidak boleh selesai ada `Pending` | divalidasi `CampaignService` (400) |
| Kontak opt-out tidak boleh jadi penerima | disaring saat tambah + ditolak saat konfirmasi (409/400) |
| `Failed` wajib punya catatan | divalidasi `SendingActivityService` |
| `SentManually` hanya dari konfirmasi eksplisit | hanya endpoint `confirm-sent` yang menulisnya |
| Template yang dipakai campaign tidak bisa dihapus | FK `Restrict` |

## 5. Migrasi dan setup

```bash
cd backend/TmgWaManager.Api
dotnet ef migrations list      # 20261125072007_InitialCreate
dotnet ef database update      # "The database is already up to date"
```

Development memakai Windows Authentication (`Trusted_Connection=True`) di
`appsettings.Development.json` dengan `Database:AutoMigrate=true`, sehingga `dotnet run` menerapkan
migrasi dan menjalankan seeder otomatis.

Seeder (`Data/DbSeeder.cs`) bersifat idempotent:
1. membuat admin dari `SeedAdmin:Email` / `SeedAdmin:Password` bila belum ada (kredensial tidak ditulis
   di kode; tanpa nilai tersebut seeder hanya menuliskan peringatan),
2. membuat grup referensi (`Business Partners`, `Customers`, `Event Participants`, `Internal Contacts`)
   dan satu template standar bila belum ada,
3. **tidak** membuat kontak fiktif — data kontak harus datang dari input pengguna atau import.

Produksi: set `Database:AutoMigrate=false` dan jalankan `dotnet ef database update` sebagai langkah
deployment terpisah, idealnya dengan koneksi yang hanya punya hak DML saat aplikasi berjalan.
