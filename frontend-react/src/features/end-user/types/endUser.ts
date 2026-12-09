import type { EntityId, LongEntityId } from "../../../shared/types/api";

export interface Customer {
  userId: EntityId;
  zoneId: EntityId | null;
  fullName: string;
  email: string;
  phone: string;
  role: string;
  status: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
}

export interface EndUserDashboardMeter {
  meterId: EntityId;
  meterNumber: string;
  status: string;
  tariffCategory: string | null;
  lastReading: number | null;
  lastSyncedAt: string | null;
  lastReadingSource: string | null;
}

export interface EndUserDashboard {
  userId: EntityId;
  customerName: string;
  zoneId: EntityId | null;
  zoneName: string | null;
  meterCount: number;
  activeMeterCount: number;
  sourceMeterId: EntityId | null;
  sourceMeterNumber: string | null;
  lastSyncedAt: string | null;
  lastReadingSource: string | null;
  latestReadingDate: string | null;
  currentConsumptionKwh: number;
  latestDayConsumptionKwh: number;
  hasConsumptionData: boolean;
  currentBillId: EntityId | null;
  currentBillingMonth: string | null;
  currentBillAmount: number | null;
  currentBillDueDate: string | null;
  currentBillStatus: string | null;
  outstandingBalance: number;
  unpaidBillCount: number;
  lastPaymentAmount: number | null;
  lastPaidOn: string | null;
  unit: string;
  currency: string;
  meters: EndUserDashboardMeter[];
}

export interface Meter {
  meterId: EntityId;
  meterNumber: string;
  ownerUserId: EntityId;
  ownerName: string;
  zoneId: EntityId;
  zoneName: string;
  address: string | null;
  status: string;
  installedDate: string | null;
  tariffCategory: string | null;
  lastReading: number | null;
  lastSyncedAt: string | null;
  lastReadingSource: string | null;
}

export type BillStatus = "Pending" | "Paid" | "Overdue";

export interface Bill {
  billId: EntityId;
  userId: EntityId;
  customerName: string;
  zoneId: EntityId | null;
  zoneName: string | null;
  billingMonth: string;
  totalAmount: number;
  currency?: string | null;
  dueDate: string;
  status: BillStatus | string;
  paidOn: string | null;
  createdAt: string | null;
  totalConsumptionKwh: number;
  billDayCount: number;
  meterId?: EntityId | null;
  meterNumber?: string | null;
  tariffMode?: string | null;
  energyCharge?: number | null;
  fixedCharge?: number | null;
  taxAmount?: number | null;
  lateFee?: number | null;
}

export interface BillDay {
  billDayId: LongEntityId;
  billId: EntityId;
  readingDate: string;
  meterReading: number;
  consumption: number;
  cost: number;
}

export interface BillDetail {
  billId: EntityId;
  userId: EntityId;
  customerName: string;
  customerEmail: string;
  customerPhone: string | null;
  zoneId: EntityId | null;
  zoneName: string | null;
  billingMonth: string;
  totalAmount: number;
  dueDate: string;
  status: BillStatus | string;
  paidOn: string | null;
  createdAt: string | null;
  totalConsumptionKwh: number;
  currency: string;
  meterNumbers: string[];
  billDays: BillDay[];
  meterId?: EntityId | null;
  meterNumber?: string | null;
  billingPeriodStart?: string | null;
  billingPeriodEnd?: string | null;
  tariffMode?: string | null;
  tariffSnapshotJson?: string | null;
  energyCharge?: number | null;
  fixedCharge?: number | null;
  taxAmount?: number | null;
  lateFee?: number | null;
  generatedAtUtc?: string | null;
  lateFeeAppliedAtUtc?: string | null;
}

export interface ConsumptionPoint {
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  hasData: boolean;
}

export interface ConsumptionAnalytics {
  scope: string;
  scopeId: EntityId | null;
  meterId: EntityId | null;
  timeRange: string;
  granularity: string;
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  unit: string;
  totalCurrentKwh: number;
  totalPreviousKwh: number;
  averagePerBucketKwh: number;
  changePercent: number | null;
  peakLabel: string | null;
  peakKwh: number | null;
  hasData: boolean;
  points: ConsumptionPoint[];
}

