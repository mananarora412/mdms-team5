import { writeFile } from "node:fs/promises";

// Deterministic seed & consistent reference date (configurable via env for reproducibility)
const SEED = Number(process.env.MDMS_SEED ?? 20261128);
const REFERENCE_DATE_STR = process.env.MDMS_REFERENCE_DATE ?? "2026-11-28";
const REFERENCE_HOUR = 12; // 12:00 UTC/local reference cut-off (no future readings after this hour)
const REFERENCE_TIMESTAMP = `${REFERENCE_DATE_STR}T${String(REFERENCE_HOUR).padStart(2, "0")}:00:00`;

function createRng(seed) {
  let state = seed >>> 0;
  return () => {
    state += 0x6d2b79f5;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t ^= t + Math.imul(t ^ (t >>> 7), 61 | t);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const rng = createRng(SEED);
const round2 = (n) => Math.round((n + Number.EPSILON) * 100) / 100;

function parseUtcDate(dateStr) {
  const [y, m, d] = dateStr.split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d));
}

function formatDate(date) {
  return date.toISOString().slice(0, 10);
}

function addDays(date, days) {
  const d = new Date(date.getTime());
  d.setUTCDate(d.getUTCDate() + days);
  return d;
}

function addMonths(date, months) {
  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() + months, 1));
}

function daysInMonth(year, monthIndex) {
  return new Date(Date.UTC(year, monthIndex + 1, 0)).getUTCDate();
}

const refDate = parseUtcDate(REFERENCE_DATE_STR);
const currentMonthStart = new Date(Date.UTC(refDate.getUTCFullYear(), refDate.getUTCMonth(), 1));
// 12 completed billing months: e.g. 2025-11-01 through 2026-10-01
const completedBillingMonths = Array.from({ length: 12 }, (_, idx) =>
  addMonths(currentMonthStart, idx - 12),
);
const historyStartDate = completedBillingMonths[0]; // 2025-11-01
const totalHistoryDays =
  Math.round((refDate.getTime() - historyStartDate.getTime()) / 86400000) + 1; // inclusive of REFERENCE_DATE_STR

const db = {
  zones: [],
  users: [],
  meters: [],
  bills: [],
  billDays: [],
  meterDailyReadings: [],
  meterReadings: [],
  consumptionSeries: [],
  alerts: [],
  notifications: [],
  auditLogs: [],
  zoneSettings: [],
  enterpriseSettings: [],
};

const customerFirstNames = [
  "Ananya", "Aarav", "Diya", "Ishaan", "Meera", "Rohan",
  "Saanvi", "Kabir", "Aditi", "Vihaan", "Nisha", "Arjun",
];
const customerLastNames = [
  "Shetty", "Pai", "Rao", "Bhat", "Kamath", "Acharya", "Hegde", "Nayak",
  "Sharma", "Kulkarni", "Naik", "Kumar", "Poojary", "Mallya", "Prabhu", "Joshi",
];

// ---------------------------------------------------------------------------
// 1. Zones (4 zones)
// ---------------------------------------------------------------------------
const zoneConfigs = [
  {
    zoneName: "Mangalore",
    slug: "mangalore",
    pincode: "575001",
    zoneFactor: 1.12,
    createdAt: "2024-01-15T09:00:00",
    status: "Active",
  },
  {
    zoneName: "Udupi",
    slug: "udupi",
    pincode: "576101",
    zoneFactor: 1.0,
    createdAt: "2024-02-10T09:00:00",
    status: "Active",
  },
  {
    zoneName: "Surathkal",
    slug: "surathkal",
    pincode: "575014",
    zoneFactor: 1.06,
    createdAt: "2024-04-05T09:00:00",
    status: "Active",
  },
  {
    zoneName: "Mulki",
    slug: "mulki",
    pincode: "574154",
    zoneFactor: 0.92,
    createdAt: "2025-01-20T09:00:00",
    status: "Active",
  },
];

for (let i = 0; i < zoneConfigs.length; i += 1) {
  const cfg = zoneConfigs[i];
  const zoneId = i + 1;
  db.zones.push({
    id: String(zoneId),
    zoneId,
    zoneName: cfg.zoneName,
    location: cfg.zoneName,
    pincode: cfg.pincode,
    description: `${cfg.zoneName} electricity distribution zone`,
    status: cfg.status,
    createdAt: cfg.createdAt,
    adminUserId: null,
  });
}

// ---------------------------------------------------------------------------
// 2. Users (4 ZoneAdmins, 48 Consumers across 2024-2026, 1 EnterpriseAdmin)
// ---------------------------------------------------------------------------
const emails = [];
const creationYears = [2024, 2025, 2026];

