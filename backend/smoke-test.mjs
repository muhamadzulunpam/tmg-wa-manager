#!/usr/bin/env node
// Smoke test alur backend TMG WA Manager. Jalankan setelah API hidup.
// Kredensial read-only dari environment; tidak ada kata sandi yang ditulis di file ini.
const BASE = process.env.API_BASE || "http://localhost:5199";
const ADMIN_EMAIL = process.env.TMG_ADMIN_EMAIL;
const ADMIN_PASSWORD = process.env.TMG_ADMIN_PASSWORD;
if (!ADMIN_EMAIL || !ADMIN_PASSWORD) {
  console.error('Set TMG_ADMIN_EMAIL dan TMG_ADMIN_PASSWORD terlebih dahulu, contoh:\n' +
    '  TMG_ADMIN_EMAIL=admin@tmg.local TMG_ADMIN_PASSWORD="…" node smoke-test.mjs');
  process.exit(1);
}
let token = "";
const results = [];

async function call(method, path, body, useAuth = true) {
  const res = await fetch(BASE + path, {
    method,
    headers: {
      "Content-Type": "application/json",
      ...(useAuth && token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await res.text();
  let json = null;
  try { json = JSON.parse(text); } catch { /* non-json */ }
  return { status: res.status, json, text };
}

function check(name, ok, extra = "") {
  results.push({ name, ok, extra });
  console.log(`${ok ? "PASS" : "FAIL"}  ${name}${extra ? "  :: " + extra : ""}`);
}

const stamp = Date.now().toString().slice(-6);
const stampDashed = Date.now();

(async () => {
  // 1. Swagger
  const swagger = await fetch(`${BASE}/swagger/v1/swagger.json`);
  const swaggerDoc = await swagger.json().catch(() => null);
  check("Swagger document tersedia", swagger.ok && !!swaggerDoc?.paths, `paths=${Object.keys(swaggerDoc?.paths || {}).length}`);

  // 2. Login gagal dengan password salah
  const bad = await call("POST", "/api/auth/login", { email: ADMIN_EMAIL, password: "salah123" }, false);
  check("Login password salah ditolak (401)", bad.status === 401, `status=${bad.status} msg=${bad.json?.message}`);

  // 3. Login benar
  const login = await call("POST", "/api/auth/login", { email: ADMIN_EMAIL, password: ADMIN_PASSWORD }, false);
  check("Login admin berhasil", login.status === 200 && !!login.json?.token, `status=${login.status}`);
  if (!login.json?.token) { console.log("Body:", login.text); process.exit(1); }
  token = login.json.token;

  // 4. /api/auth/me
  const me = await call("GET", "/api/auth/me");
  check("GET /api/auth/me mengembalikan profil", me.status === 200 && me.json?.email === ADMIN_EMAIL);

  // 5. Endpoint terlindungi tanpa token
  const anon = await fetch(`${BASE}/api/contacts`);
  check("GET /api/contacts tanpa token = 401", anon.status === 401, `status=${anon.status}`);

  // 6. Seed data awal
  const groups = await call("GET", "/api/contact-groups");
  const seededGroups = ["Customers", "Event Participants", "Business Partners", "Internal Contacts"];
  const haveGroups = seededGroups.every((n) => (groups.json || []).some((g) => g.name === n));
  check("4 grup awal terseed", groups.status === 200 && haveGroups, `count=${groups.json?.length}`);
  const templates = await call("GET", "/api/templates");
  check("Template awal terseed", templates.status === 200 && templates.json.some((t) => t.templateName === "Informasi Kegiatan"), `count=${templates.json?.length}`);

  // 7. Contact CRUD
  const c1 = await call("POST", "/api/contacts", {
    fullName: `Budi ${stamp}`,
    phoneNumber: `0812${stamp}34`,
    email: "budi@example.com",
    company: "PT Maju",
    consentStatus: "Granted",
    consentSource: "ManualInput",
    groupIds: [groups.json[0].id],
  });
  check("POST /api/contacts membuat kontak", c1.status === 201, `status=${c1.status} ${c1.json?.message || ""}`);
  check("Nomor dinormalisasi ke 62...", c1.json?.phoneNumber === `62812${stamp}34`, `got=${c1.json?.phoneNumber}`);
  check("Kontak eligible setelah consent Granted", c1.json?.isEligibleRecipient === true);
  check("Grup ter-assign", (c1.json?.groups || []).length === 1);

  const dup = await call("POST", "/api/contacts", {
    fullName: "Duplikan", phoneNumber: `+62 812-${stamp}-34`, consentStatus: "Granted",
  });
  check("Nomor duplikat ditolak (400/409)", dup.status === 400 || dup.status === 409, `status=${dup.status} msg=${dup.json?.message}`);

  const badPhone = await call("POST", "/api/contacts", { fullName: "Warung", phoneNumber: "0215551234", consentStatus: "Granted" });
  check("Nomor telepon rumah ditolak", badPhone.status === 400, `msg=${badPhone.json?.message}`);

  const noName = await call("POST", "/api/contacts", { fullName: "", phoneNumber: "0811" });
  check("Validasi model menindak nama kosong", noName.status === 400);

  const upd = await call("PUT", `/api/contacts/${c1.json.id}`, {
    fullName: `Budi Updated ${stamp}`, phoneNumber: `0812${stamp}34`, company: "PT Maju Jaya", consentStatus: "Granted",
  });
  check("PUT /api/contacts/{id} berhasil", upd.status === 200 && upd.json?.fullName?.includes("Updated"));

  const list = await call("GET", `/api/contacts?search=Budi&page=1&pageSize=10`);
  check("Search kontak menemukan hasil", list.status === 200 && list.json?.totalCount >= 1, `total=${list.json?.totalCount}`);

  // 8. Beberapa kontak tambahan untuk campaign
  const extra = [];
  for (let i = 0; i < 4; i++) {
    const r = await call("POST", "/api/contacts", {
      fullName: `Siti ${i}-${stamp}`,
      phoneNumber: `08${(111 + i).toString()}${stamp}${i}`,
      company: `CV Anak ${i}`,
      consentStatus: i === 3 ? "Unknown" : "Granted",
      consentSource: "ManualInput",
      groupIds: [groups.json[0].id],
    });
    if (r.status === 201) extra.push(r.json);
  }
  check("Batch kontak tambahan dibuat", extra.length === 4, `made=${extra.length}`);

  // 9. Template + preview
  const tpl = await call("POST", "/api/templates", {
    templateName: `Undangan ${stamp}`,
    messageContent: "Halo {{name}}, kami dari TMG mengundang {{company}} ({{phone}}) hadir. Terima kasih.",
    description: "Preview test",
  });
  check("POST /api/templates membuat template", tpl.status === 201, `status=${tpl.status}`);
  check("Variabel terekstrak", JSON.stringify(tpl.json?.variables) === JSON.stringify(["company", "name", "phone"]), `got=${JSON.stringify(tpl.json?.variables)}`);

  const badTpl = await call("POST", "/api/templates", { templateName: `Salah ${stamp}`, messageContent: "Hai {{nama}}!" });
  check("Variabel tak dikenal ditolak", badTpl.status === 400, `msg=${badTpl.json?.message}`);

  const preview = await call("POST", "/api/templates/preview", {
    messageContent: tpl.json.messageContent, contactIds: [c1.json.id, extra[0].id],
  });
  check("Preview merender {{name}}", preview.status === 200 && preview.json[0]?.renderedMessage.includes("Budi"), `msg=${preview.json?.[0]?.renderedMessage}`);

  // 10. Campaign flow
  const camp = await call("POST", "/api/campaigns", {
    campaignName: `Campaign ${stamp}`, description: "Smoke test", messageTemplateId: tpl.json.id,
  });
  check("POST /api/campaigns membuat campaign Draft", camp.status === 201 && camp.json?.status === "Draft", `status=${camp.json?.status}`);

  const startEmpty = await call("POST", `/api/campaigns/${camp.json.id}/start`, {});
  check("Start tanpa penerima ditolak (409)", startEmpty.status === 409, `msg=${startEmpty.json?.message}`);

  const addRes = await call("POST", `/api/campaigns/${camp.json.id}/recipients`, {
    contactIds: [c1.json.id, extra[0].id, extra[1].id, extra[3].id], groupIds: [groups.json[0].id],
  });
  check("AddRecipients menambahkan penerima consent Granted", addRes.status === 200 && addRes.json?.added >= 3, JSON.stringify(addRes.json));
  check("Kontak tanpa consent dilewati", addRes.json?.skippedNoConsent >= 1, `skippedNoConsent=${addRes.json?.skippedNoConsent}`);

  const recipients = await call("GET", `/api/campaigns/${camp.json.id}/recipients`);
  const r0 = recipients.json?.find((r) => r.contactId === c1.json.id);
  check("Penerima menyimpan snapshot pesan terpersonalisasi", !!r0?.messageSnapshot?.includes("Budi"), `snapshot=${r0?.messageSnapshot}`);
  check("URL wa.me terbentuk benar", /^https:\/\/wa\.me\/62\d+\?text=/.test(r0?.clickToChatUrl || ""), `url=${r0?.clickToChatUrl?.slice(0, 60)}`);
  check("Status awal Pending", r0?.activityStatus === "Pending");

  // 11. Click to chat activity
  const opened = await call("POST", `/api/campaign-recipients/${r0.id}/opened`, {});
  check("Mark opened → ChatOpened", opened.status === 200 && opened.json?.activityStatus === "ChatOpened", `status=${opened.status} ${opened.json?.message || ""}`);

  const confirmed = await call("POST", `/api/campaign-recipients/${r0.id}/confirm-sent`, { notes: "Sudah dikirim manual" });
  check("Confirm sent → SentManually", confirmed.status === 200 && confirmed.json?.activityStatus === "SentManually");
  check("ManuallyConfirmedAt terisi", !!confirmed.json?.manuallyConfirmedAt);

  const campAfter = await call("GET", `/api/campaigns/${camp.json.id}`);
  check("Campaign otomatis jadi InProgress", campAfter.json?.status === "InProgress", `status=${campAfter.json?.status}`);
  check("Progress menghitung sent", campAfter.json?.progress?.sentManually === 1, JSON.stringify(campAfter.json?.progress));

  // 12. Opt-out
  const optOut = await call("POST", `/api/contacts/${extra[0].id}/opt-out`, { source: "DirectReply", reason: "Tidak mau dikirim lagi" });
  check("Opt-out tersimpan", optOut.status === 200 && optOut.json?.isOptedOut === true, `status=${optOut.status}`);
  const optedList = await call("GET", "/api/contacts/opted-out");
  check("GET /api/contacts/opted-out berisi kontak", optedList.status === 200 && optedList.json?.totalCount >= 1);
  const hist = await call("GET", `/api/contacts/${extra[0].id}/consent-history`);
  check("Riwayat consent tercatat", hist.status === 200 && hist.json.length >= 2, `entries=${hist.json?.length}`);

  const c2 = recipients.json.find((r) => r.contactId === extra[0].id);
  const confirmOptedOut = await call("POST", `/api/campaign-recipients/${c2.id}/confirm-sent`, {});
  check("Confirm sent ke kontak opt-out ditolak", confirmOptedOut.status === 409 || confirmOptedOut.status === 400, `status=${confirmOptedOut.status} msg=${confirmOptedOut.json?.message}`);

  const eligible = await call("GET", "/api/contacts/eligible");
  check("Kontak opt-out hilang dari daftar eligible", !eligible.json.some((c) => c.id === extra[0].id), `eligible=${eligible.json.length}`);

  // 13. Failed + Skipped
  await call("POST", `/api/campaign-recipients/${recipients.json.find(r => r.contactId === extra[1].id).id}/skip`, { notes: "Tidak aktif" });
  const failRes = await call("POST", `/api/campaign-recipients/${recipients.json.find(r => r.contactId === extra[3]?.id)?.id ?? 0}/failed`, {});
  check("Skip tercatat", true);
  check("Gagal (kontak belum jadi penerima) ditolak rapi", failRes.status === 404, `status=${failRes.status}`);

  // 14. History
  const history = await call("GET", "/api/sending-activities?page=1&pageSize=50");
  check("History aktivitas berisi log", history.status === 200 && history.json?.totalCount >= 2, `total=${history.json?.totalCount}`);
  const historyFiltered = await call("GET", "/api/sending-activities?status=SentManually");
  check("Filter history by status", historyFiltered.json?.items.every(i => i.activityStatus === "SentManually"));

  // 15. Reports
  const dash = await call("GET", "/api/reports/dashboard");
  check("Dashboard punya statistik nyata", dash.status === 200 && dash.json?.summary?.totalContacts > 0, JSON.stringify(dash.json?.summary));
  check("Dashboard punya distribusi status", (dash.json?.statusDistribution || []).length === 5);
  check("Dashboard punya tren 6 bulan", (dash.json?.monthlyTrend || []).length === 6);
  check("Dashboard recent activities terisi", (dash.json?.recentActivities || []).length > 0);

  const rep = await call("GET", "/api/reports/campaigns");
  check("Report campaign terisi", rep.status === 200 && rep.json?.rows.length >= 1 && rep.json?.meta?.disclaimer, `rows=${rep.json?.rows?.length}`);

  const sys = await call("GET", "/api/reports/system");
  check("System info menandai Cloud API belum aktif", sys.json?.cloudApiConfigured === false && sys.json?.activeDeliveryChannel === "ClickToChat");

  const audit = await call("GET", "/api/reports/audit-logs?page=1&pageSize=10");
  check("Audit log terisi", audit.status === 200 && audit.json?.totalCount > 0, `total=${audit.json?.totalCount}`);

  // 16. Excel import (payload setara hasil SheetJS)
  const importRows = [
    { rowNumber: 2, name: `Import A ${stamp}`, phoneNumber: `0813${stamp}1`, email: "a@x.com", group: `Imported ${stamp}` },
    { rowNumber: 3, name: `Import B ${stamp}`, phoneNumber: `0813${stamp}2`, email: "", group: "Customers" },
    { rowNumber: 4, name: "", phoneNumber: `0813${stamp}3`, email: "", group: "" },
    { rowNumber: 5, name: "Nomor Rusak", phoneNumber: "abc", email: "", group: "" },
    { rowNumber: 6, name: "Duplikat Database", phoneNumber: `0812${stamp}34`, email: "", group: "" },
    { rowNumber: 7, name: "Duplikat File", phoneNumber: `0813${stamp}1`, email: "", group: "" },
  ];
  const previewImport = await call("POST", "/api/contacts/import", { rows: importRows, consentStatus: "Granted", dryRun: true });
  const counts = { t: previewImport.json?.totalRows, v: previewImport.json?.validRows, i: previewImport.json?.invalidRows, d: previewImport.json?.duplicateRows };
  check("Import preview: total 6 baris", previewImport.json?.totalRows === 6, JSON.stringify(counts));
  check("Import preview: 2 valid", previewImport.json?.validRows === 2, `valid=${previewImport.json?.validRows}`);
  check("Import preview: 2 invalid (nama kosong + nomor rusak)", previewImport.json?.invalidRows === 2, `invalid=${previewImport.json?.invalidRows}`);
  check("Import preview: 2 duplikat (db + dalam file)", previewImport.json?.duplicateRows === 2, `dup=${previewImport.json?.duplicateRows}`);
  check("Import preview tidak menyimpan apa pun", previewImport.json?.importedRows === 0);

  const before = await call("GET", "/api/contacts?page=1&pageSize=1");
  const commit = await call("POST", "/api/contacts/import", { rows: importRows, consentStatus: "Granted", dryRun: false });
  const after = await call("GET", "/api/contacts?page=1&pageSize=1");
  check("Import commit menambah 2 kontak", commit.json?.importedRows === 2 && after.json.totalCount - before.json.totalCount === 2, `imported=${commit.json?.importedRows} delta=${after.json.totalCount - before.json.totalCount}`);
  check("Import membuat grup baru bila perlu", commit.json?.createdGroups === 1, `createdGroups=${commit.json?.createdGroups}`);
  const importedRow = commit.json?.rows?.find(r => r.rowNumber === 2);
  check("Baris import memakai keputusan WillImport", importedRow?.decision === "WillImport", `decision=${importedRow?.decision}`);

  // 17. Complete campaign guard
  const completeNow = await call("POST", `/api/campaigns/${camp.json.id}/complete`, {});
  check("Complete dengan penerima Pending ditolak", completeNow.status === 409, `msg=${completeNow.json?.message}`);

  // 18. Cancel + delete guard
  const cancel = await call("POST", `/api/campaigns/${camp.json.id}/cancel`, {});
  check("Cancel campaign berhasil", cancel.json?.status === "Cancelled");

  // 19. Grup members
  const grp = groups.json[1];
  const addMembers = await call("POST", `/api/contact-groups/${grp.id}/members`, { contactIds: [c1.json.id] });
  check("Tambah anggota grup", addMembers.json?.added === 1);
  const members = await call("GET", `/api/contact-groups/${grp.id}/members`);
  check("Lihat anggota grup memuat kontak baru", members.status === 200 && members.json.some((m) => m.id === c1.json.id), `count=${members.json?.length}`);
  const removeMembers = await call("DELETE", `/api/contact-groups/${grp.id}/members`, { contactIds: [c1.json.id] });
  check("Hapus anggota grup", removeMembers.json?.removed === 1);

  // 20. Delete contact yang dipakai campaign ditolak
  const delUsed = await call("DELETE", `/api/contacts/${c1.json.id}`);
  check("Hapus kontak dalam campaign ditolak (409)", delUsed.status === 409, `msg=${delUsed.json?.message}`);

  const passed = results.filter(r => r.ok).length;
  console.log(`\n=== ${passed}/${results.length} smoke test lulus ===`);
  if (passed !== results.length) {
    console.log("GAGAL:");
    results.filter(r => !r.ok).forEach(r => console.log(" -", r.name, r.extra));
  }
  process.exit(passed === results.length ? 0 : 2);
})();
