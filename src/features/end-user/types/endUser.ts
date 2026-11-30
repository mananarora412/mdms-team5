export interface Customer {
  id: string;
  userId: number;
  zoneId: number;
  fullName: string;
  email: string;
  phone: string;
  role: string;
  status: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
}

export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
}

export interface Meter {
  id: string;
  meterId: number;
  ownerUserId: number;
  zoneId: number;
  meterNumber: string;
  address: string;
  status: string;
  lastReading: number;
  lastSynced: string;
  dataSource: string;
}

export type BillStatus = "Pending" | "Paid" | "Overdue";

export interface Bill {
  id: string;
  billId: number;
  userId: number;
  zoneId: number;
  meterIds: number[];
  billingMonth: string;
  totalConsumption: number;
  totalAmount: number;
  dueDate: string;
  status: BillStatus;
  paidOn: string | null;
}

export interface BillDay {
  id: string;
  billId: number;
  meterId: number;
  meterNumber: string;
  readingDate: string;
  meterReading: number;
  consumption: number;
  cost: number;
}

export interface ConsumptionPoint {
  id: string;
  bucketIndex: number;
  label: string;
  currentKwh: number;
  previousKwh: number;
  periodStart: string;
  periodEnd?: string;
}

export interface MeterDailyReading {
  id: string;
  readingDate: string;
  meterReading: number;
  consumption: number;
  readingDifference: number;
  notes: string;
}

export interface HourlyReading {
  id: string;
  readingTime: string;
  hour: number;
  readingValue: number;
  consumption: number;
  readingDifference: number;
  notes: string;
}

export interface Notification {
  id: string;
  title: string;
  message: string;
  type: string;
  isRead: boolean;
  createdAt: string;
}

export type ConsumptionRange = "Day" | "Week" | "Month" | "Year";
export type NotificationFilter = "All" | "Unread";