for (let zoneIndex = 0; zoneIndex < db.zones.length; zoneIndex += 1) {
  const zone = db.zones[zoneIndex];
  const cfg = zoneConfigs[zoneIndex];
  const adminId = db.users.length + 1;
  const admin = {
    id: String(adminId),
    userId: adminId,
    zoneId: zone.zoneId,
    fullName: `${cfg.zoneName} Zone Admin`,
    email: `mdms.demo.admin.${cfg.slug}@example.com`,
    phone: `987650000${zone.zoneId}`,
    role: "ZoneAdmin",
    status: "Active",
    emailNotifications: true,
    smsNotifications: zone.zoneId % 2 === 1,
    createdAt: cfg.createdAt,
    lastSynced: REFERENCE_TIMESTAMP,
  };
  db.users.push(admin);
  emails.push(admin.email);
  zone.adminUserId = adminId;

  for (let customerNo = 1; customerNo <= 12; customerNo += 1) {
    const userId = db.users.length + 1;
    const nameIndex = customerNo - 1;
    const customerFirstName = customerFirstNames[nameIndex % customerFirstNames.length];
    const customerLastName = customerLastNames[(nameIndex + zoneIndex * 4) % customerLastNames.length];
    const customerEmail = `${customerFirstName}.${customerLastName}@example.com`.toLowerCase();
    // Distribute creation dates across 2024, 2025, 2026 (all before historyStartDate or early 2026 for recent signups)
    const yearIdx = (customerNo + zoneIndex) % creationYears.length;
    const createdYear = creationYears[yearIdx];
    const createdMonth = ((customerNo * 2 + zoneIndex) % 10) + 1; // Jan..Oct
    const createdDay = ((customerNo * 3 + zoneIndex) % 25) + 1;
    const createdAt = `${createdYear}-${String(createdMonth).padStart(2, "0")}-${String(createdDay).padStart(2, "0")}T09:30:00`;

    // Keep customer 1 (demo user) always Active; deactivate customers 11 & 12 in select zones (total 6 deactivated consumers)
    const isDeactivated =
      customerNo === 12 || (customerNo === 11 && (zone.zoneId === 2 || zone.zoneId === 4));

    db.users.push({
      id: String(userId),
      userId,
      zoneId: zone.zoneId,
      fullName: `${customerFirstName} ${customerLastName}`,
      email: customerEmail,
      phone: `987650${String(zone.zoneId).padStart(2, "0")}${String(customerNo).padStart(2, "0")}`,
      role: "Consumer",
      status: isDeactivated ? "Deactivated" : "Active",
      emailNotifications: customerNo % 5 !== 0,
      smsNotifications: customerNo % 2 === 0,
      createdAt,
      lastSynced: isDeactivated ? "2026-10-15T18:00:00" : REFERENCE_TIMESTAMP,
    });
    emails.push(customerEmail);
  }
}

const enterpriseAdminId = db.users.length + 1;
const enterpriseAdmin = {
  id: String(enterpriseAdminId),
  userId: enterpriseAdminId,
  zoneId: null,
  fullName: "Enterprise Admin",
  email: "mdms.demo.enterprise@example.com",
  phone: "9876500099",
  role: "EnterpriseAdmin",
  status: "Active",
  emailNotifications: true,
  smsNotifications: true,
  createdAt: "2024-01-01T09:00:00",
  lastSynced: REFERENCE_TIMESTAMP,
};
db.users.push(enterpriseAdmin);
emails.push(enterpriseAdmin.email);

if (new Set(emails).size !== emails.length) {
  throw new Error("Duplicate seed email");
}

const customers = db.users.filter((u) => u.role === "Consumer");
if (new Set(customers.map((customer) => customer.fullName.toLowerCase())).size !== customers.length) {
  throw new Error("Duplicate seed customer name");
}
const TARIFF_RATES = { Domestic: 6.5, Commercial: 8.5 };

// ---------------------------------------------------------------------------
// 3. Meters (60 meters: customers 1, 5, 9 in each zone own 2 meters)
// ---------------------------------------------------------------------------
for (const user of customers) {
  const zone = db.zones[user.zoneId - 1];
  const zoneCustomers = customers.filter((c) => c.zoneId === user.zoneId);
  const customerNo = zoneCustomers.indexOf(user) + 1;
  const meterCount = customerNo === 1 || customerNo === 5 || customerNo === 9 ? 2 : 1;

  for (let suffix = 1; suffix <= meterCount; suffix += 1) {
    const meterId = db.meters.length + 1;
    const isDeactivated = user.status === "Deactivated" || (customerNo === 10 && suffix === 1 && user.zoneId % 2 === 1);
    const tariffCategory =
      (customerNo % 3 === 0 || (meterCount === 2 && suffix === 2 && customerNo === 5))
        ? "Commercial"
        : "Domestic";

    // Installed before historyStartDate so all historical readings are valid
    const installDaysBefore = 120 + ((user.userId * 17 + suffix * 43) % 550);
    const installedDate = formatDate(addDays(historyStartDate, -installDaysBefore));

    db.meters.push({
      id: String(meterId),
      meterId,
      ownerUserId: user.userId,
      zoneId: user.zoneId,
      meterNumber: `MDMS-${String(user.userId * 10 + suffix).padStart(5, "0")}`,
      address: `House ${customerNo + user.zoneId * 100}, Street ${customerNo}, ${zone.location}`,
      status: isDeactivated ? "Deactivated" : "Active",
      installedDate,
      tariffCategory,
      lastReading: 0, // populated from actual latest reading below
      lastSynced: isDeactivated ? "2026-10-15T18:00:00" : REFERENCE_TIMESTAMP,
      dataSource: "Smart Meter AMI Gateway",
    });
  }
}

