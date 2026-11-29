import { readFile } from "node:fs/promises";

const REFERENCE_DATE = process.env.MDMS_REFERENCE_DATE ?? "2026-11-28";
const REFERENCE_TIMESTAMP = `${REFERENCE_DATE}T12:00:00`;

const raw = await readFile(new URL("../db.json", import.meta.url), "utf8");
const db = JSON.parse(raw);

const errors = [];
const assert = (cond, msg) => {
  if (!cond) errors.push(msg);
};
const round2 = (n) => Math.round((n + Number.EPSILON) * 100) / 100;

// 1. Minimum quantities (Section 4)
assert(db.zones.length >= 4, `Expected >= 4 zones, got ${db.zones.length}`);
const admins = db.users.filter((u) => u.role === "ZoneAdmin");
const consumers = db.users.filter((u) => u.role === "Consumer");
const enterpriseAdmins = db.users.filter((u) => u.role === "EnterpriseAdmin");
assert(admins.length >= 4, `Expected >= 4 ZoneAdmins, got ${admins.length}`);
assert(enterpriseAdmins.length >= 1, "Expected >= 1 EnterpriseAdmin");
for (const z of db.zones) {
  const zConsumers = consumers.filter((c) => c.zoneId === z.zoneId);
  assert(zConsumers.length >= 12, `Zone ${z.zoneId} has ${zConsumers.length} consumers (< 12)`);
  assert(admins.some((a) => a.zoneId === z.zoneId && a.userId === z.adminUserId), `Zone ${z.zoneId} admin mismatch`);
}
assert(db.alerts.length >= 20, `Expected >= 20 alerts, got ${db.alerts.length}`);
assert(db.notifications.length >= 15, `Expected >= 15 notifications, got ${db.notifications.length}`);
assert(db.auditLogs.length >= 30, `Expected >= 30 auditLogs, got ${db.auditLogs.length}`);

// 2. Unique IDs & foreign keys
const checkUnique = (arr, key, label) => {
  const seen = new Set();
  for (const item of arr) {
    const val = item[key];
    if (seen.has(val)) errors.push(`Duplicate ${label}.${key}: ${val}`);
    seen.add(val);
  }
  return seen;
};

const zoneIds = checkUnique(db.zones, "zoneId", "zones");
const userIds = checkUnique(db.users, "userId", "users");
const meterIds = checkUnique(db.meters, "meterId", "meters");
const billIds = checkUnique(db.bills, "billId", "bills");
checkUnique(db.billDays, "billDayId", "billDays");
checkUnique(db.meterDailyReadings, "dailyReadingId", "meterDailyReadings");
checkUnique(db.meterReadings, "readingId", "meterReadings");
checkUnique(db.consumptionSeries, "seriesId", "consumptionSeries");
checkUnique(db.alerts, "alertId", "alerts");
checkUnique(db.notifications, "notificationId", "notifications");
checkUnique(db.auditLogs, "logId", "auditLogs");

// 3. Meter ownership & zone consistency
const userMap = new Map(db.users.map((u) => [u.userId, u]));
const meterMap = new Map(db.meters.map((m) => [m.meterId, m]));
let multiMeterCustomers = 0;
for (const c of consumers) {
  const owned = db.meters.filter((m) => m.ownerUserId === c.userId);
  assert(owned.length >= 1, `Customer ${c.userId} owns 0 meters`);
  if (owned.length > 1) multiMeterCustomers += 1;
  for (const m of owned) {
    assert(m.zoneId === c.zoneId, `Meter ${m.meterId} zoneId ${m.zoneId} != owner zoneId ${c.zoneId}`);
  }
}
assert(multiMeterCustomers >= 4, `Expected multi-meter customers, got ${multiMeterCustomers}`);

for (const m of db.meters) {
  assert(userIds.has(m.ownerUserId), `Orphan meter owner ${m.ownerUserId}`);
  assert(zoneIds.has(m.zoneId), `Orphan meter zone ${m.zoneId}`);
}

