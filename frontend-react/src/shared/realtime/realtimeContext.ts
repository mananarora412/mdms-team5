import { createContext } from "react";
import type {
  RealtimeConnectionState,
  SignalRInvalidationMessage,
} from "../types/realtime";

export type RealtimeInvalidationListener = (
  message: SignalRInvalidationMessage,
) => void;

export type RealtimeReconnectListener = () => void;

export interface RealtimeContextValue {
  connectionState: RealtimeConnectionState;
  defaultPollIntervalMs: number;
  subscribe: (
    eventTypes: readonly string[],
    listener: RealtimeInvalidationListener,
  ) => () => void;
  subscribeReconnect: (listener: RealtimeReconnectListener) => () => void;
}

export const RealtimeContext = createContext<RealtimeContextValue | null>(null);