// ---------------------------------------------------------------------------
// 4. Realistic Consumption Engine (Daily + Recent 7-Day Hourly)
// ---------------------------------------------------------------------------
// Normalized 24-hour diurnal profiles (sum = 1.0)
const DOMESTIC_HOURLY_WEIGHTS = [
  0.022, 0.018, 0.016, 0.015, 0.017, 0.025, 0.042, 0.058,
  0.055, 0.045, 0.040, 0.038, 0.042, 0.040, 0.036, 0.038,
  0.045, 0.062, 0.082, 0.090, 0.078, 0.058, 0.040, 0.024,
];
const COMMERCIAL_HOURLY_WEIGHTS = [
  0.015, 0.014, 0.013, 0.013, 0.015, 0.022, 0.035, 0.052,
  0.068, 0.076, 0.078, 0.076, 0.070, 0.072, 0.074, 0.072,
  0.065, 0.055, 0.042, 0.030, 0.022, 0.018, 0.016, 0.016,
];

// Monthly seasonality multipliers (Jan=0 .. Dec=11) for coastal Karnataka (Mangalore/Udupi)
const MONTH_SEASONALITY = [0.95, 1.0, 1.12, 1.24, 1.28, 1.05, 0.92, 0.90, 0.96, 1.04, 1.02, 0.98];

// Map for fast lookup: `${meterId}|${dateStr}` -> dailyReading record
const dailyByMeterAndDate = new Map();
// Map for hourly readings of last 7 days: `${meterId}|${dateStr}` -> array of hourly records
const hourlyByMeterAndDate = new Map();

const hourlyStartDate = addDays(refDate, -6); // 7 days: Nov 22 .. Nov 28