// 4. Bills & billDays reconciliation + 12 months per customer
const billDaysByBill = new Map();
for (const bd of db.billDays) {
  assert(billIds.has(bd.billId), `Orphan billDay billId ${bd.billId}`);
  assert(meterIds.has(bd.meterId), `Orphan billDay meterId ${bd.meterId}`);
  if (!billDaysByBill.has(bd.billId)) billDaysByBill.set(bd.billId, []);
  billDaysByBill.get(bd.billId).push(bd);
}

const billStatuses = new Set();
for (const c of consumers) {
  const cBills = db.bills.filter((b) => b.userId === c.userId);
  assert(cBills.length >= 12, `Customer ${c.userId} has ${cBills.length} bills (< 12)`);
}

for (const b of db.bills) {
  billStatuses.add(b.status);
  const days = billDaysByBill.get(b.billId) ?? [];
  const sumCost = round2(days.reduce((s, d) => s + d.cost, 0));
  const sumKwh = round2(days.reduce((s, d) => s + d.consumption, 0));
  assert(Math.abs(sumCost - b.energyCharge) < 0.02, `Bill ${b.billId} energyCharge ${b.energyCharge} != sum(billDays.cost) ${sumCost}`);
  assert(Math.abs(sumKwh - b.totalConsumption) < 0.02, `Bill ${b.billId} totalConsumption ${b.totalConsumption} != sum(billDays.consumption) ${sumKwh}`);
  const expectedTotal = round2(b.energyCharge + b.fixedCharge + b.taxAmount);
  assert(Math.abs(expectedTotal - b.totalAmount) < 0.02, `Bill ${b.billId} totalAmount ${b.totalAmount} != ${expectedTotal}`);

  if (b.status === "Paid") {
    assert(b.paidOn !== null && b.paidOn <= REFERENCE_DATE, `Paid bill ${b.billId} invalid paidOn ${b.paidOn}`);
  } else {
    assert(b.paidOn === null, `Unpaid bill ${b.billId} has paidOn ${b.paidOn}`);
  }
  if (b.status === "Pending") {
    assert(b.dueDate >= REFERENCE_DATE, `Pending bill ${b.billId} has past dueDate ${b.dueDate}`);
  }
  if (b.status === "Overdue") {
    assert(b.dueDate < REFERENCE_DATE, `Overdue bill ${b.billId} has future dueDate ${b.dueDate}`);
  }
}
assert(billStatuses.has("Paid") && billStatuses.has("Pending") && billStatuses.has("Overdue"), "Missing bill status variety");

// 5. No future readings & hourly/daily reconciliation
const dailyMap = new Map(db.meterDailyReadings.map((d) => [`${d.meterId}|${d.readingDate}`, d]));
for (const d of db.meterDailyReadings) {
  assert(d.readingDate <= REFERENCE_DATE, `Future daily reading ${d.readingDate}`);
  assert(d.consumption >= 0, `Negative daily consumption on meter ${d.meterId}`);
}
for (const r of db.meterReadings) {
  assert(r.readingTime <= REFERENCE_TIMESTAMP, `Future hourly reading ${r.readingTime}`);
}
// Check every meter has daily readings and active meters have hourly readings
for (const m of db.meters) {
  const mDaily = db.meterDailyReadings.filter((d) => d.meterId === m.meterId);
  const mHourly = db.meterReadings.filter((r) => r.meterId === m.meterId);
  assert(mDaily.length >= 365, `Meter ${m.meterId} has only ${mDaily.length} daily readings`);
  const latestDaily = mDaily[mDaily.length - 1];
  assert(Math.abs(m.lastReading - latestDaily.meterReading) < 0.01, `Meter ${m.meterId} lastReading ${m.lastReading} != latest daily ${latestDaily.meterReading}`);
  if (m.status === "Active") {
    assert(mHourly.length >= 100, `Active meter ${m.meterId} has only ${mHourly.length} hourly readings`);
    const latestHourly = mHourly[mHourly.length - 1];
    assert(Math.abs(m.lastReading - latestHourly.readingValue) < 0.01, `Meter ${m.meterId} lastReading ${m.lastReading} != latest hourly ${latestHourly.readingValue}`);
  }
}

