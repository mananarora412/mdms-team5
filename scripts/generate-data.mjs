import { writeFile } from "node:fs/promises";

// Keep this mock dataset aligned with backend/MDMS.Api/database/MDMS_DB.sql
// and seed_data.sql. JSON uses camelCase SQL column names and numeric keys.
const db = {
  zones: [],
  users: [],
  meters: [],
  bills: [],
  billDays: [],
  meterReadings: [],
  alerts: [],
  notifications: [],
  auditLogs: [],
  zoneSettings: [],
  enterpriseSettings: [],
};

const cities = ["Mangalore", "Udupi", "Surathkal", "Mulki"];
const citySlugs = ["mangalore", "udupi", "surathkal", "mulki"];
const pincodes = ["575001", "576101", "575014", "574154"];
const zones = cities.map((city, index) => ({
  zoneId: index + 1,
  zoneName: city,
  location: city,
  pincode: pincodes[index],
  description: `${city} electricity distribution zone`,
  status: "Active",
  createdAt: "2026-11-26T09:00:00",
  adminUserId: null,
}));
db.zones.push(...zones);

const emails = [];
for (let zoneIndex = 0; zoneIndex < zones.length; zoneIndex += 1) {
  const zoneNo = zoneIndex + 1;
  const city = cities[zoneIndex];
  const citySlug = citySlugs[zoneIndex];
  const adminId = db.users.length + 1;
  const admin = {
    userId: adminId,
    zoneId: zoneNo,
    fullName: `${city} Zone Admin`,
    email: `mdms.demo.admin.${citySlug}@example.com`,
    phone: `987650000${zoneNo}`,
    role: "ZoneAdmin",
    status: "Active",
    createdAt: "2026-11-26T09:00:00",
  };
  db.users.push(admin);
  emails.push(admin.email);
  zones[zoneIndex].adminUserId = adminId;

  for (let customerNo = 1; customerNo <= 12; customerNo += 1) {
    const userId = db.users.length + 1;
    const customerEmail = `mdms.demo.${citySlug}${String(customerNo).padStart(2, "0")}@example.com`;
    db.users.push({
      userId,
      zoneId: zoneNo,
      fullName: `${zones[zoneIndex].zoneName} Customer ${String(customerNo).padStart(2, "0")}`,
      email: customerEmail,
      phone: `987650${String(zoneNo).padStart(2, "0")}${String(customerNo).padStart(2, "2")}`,
      role: "Consumer",
      status: "Active",
      createdAt: "2026-11-26T09:00:00",
    });
    emails.push(customerEmail);
  }
}

const customers = db.users.filter((user) => user.role === "Consumer");
for (const user of customers) {
  const zone = zones[user.zoneId - 1];
  const customerNo = customers.filter((candidate) => candidate.zoneId === user.zoneId).indexOf(user) + 1;
  const meterCount = customerNo === 1 || customerNo === 5 || customerNo === 9 ? 2 : 1;
  for (let suffix = 1; suffix <= meterCount; suffix += 1) {
    const meterId = db.meters.length + 1;
    db.meters.push({
      meterId,
      ownerUserId: user.userId,
      zoneId: user.zoneId,
      meterNumber: `MDMS-${String(user.userId * 10 + suffix).padStart(5, "0")}`,
      address: `House ${customerNo + user.zoneId * 100}, Street ${customerNo}, ${zone.location}`,
      status: customerNo === 12 && suffix === 1 ? "Deactivated" : "Active",
      installedDate: new Date(Date.UTC(2026, 10, 26 - ((user.userId * 3) % 900))).toISOString().slice(0, 10),
      tariffCategory: customerNo % 3 === 0 ? "Commercial" : "Domestic",
      lastReading: 1000 + user.userId * 37,
    });
  }
}

const enterpriseAdmin = {
  userId: db.users.length + 1,
  zoneId: null,
  fullName: "Enterprise Admin",
  email: "mdms.demo.enterprise@example.com",
  phone: "9876500099",
  role: "EnterpriseAdmin",
  status: "Active",
  createdAt: "2026-11-26T09:00:00",
};
db.users.push(enterpriseAdmin);
emails.push(enterpriseAdmin.email);