for (const meter of db.meters) {
  const zoneCfg = zoneConfigs[meter.zoneId - 1];
  const baseDailyKwh =
    meter.tariffCategory === "Commercial"
      ? 22 + rng() * 18
      : 6.5 + rng() * 6.5;

  let cumulativeReading = round2(1200 + rng() * 2500);
  let prevDailyConsumption = null;

  // Deactivated meters stop recording after 2026-10-15
  const deactivatedCutoff = "2026-10-15";

  for (let dayOffset = 0; dayOffset < totalHistoryDays; dayOffset += 1) {
    const dateObj = addDays(historyStartDate, dayOffset);
    const dateStr = formatDate(dateObj);
    const isToday = dateStr === REFERENCE_DATE_STR;
    const isRecentHourlyWindow = dateObj >= hourlyStartDate;

    const monthFactor = MONTH_SEASONALITY[dateObj.getUTCMonth()];
    const dayOfWeek = dateObj.getUTCDay(); // 0=Sun..6=Sat
    const weekdayFactor =
      meter.tariffCategory === "Commercial"
        ? dayOfWeek === 0
          ? 0.62
          : 1.06
        : dayOfWeek === 0 || dayOfWeek === 6
          ? 1.14
          : 0.97;

    // Smooth sinusoidal multi-day weather wave + controlled noise
    const wave = 1 + 0.08 * Math.sin((dayOffset + meter.meterId * 5) * 0.35);
    const noise = 0.88 + rng() * 0.24;
    const isSpikeDay = meter.status === "Active" && rng() < 0.025;
    const spikeFactor = isSpikeDay ? 1.45 : 1.0;

    let dailyConsumption = 0;
    let note = "Normal reading";

    if (meter.status === "Deactivated" && dateStr > deactivatedCutoff) {
      dailyConsumption = 0;
      note = "Meter deactivated — no consumption";
    } else if (isRecentHourlyWindow) {
      // Derive daily total strictly as the sum of hourly readings!
      const weights =
        meter.tariffCategory === "Commercial"
          ? COMMERCIAL_HOURLY_WEIGHTS
          : DOMESTIC_HOURLY_WEIGHTS;
      const targetFullDayKwh =
        baseDailyKwh * zoneCfg.zoneFactor * monthFactor * weekdayFactor * wave * noise * spikeFactor;

      const maxHour = isToday ? REFERENCE_HOUR : 23;
      const dayHourlyRecords = [];

      for (let hour = 0; hour <= maxHour; hour += 1) {
        const hourNoise = 0.85 + rng() * 0.3;
        const hourConsumption =
          meter.status === "Deactivated" && dateStr > deactivatedCutoff
            ? 0
            : round2(targetFullDayKwh * weights[hour] * hourNoise);
        cumulativeReading = round2(cumulativeReading + hourConsumption);
        dailyConsumption = round2(dailyConsumption + hourConsumption);

        const readingTime = `${dateStr}T${String(hour).padStart(2, "0")}:00:00`;
        const readingRecord = {
          id: String(db.meterReadings.length + 1),
          readingId: db.meterReadings.length + 1,
          meterId: meter.meterId,
          userId: meter.ownerUserId,
          zoneId: meter.zoneId,
          readingTime,
          readingDate: dateStr,
          hour,
          readingValue: cumulativeReading,
          consumption: hourConsumption,
          readingDifference: hourConsumption,
          notes:
            hourConsumption > (meter.tariffCategory === "Commercial" ? 3.2 : 1.2)
              ? "Peak hour demand"
              : "Automated hourly telemetry",
        };
        db.meterReadings.push(readingRecord);
        dayHourlyRecords.push(readingRecord);
      }
      hourlyByMeterAndDate.set(`${meter.meterId}|${dateStr}`, dayHourlyRecords);

      if (isToday) {
        note = `Partial day reading (through ${String(REFERENCE_HOUR).padStart(2, "0")}:00)`;
      } else if (isSpikeDay) {
        note = "Elevated daily usage detected";
      } else if (dayOfWeek === 0 || dayOfWeek === 6) {
        note = "Weekend load profile";
      }
    } else {
      dailyConsumption = round2(
        baseDailyKwh * zoneCfg.zoneFactor * monthFactor * weekdayFactor * wave * noise * spikeFactor,
      );
      cumulativeReading = round2(cumulativeReading + dailyConsumption);

      if (isSpikeDay) {
        note = "Elevated daily usage detected";
      } else if (dayOfWeek === 0 || dayOfWeek === 6) {
        note = "Weekend load profile";
      }
    }

    const tariffRate = TARIFF_RATES[meter.tariffCategory];
    const cost = round2(dailyConsumption * tariffRate);
    const readingDifference =
      prevDailyConsumption === null ? 0 : round2(dailyConsumption - prevDailyConsumption);
    prevDailyConsumption = dailyConsumption;

    const dailyRecord = {
      id: String(db.meterDailyReadings.length + 1),
      dailyReadingId: db.meterDailyReadings.length + 1,
      meterId: meter.meterId,
      userId: meter.ownerUserId,
      zoneId: meter.zoneId,
      readingDate: dateStr,
      meterReading: cumulativeReading,
      consumption: dailyConsumption,
      readingDifference,
      tariffRate,
      cost,
      notes: note,
      dataSource: meter.dataSource,
      isPartial: isToday,
    };

    db.meterDailyReadings.push(dailyRecord);
    dailyByMeterAndDate.set(`${meter.meterId}|${dateStr}`, dailyRecord);
  }

  meter.lastReading = cumulativeReading;
}

// ---------------------------------------------------------------------------
// 5. Bills & BillDays (12 completed months per customer, reconciled to meterDailyReadings)
// ---------------------------------------------------------------------------
const FIXED_CHARGE_PER_METER = 75.0;
const TAX_RATE = 0.05; // 5% electricity duty/tax