export interface MeterReading {
  readingId: LongEntityId;
  meterId: EntityId;
  meterNumber: string;
  ownerUserId: EntityId;
  ownerName: string;
  zoneId: EntityId;
  zoneName: string;
  readingTime: string;
  readingValue: number;
  consumption: number | null;
  source: string | null;
  notes: string | null;
}

export interface Notification {
  notificationId: EntityId;
  userId: EntityId;
  userName?: string;
  title: string;
  message: string | null;
  type: string | null;
  isRead: boolean;
  createdAt: string | null;
}

export interface NotificationDelivery {
  deliveryId: LongEntityId;
  notificationId: number | null;
  eventId: string;
  recipientUserId: EntityId;
  notificationType: string;
  channel: string;
  status: string;
  providerMessageId: string | null;
  attemptCount: number;
  providerAcceptedAtUtc: string | null;
  confirmedDeliveredAtUtc: string | null;
  errorMessage: string | null;
  createdAtUtc: string;
}

export interface UnreadCountResponse {
  unreadCount: number;
}

export interface NotificationActionResponse {
  notification: Notification;
  unreadCount: number;
}

export interface MarkAllNotificationsReadResponse {
  markedCount: number;
  unreadCount: number;
}

export interface DownloadedFile {
  blob: Blob;
  fileName: string;
  contentType: string;
}

export type ConsumptionRange = "Day" | "Week" | "Month" | "Year";
export type NotificationFilter = "All" | "Unread";

export type PaymentProvider = "Razorpay" | "Mock";
export type PaymentMethod = "UPI" | "Card" | "NetBanking" | "Simulated";
export type MockSimulateOutcome = "Success" | "Failure" | "Cancelled";

export interface CreatePaymentOrderRequest {
  provider: PaymentProvider;
  paymentMethod: PaymentMethod;
  idempotencyKey: string;
}

export interface PaymentOrderResponse {
  paymentTransactionId: LongEntityId;
  billId: EntityId;
  provider: PaymentProvider | string;
  status: string;
  gatewayOrderId: string;
  reservedAmount: number;
  amountMinorUnits: number;
  currency: string;
  expiresAtUtc: string | null;
  razorpayKeyId: string | null;
}

export interface ExecuteMockPaymentRequest {
  paymentTransactionId: LongEntityId;
  paymentMethod: PaymentMethod;
  simulateOutcome: MockSimulateOutcome;
}

export interface VerifyRazorpayPaymentRequest {
  paymentTransactionId: LongEntityId;
  razorpayOrderId: string;
  razorpayPaymentId: string;
  razorpaySignature: string;
}

export interface PaymentResult {
  paymentTransactionId: LongEntityId;
  billId: EntityId;
  provider: PaymentProvider | string;
  paymentMethod: string | null;
  amount: number;
  currency: string;
  status: string;
  gatewayOrderId: string | null;
  gatewayPaymentId: string | null;
  receiptNumber: string | null;
  failureCode: string | null;
  failureReason: string | null;
  createdAtUtc: string;
  verifiedAtUtc: string | null;
  completedAtUtc: string | null;
}

export interface PaymentTransaction {
  paymentTransactionId: LongEntityId;
  billId: EntityId;
  meterId: EntityId;
  meterNumber: string;
  billingMonth: string;
  userId: EntityId;
  customerName: string;
  provider: PaymentProvider | string;
  paymentMethod: string | null;
  amount: number;
  currency: string;
  status: string;
  gatewayOrderId: string | null;
  gatewayPaymentId: string | null;
  receiptNumber: string | null;
  failureReason: string | null;
  createdAtUtc: string;
  completedAtUtc: string | null;
}

export interface PaymentReceiptMetadata {
  paymentTransactionId: LongEntityId;
  receiptNumber: string;
  billId: EntityId;
  meterNumber: string;
  customerName: string;
  billingMonth: string;
  amount: number;
  currency: string;
  provider: string;
  paymentMethod: string | null;
  gatewayPaymentId: string | null;
  completedAtUtc: string;
}