const monthStart = new Date(Date.UTC(2025, 10, 1));
for (const user of customers) {
  for (let monthOffset = 0; monthOffset < 12; monthOffset += 1) {
    const billingMonth = new Date(Date.UTC(2025, 10 + monthOffset, 1));
    const dueDate = new Date(Date.UTC(billingMonth.getUTCFullYear(), billingMonth.getUTCMonth() + 1, 15));
    const state = (user.userId + monthOffset) % 5;
    const billId = db.bills.length + 1;
    db.bills.push({
      billId,
      userId: user.userId,
      billingMonth: billingMonth.toISOString().slice(0, 10),
      totalAmount: Number((900 + ((user.userId * 31 + monthOffset * 47) % 2400)).toFixed(2)),
      dueDate: dueDate.toISOString().slice(0, 10),
      status: state <= 2 ? "Paid" : state === 3 ? "Pending" : "Overdue",
      paidOn: state <= 2
        ? new Date(Date.UTC(billingMonth.getUTCFullYear(), billingMonth.getUTCMonth() + 1, 6)).toISOString().slice(0, 10)
        : null,
      createdAt: "2026-11-26T09:00:00",
    });

    const daysInMonth = new Date(Date.UTC(billingMonth.getUTCFullYear(), billingMonth.getUTCMonth() + 1, 0)).getUTCDate();
    let runningReading = 1000;
    for (let day = 1; day <= daysInMonth; day += 1) {
      const consumption = Number((4 + ((user.userId * 7 + (billingMonth.getUTCMonth() + 1) * 3 + day) % 120) / 10).toFixed(2));
      runningReading = Number((runningReading + consumption).toFixed(2));
      db.billDays.push({
        billDayId: db.billDays.length + 1,
        billId,
        readingDate: new Date(Date.UTC(billingMonth.getUTCFullYear(), billingMonth.getUTCMonth(), day)).toISOString().slice(0, 10),
        meterReading: runningReading,
        consumption,
        cost: Number((consumption * 6.5).toFixed(2)),
      });
    }
  }
}

const sampleMeterId = 1;
for (let hour = 0; hour < 24; hour += 1) {
  db.meterReadings.push({
    readingId: hour + 1,
    meterId: sampleMeterId,
    readingTime: new Date(Date.UTC(2026, 10, 20, hour)).toISOString().slice(0, 19),
    readingValue: Number((5000 + hour * 0.75).toFixed(2)),
    consumption: 0.75,
  });
}
db.meters[sampleMeterId - 1].lastReading = db.meterReadings.at(-1).readingValue;

for (const meter of db.meters.slice(0, 24)) {
  const number = meter.meterId;
  const zone = zones[meter.zoneId - 1];
  db.alerts.push({
    alertId: number,
    zoneId: meter.zoneId,
    meterId: meter.meterId,
    title: `${number % 3 === 0 ? "High consumption detected" : number % 3 === 1 ? "Unusual meter reading" : "Meter communication issue"} - ${zone.zoneName}`,
    description: `Automatically generated Phase 1 demo alert for meter ${meter.meterNumber}.`,
    severity: number % 4 === 0 ? "Critical" : number % 4 === 1 || number % 4 === 2 ? "Warning" : "Info",
    status: number % 4 === 0 ? "Open" : number % 4 === 1 ? "Acknowledged" : "Resolved",
    createdAt: new Date(Date.UTC(2026, 10, 26, 9 - number * 5)).toISOString().slice(0, 19),
  });
}

for (const [index, user] of customers.slice(0, 20).entries()) {
  db.notifications.push({
    notificationId: index + 1,
    userId: user.userId,
    title: index % 3 === 0 ? "Bill payment reminder" : index % 3 === 1 ? "Monthly bill generated" : "Meter reading recorded",
    message: "This is a sample notification generated for the MDMS Phase 1 demonstration.",
    type: index % 3 === 0 ? "Payment" : index % 3 === 1 ? "Billing" : "Meter",
    isRead: (index + 1) % 2 === 0,
    createdAt: new Date(Date.UTC(2026, 10, 26 - (index + 1))).toISOString().slice(0, 19),
  });
}

for (let index = 0; index < 40; index += 1) {
  const number = index + 1;
  const user = db.users[index % db.users.length];
  const actions = ["Viewed", "Generated", "Logged in", "Updated profile"];
  const resources = ["Meter", "Bill", "Authentication", "User Profile"];
  db.auditLogs.push({
    logId: number,
    userId: user.userId,
    action: actions[number % 4],
    resource: resources[number % 4],
    status: "Success",
    timestamp: new Date(Date.UTC(2026, 10, 26, 9 - number * 2)).toISOString().slice(0, 19),
  });
}

zones.forEach((zone) => db.zoneSettings.push({
  settingId: zone.zoneId,
  zoneId: zone.zoneId,
  highConsumptionThreshold: 25,
  lowConsumptionThreshold: 2,
  abnormalReadingFrequency: 3,
  inactiveMeterDuration: 30,
  emailNotifications: true,
  smsNotifications: false,
}));

db.enterpriseSettings.push({
  settingId: 1,
  dataRetentionPeriod: 365,
  autoLogoutTimer: 15,
  auditLogRetention: 180,
  timeZone: "Asia/Kolkata",
  defaultLanguage: "English",
  currency: "INR",
  emailNotifications: true,
  smsNotifications: false,
});

// Avoid unused variables while keeping the fixture's unique emails explicit.
if (new Set(emails).size !== emails.length) throw new Error("Duplicate seed email");
if (monthStart.toISOString().slice(0, 10) !== "2025-11-01") throw new Error("Unexpected seed month");

await writeFile(new URL("../db.json", import.meta.url), `${JSON.stringify(db, null, 2)}\n`);
console.log(`Wrote mock data: ${Object.entries(db).map(([key, rows]) => `${key}=${rows.length}`).join(", ")}`);