for (const user of customers) {
  const userMeters = db.meters.filter((m) => m.ownerUserId === user.userId);
  const meterIds = userMeters.map((m) => m.meterId);

  for (let mIdx = 0; mIdx < completedBillingMonths.length; mIdx += 1) {
    const billingMonthDate = completedBillingMonths[mIdx];
    const billingMonthStr = formatDate(billingMonthDate);
    const year = billingMonthDate.getUTCFullYear();
    const monthIndex = billingMonthDate.getUTCMonth();
    const numDays = daysInMonth(year, monthIndex);

    // Bills are generated on the 1st of the following month
    const generatedDate = addMonths(billingMonthDate, 1);
    const createdAt = `${formatDate(generatedDate)}T00:00:00`;
    // Due date is 15th of the following month (latest bill due 2026-11-15 or 2026-12-05)
    const isLatestCompletedBill = mIdx === completedBillingMonths.length - 1;
    const dueDateObj = isLatestCompletedBill
      ? new Date(Date.UTC(generatedDate.getUTCFullYear(), generatedDate.getUTCMonth(), 30)) // 2026-11-30 (so Pending is not overdue on 2026-11-28)
      : new Date(Date.UTC(generatedDate.getUTCFullYear(), generatedDate.getUTCMonth(), 15));
    const dueDateStr = formatDate(dueDateObj);

    const billId = db.bills.length + 1;
    let totalConsumption = 0;
    let energyCharge = 0;

    for (let day = 1; day <= numDays; day += 1) {
      const dateStr = formatDate(new Date(Date.UTC(year, monthIndex, day)));
      for (const meter of userMeters) {
        const daily = dailyByMeterAndDate.get(`${meter.meterId}|${dateStr}`);
        if (!daily) continue;

        totalConsumption = round2(totalConsumption + daily.consumption);
        energyCharge = round2(energyCharge + daily.cost);

        db.billDays.push({
          id: String(db.billDays.length + 1),
          billDayId: db.billDays.length + 1,
          billId,
          userId: user.userId,
          zoneId: user.zoneId,
          meterId: meter.meterId,
          meterNumber: meter.meterNumber,
          readingDate: dateStr,
          meterReading: daily.meterReading,
          consumption: daily.consumption,
          cost: daily.cost,
        });
      }
    }

    const fixedCharge = round2(FIXED_CHARGE_PER_METER * userMeters.length);
    const taxAmount = round2((energyCharge + fixedCharge) * TAX_RATE);
    const totalAmount = round2(energyCharge + fixedCharge + taxAmount);

    // Logical status & paidOn assignment relative to REFERENCE_DATE_STR (2026-11-28)
    let status;
    let paidOn = null;
    if (isLatestCompletedBill) {
      // Latest bill (due 2026-11-30): ~50% Paid, ~50% Pending (not yet overdue on 2026-11-28)
      status = (user.userId + mIdx) % 2 === 0 ? "Paid" : "Pending";
      if (status === "Paid") {
        const payDay = 5 + (user.userId % 15); // 2026-11-05 .. 2026-11-19
        paidOn = formatDate(new Date(Date.UTC(generatedDate.getUTCFullYear(), generatedDate.getUTCMonth(), payDay)));
      }
    } else if (mIdx === completedBillingMonths.length - 2) {
      // Previous month (due 2026-10-15): ~75% Paid, ~25% Overdue
      status = (user.userId + mIdx) % 4 === 0 ? "Overdue" : "Paid";
      if (status === "Paid") {
        const payDay = 4 + (user.userId % 10);
        paidOn = formatDate(new Date(Date.UTC(generatedDate.getUTCFullYear(), generatedDate.getUTCMonth(), payDay)));
      }
    } else {
      // Older months: mostly Paid (~85%), occasional Overdue (~15%)
      status = (user.userId * 3 + mIdx) % 7 === 0 ? "Overdue" : "Paid";
      if (status === "Paid") {
        const payDay = 3 + (user.userId % 11);
        paidOn = formatDate(new Date(Date.UTC(generatedDate.getUTCFullYear(), generatedDate.getUTCMonth(), payDay)));
      }
    }

    db.bills.push({
      id: String(billId),
      billId,
      userId: user.userId,
      zoneId: user.zoneId,
      meterIds,
      meterCount: userMeters.length,
      billingMonth: billingMonthStr,
      totalConsumption,
      energyCharge,
      fixedCharge,
      taxAmount,
      totalAmount,
      dueDate: dueDateStr,
      status,
      paidOn,
      createdAt,
    });
  }
}

// ---------------------------------------------------------------------------
// 6. Pre-aggregated Chart Series (Day, Week, Month, Year) derived from readings
// ---------------------------------------------------------------------------
function sumDailyRange(meterIds, startDate, endDate) {
  let kwh = 0;
  let cost = 0;
  let cursor = new Date(startDate.getTime());
  while (cursor <= endDate) {
    const dateStr = formatDate(cursor);
    for (const meterId of meterIds) {
      const rec = dailyByMeterAndDate.get(`${meterId}|${dateStr}`);
      if (rec) {
        kwh += rec.consumption;
        cost += rec.cost;
      }
    }
    cursor = addDays(cursor, 1);
  }
  return { kwh: round2(kwh), cost: round2(cost) };
}

function sumHourlyBucket(meterIds, dateStr, hour) {
  let kwh = 0;
  for (const meterId of meterIds) {
    const list = hourlyByMeterAndDate.get(`${meterId}|${dateStr}`);
    const rec = list?.[hour];
    if (rec) {
      kwh += rec.consumption;
    }
  }
  return round2(kwh);
}

const WEEKDAY_NAMES = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
const MONTH_NAMES = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

const scopes = [
  ...db.meters.map((m) => ({
    scope: "meter",
    scopeId: m.meterId,
    meterId: m.meterId,
    userId: m.ownerUserId,
    zoneId: m.zoneId,
    meterIds: [m.meterId],
  })),
  ...customers.map((u) => ({
    scope: "user",
    scopeId: u.userId,
    meterId: null,
    userId: u.userId,
    zoneId: u.zoneId,
    meterIds: db.meters.filter((m) => m.ownerUserId === u.userId).map((m) => m.meterId),
  })),
  ...db.zones.map((z) => ({
    scope: "zone",
    scopeId: z.zoneId,
    meterId: null,
    userId: null,
    zoneId: z.zoneId,
    meterIds: db.meters.filter((m) => m.zoneId === z.zoneId).map((m) => m.meterId),
  })),
  {
    scope: "enterprise",
    scopeId: 0,
    meterId: null,
    userId: null,
    zoneId: null,
    meterIds: db.meters.map((m) => m.meterId),
  },
];

