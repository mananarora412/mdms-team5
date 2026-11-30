import API from "../../../services/http";
import type { UserRole } from "../../../shared/layout/navConfig";
import type {
  Bill,
  BillDay,
  ConsumptionPoint,
  ConsumptionRange,
  Customer,
  HourlyReading,
  Meter,
  MeterDailyReading,
  Notification,
  NotificationFilter,
  Zone,
} from "../types/endUser";

// Phase 1 uses a fixed demo user per role because authentication is intentionally mocked.
export const DEMO_USER_ID = 2;

const ROLE_DEMO_USER_ID: Record<UserRole, number> = {
  "end-user": DEMO_USER_ID,
  "zone-admin": 1,
  enterprise: 53,
};

interface PaginatedResult<T> {
  items: number;
  data: T[];
}

function asPage<T>(response: T[] | PaginatedResult<T>) {
  return Array.isArray(response)
    ? { rows: response, total: response.length }
    : { rows: response.data, total: response.items };
}

export async function getCustomer() {
  const { data } = await API.get<Customer[]>("/users", { params: { userId: DEMO_USER_ID } });
  return data[0];
}

export async function getUserProfile(role: UserRole) {
  const userId = ROLE_DEMO_USER_ID[role];
  const { data } = await API.get<Customer[]>("/users", { params: { userId } });
  return data[0];
}

export async function getZone(zoneId: number) {
  const { data } = await API.get<Zone[]>("/zones", { params: { zoneId } });
  return data[0];
}

export async function getMeters() {
  const { data } = await API.get<Meter[]>("/meters", {
    params: { ownerUserId: DEMO_USER_ID, _sort: "meterNumber" },
  });
  return data;
}

export async function getBills({
  page = 1,
  perPage = 8,
  status,
}: { page?: number; perPage?: number; status?: string } = {}) {
  const filters = {
    userId: DEMO_USER_ID,
    ...(status && status !== "All" ? { status } : {}),
    _sort: "-billingMonth",
  };
  const { data: response } = await API.get<Bill[] | PaginatedResult<Bill>>("/bills", {
    params: {
      ...filters,
      _page: page,
      _per_page: perPage,
    },
  });
  const result = asPage(response);
  return { bills: result.rows, total: result.total };
}

export async function getBill(billId: string) {
  const { data } = await API.get<Bill[]>("/bills", {
    params: { billId: Number(billId), userId: DEMO_USER_ID },
  });
  return data[0];
}

export async function getBillDays(billId: number) {
  const { data } = await API.get<BillDay[]>("/billDays", {
    params: { billId, userId: DEMO_USER_ID, _sort: "readingDate" },
  });
  return data;
}

export async function getConsumption(range: ConsumptionRange) {
  const { data } = await API.get<ConsumptionPoint[]>("/consumptionSeries", {
    params: { scope: "user", scopeId: DEMO_USER_ID, timeRange: range, _sort: "bucketIndex" },
  });
  return data;
}

export async function getDailyReadings({
  fromDate,
  toDate,
}: { fromDate?: string; toDate?: string } = {}) {
  const { data: response } = await API.get<MeterDailyReading[] | PaginatedResult<MeterDailyReading>>("/meterDailyReadings", {
    params: {
      userId: DEMO_USER_ID,
      ...(fromDate ? { "readingDate:gte": fromDate } : {}),
      ...(toDate ? { "readingDate:lte": toDate } : {}),
      _sort: "-readingDate",
      _page: 1,
      _per_page: 20,
    },
  });
  return asPage(response).rows;
}

export async function getHourlyReadings({
  fromDate,
  toDate,
}: { fromDate?: string; toDate?: string } = {}) {
  const { data: response } = await API.get<HourlyReading[] | PaginatedResult<HourlyReading>>("/meterReadings", {
    params: {
      userId: DEMO_USER_ID,
      ...(fromDate ? { "readingTime:gte": `${fromDate}T00:00:00` } : {}),
      ...(toDate ? { "readingTime:lte": `${toDate}T23:59:59` } : {}),
      _sort: "-readingTime",
      _page: 1,
      _per_page: 24,
    },
  });
  return asPage(response).rows;
}

export async function getNotifications(filter: NotificationFilter) {
  const { data: response } = await API.get<Notification[] | PaginatedResult<Notification>>("/notifications", {
    params: {
      userId: DEMO_USER_ID,
      ...(filter === "Unread" ? { isRead: false } : {}),
      _sort: "-createdAt",
      _page: 1,
      _per_page: 50,
    },
  });
  return asPage(response).rows;
}
