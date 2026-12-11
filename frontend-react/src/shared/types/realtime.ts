export const RealtimeEventTypes = {
  ReadingIngested: "ReadingIngested",
  AlertCreated: "AlertCreated",
  AlertLifecycleChanged: "AlertLifecycleChanged",
  CommandStatusChanged: "CommandStatusChanged",
  BillGenerated: "BillGenerated",
  BillOverdue: "BillOverdue",
  PaymentCompleted: "PaymentCompleted",
  PaymentFailed: "PaymentFailed",
  NotificationCreated: "NotificationCreated",
  NotificationUpdated: "NotificationUpdated",
  PermissionsChanged: "PermissionsChanged",
} as const;

export type RealtimeEventType =
  (typeof RealtimeEventTypes)[keyof typeof RealtimeEventTypes];

export type RealtimeConnectionState =
  | "disconnected"
  | "connecting"
  | "connected"
  | "reconnecting";

export interface SignalRInvalidationMessage {
  eventType: string;
  scopeType: string;
  scopeId: number | null;
  entityId: number | null;
  occurredAtUtc: string;
}