const yesterdayStr = formatDate(addDays(refDate, -1));

for (const s of scopes) {
  // A) Day (24 hourly buckets: today vs yesterday)
  for (let hour = 0; hour < 24; hour += 1) {
    const currentKwh = hour <= REFERENCE_HOUR ? sumHourlyBucket(s.meterIds, REFERENCE_DATE_STR, hour) : 0;
    const previousKwh = sumHourlyBucket(s.meterIds, yesterdayStr, hour);
    db.consumptionSeries.push({
      id: String(db.consumptionSeries.length + 1),
      seriesId: db.consumptionSeries.length + 1,
      scope: s.scope,
      scopeId: s.scopeId,
      meterId: s.meterId,
      userId: s.userId,
      zoneId: s.zoneId,
      timeRange: "Day",
      bucketIndex: hour,
      label: `${String(hour).padStart(2, "0")}:00`,
      periodStart: `${REFERENCE_DATE_STR}T${String(hour).padStart(2, "0")}:00:00`,
      periodEnd: `${REFERENCE_DATE_STR}T${String(hour).padStart(2, "0")}:59:59`,
      currentKwh,
      previousKwh,
      isPartial: hour >= REFERENCE_HOUR,
    });
  }

  // B) Week (7 daily buckets: last 7 days vs prior 7 days)
  for (let i = 0; i < 7; i += 1) {
    const curDay = addDays(refDate, i - 6);
    const prevDay = addDays(refDate, i - 13);
    const curSum = sumDailyRange(s.meterIds, curDay, curDay);
    const prevSum = sumDailyRange(s.meterIds, prevDay, prevDay);
    db.consumptionSeries.push({
      id: String(db.consumptionSeries.length + 1),
      seriesId: db.consumptionSeries.length + 1,
      scope: s.scope,
      scopeId: s.scopeId,
      meterId: s.meterId,
      userId: s.userId,
      zoneId: s.zoneId,
      timeRange: "Week",
      bucketIndex: i,
      label: WEEKDAY_NAMES[curDay.getUTCDay()],
      periodStart: formatDate(curDay),
      periodEnd: formatDate(curDay),
      currentKwh: curSum.kwh,
      previousKwh: prevSum.kwh,
      isPartial: formatDate(curDay) === REFERENCE_DATE_STR,
    });
  }

  // C) Month (Week 1 to Week 5 of current month vs previous month)
  const prevMonthStart = addMonths(currentMonthStart, -1);
  const curMonthDays = daysInMonth(currentMonthStart.getUTCFullYear(), currentMonthStart.getUTCMonth());
  const prevMonthDays = daysInMonth(prevMonthStart.getUTCFullYear(), prevMonthStart.getUTCMonth());

  for (let w = 0; w < 5; w += 1) {
    const startDayNum = w * 7 + 1;
    const endDayNum = Math.min((w + 1) * 7, curMonthDays);
    const curStart = new Date(Date.UTC(currentMonthStart.getUTCFullYear(), currentMonthStart.getUTCMonth(), startDayNum));
    const curEndRaw = new Date(Date.UTC(currentMonthStart.getUTCFullYear(), currentMonthStart.getUTCMonth(), endDayNum));
    const curEnd = curEndRaw > refDate ? refDate : curEndRaw;
    const curSum = curStart <= refDate ? sumDailyRange(s.meterIds, curStart, curEnd) : { kwh: 0, cost: 0 };

    const prevStart = new Date(Date.UTC(prevMonthStart.getUTCFullYear(), prevMonthStart.getUTCMonth(), Math.min(startDayNum, prevMonthDays)));
    const prevEnd = new Date(Date.UTC(prevMonthStart.getUTCFullYear(), prevMonthStart.getUTCMonth(), Math.min((w + 1) * 7, prevMonthDays)));
    const prevSum = startDayNum <= prevMonthDays ? sumDailyRange(s.meterIds, prevStart, prevEnd) : { kwh: 0, cost: 0 };

    db.consumptionSeries.push({
      id: String(db.consumptionSeries.length + 1),
      seriesId: db.consumptionSeries.length + 1,
      scope: s.scope,
      scopeId: s.scopeId,
      meterId: s.meterId,
      userId: s.userId,
      zoneId: s.zoneId,
      timeRange: "Month",
      bucketIndex: w,
      label: `Week ${w + 1}`,
      periodStart: formatDate(curStart),
      periodEnd: formatDate(curEnd),
      currentKwh: curSum.kwh,
      previousKwh: prevSum.kwh,
      isPartial: curEndRaw >= refDate,
    });
  }

  // D) Year (12 months ending in current partial month: Dec 2025 .. Nov 2026)
  for (let m = 0; m < 12; m += 1) {
    const mStart = addMonths(currentMonthStart, m - 11);
    const mDays = daysInMonth(mStart.getUTCFullYear(), mStart.getUTCMonth());
    const mEndRaw = new Date(Date.UTC(mStart.getUTCFullYear(), mStart.getUTCMonth(), mDays));
    const isCurrentPartialMonth = mStart.getTime() === currentMonthStart.getTime();
    const mEnd = isCurrentPartialMonth ? refDate : mEndRaw;
    const curSum = sumDailyRange(s.meterIds, mStart, mEnd);

    // Previous month comparison for trend context
    const prevMStart = addMonths(mStart, -1);
    const prevMDays = daysInMonth(prevMStart.getUTCFullYear(), prevMStart.getUTCMonth());
    const prevMEnd = new Date(Date.UTC(prevMStart.getUTCFullYear(), prevMStart.getUTCMonth(), prevMDays));
    const prevSum = prevMStart >= historyStartDate ? sumDailyRange(s.meterIds, prevMStart, prevMEnd) : { kwh: 0, cost: 0 };

    db.consumptionSeries.push({
      id: String(db.consumptionSeries.length + 1),
      seriesId: db.consumptionSeries.length + 1,
      scope: s.scope,
      scopeId: s.scopeId,
      meterId: s.meterId,
      userId: s.userId,
      zoneId: s.zoneId,
      timeRange: "Year",
      bucketIndex: m,
      label: `${MONTH_NAMES[mStart.getUTCMonth()]} ${mStart.getUTCFullYear()}`,
      periodStart: formatDate(mStart),
      periodEnd: formatDate(mEnd),
      currentKwh: curSum.kwh,
      previousKwh: prevSum.kwh,
      isPartial: isCurrentPartialMonth,
    });
  }
}