// 6. Cross-scope consumptionSeries consistency (Enterprise == sum of Zones == sum of Users)
for (const tr of ["Day", "Week", "Month", "Year"]) {
  const entBuckets = db.consumptionSeries.filter((s) => s.scope === "enterprise" && s.timeRange === tr);
  const zoneBuckets = db.consumptionSeries.filter((s) => s.scope === "zone" && s.timeRange === tr);
  const userBuckets = db.consumptionSeries.filter((s) => s.scope === "user" && s.timeRange === tr);
  for (const eb of entBuckets) {
    const zSum = round2(zoneBuckets.filter((z) => z.bucketIndex === eb.bucketIndex).reduce((s, x) => s + x.currentKwh, 0));
    const uSum = round2(userBuckets.filter((u) => u.bucketIndex === eb.bucketIndex).reduce((s, x) => s + x.currentKwh, 0));
    assert(Math.abs(eb.currentKwh - zSum) < 0.1, `Enterprise vs Zone mismatch (${tr} bucket ${eb.bucketIndex}): ${eb.currentKwh} vs ${zSum}`);
    assert(Math.abs(eb.currentKwh - uSum) < 0.1, `Enterprise vs User mismatch (${tr} bucket ${eb.bucketIndex}): ${eb.currentKwh} vs ${uSum}`);
  }
}

// 7. Alerts across all 4 zones, notifications, auditLogs, user years & statuses
for (const z of db.zones) {
  const zAlerts = db.alerts.filter((a) => a.zoneId === z.zoneId);
  assert(zAlerts.length >= 5, `Zone ${z.zoneId} has only ${zAlerts.length} alerts`);
}
assert(new Set(db.alerts.map((a) => a.severity)).size === 3, "Alerts missing severity variety");
assert(new Set(db.alerts.map((a) => a.status)).size === 3, "Alerts missing status variety");

const notifReadStates = new Set(db.notifications.map((n) => n.isRead));
assert(notifReadStates.has(true) && notifReadStates.has(false), "Notifications missing read/unread mix");
assert(new Set(db.notifications.map((n) => n.type)).size >= 4, "Notifications missing type variety");

const auditStatuses = new Set(db.auditLogs.map((l) => l.status));
assert(auditStatuses.size >= 3, `AuditLogs only have statuses: ${[...auditStatuses]}`);

const userYears = new Set(db.users.map((u) => u.createdAt.slice(0, 4)));
assert(userYears.size >= 3, `Users only span years: ${[...userYears]}`);
assert(db.users.some((u) => u.status === "Deactivated"), "No deactivated users");

// 8. Settings
assert(db.zoneSettings.length === db.zones.length, "zoneSettings count mismatch");
assert(db.enterpriseSettings.length === 1, "enterpriseSettings count mismatch");

if (errors.length > 0) {
  console.error("VALIDATION FAILED:\n" + errors.slice(0, 30).join("\n"));
  process.exit(1);
}

console.log("ALL VALIDATIONS PASSED!");
console.log("Summary:", {
  zones: db.zones.length,
  users: db.users.length,
  meters: db.meters.length,
  bills: db.bills.length,
  billDays: db.billDays.length,
  meterDailyReadings: db.meterDailyReadings.length,
  meterReadings: db.meterReadings.length,
  consumptionSeries: db.consumptionSeries.length,
  alerts: db.alerts.length,
  notifications: db.notifications.length,
  auditLogs: db.auditLogs.length,
  zoneSettings: db.zoneSettings.length,
  enterpriseSettings: db.enterpriseSettings.length,
  userYears: [...userYears].sort(),
  auditStatuses: [...auditStatuses],
});
