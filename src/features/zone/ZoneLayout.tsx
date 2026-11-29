import { RoleLayout } from "../../app/RoleLayout";
import { ZoneProvider } from "./context/ZoneProvider";

export function ZoneLayout() {
  return (
    <ZoneProvider>
      <RoleLayout role="zone-admin" />
    </ZoneProvider>
  );
}