// ---------------------------------------------------------------------------
// 7. Alerts (36 alerts across ALL 4 zones, varied severity & status)
// ---------------------------------------------------------------------------
const alertTemplates = [
  { title: "High consumption detected", severity: "Critical", status: "Open" },
  { title: "Meter tamper warning", severity: "Critical", status: "Open" },
  { title: "Voltage fluctuation threshold exceeded", severity: "Critical", status: "Acknowledged" },
  { title: "Unusual meter reading spike", severity: "Warning", status: "Open" },
  { title: "Meter communication delay", severity: "Warning", status: "Acknowledged" },
  { title: "Low consumption anomaly", severity: "Warning", status: "Resolved" },
  { title: "Scheduled firmware sync completed", severity: "Info", status: "Resolved" },
  { title: "Meter reconnected to AMI gateway", severity: "Info", status: "Resolved" },
  { title: "Tariff cycle rollover notice", severity: "Info", status: "Acknowledged" },
];

for (const zone of db.zones) {
  const zoneMeters = db.meters.filter((m) => m.zoneId === zone.zoneId);
  for (let idx = 0; idx < alertTemplates.length; idx += 1) {
    const meter = zoneMeters[idx % zoneMeters.length];
    const tpl = alertTemplates[idx];
    const alertId = db.alerts.length + 1;
    const hoursAgo = (zone.zoneId - 1) * 3 + idx * 7 + 1;
    const alertDate = new Date(
      Date.UTC(refDate.getUTCFullYear(), refDate.getUTCMonth(), refDate.getUTCDate(), REFERENCE_HOUR - hoursAgo),
    );
    db.alerts.push({
      id: String(alertId),
      alertId,
      zoneId: zone.zoneId,
      meterId: meter.meterId,
      meterNumber: meter.meterNumber,
      userId: meter.ownerUserId,
      title: `${tpl.title} - ${zone.zoneName}`,
      description: `${tpl.title} on meter ${meter.meterNumber} in ${zone.zoneName} zone.`,
      severity: tpl.severity,
      status: tpl.status,
      createdAt: alertDate.toISOString().slice(0, 19),
    });
  }
}

// ---------------------------------------------------------------------------
// 8. Notifications (all 5 required scenarios, read & unread, across consumers)
// ---------------------------------------------------------------------------
const notificationScenarios = [
  {
    type: "Billing",
    title: "Monthly bill generated",
    message: "Your electricity bill for October 2026 has been generated on 01 Nov 2026.",
  },
  {
    type: "Payment",
    title: "Payment due soon",
    message: "Reminder: Your electricity bill is due on 30 Nov 2026. Pay early to avoid late fees.",
  },
  {
    type: "Payment",
    title: "Payment received",
    message: "Thank you! We received your recent electricity bill payment.",
  },
  {
    type: "HighConsumption",
    title: "High consumption alert",
    message: "Your smart meter recorded above-average daily consumption this week.",
  },
  {
    type: "Maintenance",
    title: "Scheduled zone maintenance",
    message: "Planned feeder maintenance in your zone may cause brief telemetry sync delays.",
  },
];

// Give the first 2 consumers per zone all 5 notification scenarios, and remaining consumers 2 each
for (const zone of db.zones) {
  const zoneConsumers = customers.filter((c) => c.zoneId === zone.zoneId);
  zoneConsumers.forEach((user, idxInZone) => {
    const userMeters = db.meters.filter((m) => m.ownerUserId === user.userId);
    const primaryMeter = userMeters[0];
    const count = idxInZone < 2 ? 5 : 2;
    for (let sIdx = 0; sIdx < count; sIdx += 1) {
      const scenario = notificationScenarios[(idxInZone + sIdx) % notificationScenarios.length];
      const notificationId = db.notifications.length + 1;
      const daysAgo = sIdx * 3 + (idxInZone % 4);
      const createdDate = new Date(
        Date.UTC(refDate.getUTCFullYear(), refDate.getUTCMonth(), refDate.getUTCDate() - daysAgo, 10 - (sIdx % 5)),
      );
      db.notifications.push({
        id: String(notificationId),
        notificationId,
        userId: user.userId,
        zoneId: user.zoneId,
        meterId: primaryMeter?.meterId ?? null,
        title: scenario.title,
        message: `${scenario.message} (Meter ${primaryMeter?.meterNumber ?? "N/A"})`,
        type: scenario.type,
        isRead: sIdx >= 2, // first 2 are unread, rest are read
        createdAt: createdDate.toISOString().slice(0, 19),
      });
    }
  });
}

// ---------------------------------------------------------------------------
// 9. Audit Logs (60 entries: varied actions, resources, users, timestamps, statuses)
// ---------------------------------------------------------------------------
const auditTemplates = [
  { action: "Logged in", resource: "Authentication", status: "Success" },
  { action: "Login failed", resource: "Authentication", status: "Failed" },
  { action: "Updated settings", resource: "Zone Settings", status: "Success" },
  { action: "Updated configuration", resource: "Enterprise Settings", status: "Success" },
  { action: "Deactivated meter", resource: "Meter", status: "Success" },
  { action: "Activated meter", resource: "Meter", status: "Success" },
  { action: "Exported report", resource: "Report", status: "Success" },
  { action: "Acknowledged alert", resource: "Alert", status: "Success" },
  { action: "Updated profile", resource: "User Profile", status: "Success" },
  { action: "Attempted unauthorized export", resource: "Report", status: "Denied" },
  { action: "Bill generation check", resource: "Bill", status: "Warning" },
  { action: "Viewed zone summary", resource: "Zone", status: "Success" },
];

const auditActors = [
  enterpriseAdmin,
  ...db.users.filter((u) => u.role === "ZoneAdmin"),
  ...customers.slice(0, 8),
];

for (let i = 0; i < 60; i += 1) {
  const logId = i + 1;
  const actor = auditActors[i % auditActors.length];
  const tpl = auditTemplates[i % auditTemplates.length];
  const hoursAgo = i * 4 + 1;
  const ts = new Date(
    Date.UTC(refDate.getUTCFullYear(), refDate.getUTCMonth(), refDate.getUTCDate(), REFERENCE_HOUR - hoursAgo),
  );
  db.auditLogs.push({
    id: String(logId),
    logId,
    userId: actor.userId,
    userName: actor.fullName,
    userRole: actor.role,
    zoneId: actor.zoneId,
    action: tpl.action,
    resource: tpl.resource,
    status: tpl.status,
    timestamp: ts.toISOString().slice(0, 19),
  });
}

// ---------------------------------------------------------------------------
// 10. Settings (ZoneSettings & EnterpriseSettings)
// ---------------------------------------------------------------------------
db.zones.forEach((zone, idx) => {
  db.zoneSettings.push({
    id: String(zone.zoneId),
    settingId: zone.zoneId,
    zoneId: zone.zoneId,
    highConsumptionThreshold: 25 + idx * 5,
    lowConsumptionThreshold: 2 + (idx % 2),
    abnormalReadingFrequency: 3,
    inactiveMeterDuration: 30,
    emailNotifications: true,
    smsNotifications: idx % 2 === 0,
    updatedAt: REFERENCE_TIMESTAMP,
  });
});

db.enterpriseSettings.push({
  id: "1",
  settingId: 1,
  dataRetentionPeriod: 365,
  autoLogoutTimer: 15,
  auditLogRetention: 180,
  timeZone: "Asia/Kolkata",
  defaultLanguage: "English",
  currency: "INR",
  emailNotifications: true,
  smsNotifications: false,
  updatedAt: REFERENCE_TIMESTAMP,
});

await writeFile(new URL("../db.json", import.meta.url), `${JSON.stringify(db, null, 2)}\n`);
console.log(
  `Wrote mock data (seed=${SEED}, ref=${REFERENCE_DATE_STR}): ${Object.entries(db)
    .map(([key, rows]) => `${key}=${rows.length}`)
    .join(", ")}`,
);
