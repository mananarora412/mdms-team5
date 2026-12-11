import { useId, type ButtonHTMLAttributes, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./ui/button";
import { useAuth } from "../../features/auth/context/useAuth";

export type MdmsPermissionKey =
  | "billing.generate" | "billing.tariff.manage" | "commands.bulk.submit"
  | "alerts.acknowledge" | "alerts.resolve" | "policies.manage"
  | "permissions.manage" | "retention.execute" | "reports.export"
  | "payments.pay" | "payments.history.view" | "payments.receipt.download";

type Props = ButtonHTMLAttributes<HTMLButtonElement> & {
  permission: MdmsPermissionKey;
  children: ReactNode;
  variant?: "default" | "destructive" | "outline" | "secondary" | "ghost" | "link";
  size?: "default" | "sm" | "lg" | "icon" | "icon-sm";
};

/** A permission-gated button. Unknown/loading grants fail closed; native disabled prevents all activation paths. */
export function PermissionButton({ permission, disabled, children, ...props }: Props) {
  const { user } = useAuth();
  const { t } = useTranslation();
  const descriptionId = useId();
  const allowed = user?.effectivePermissions?.[permission] === true;
  const denied = !allowed;
  const tooltip = t("common.permissionDenied");
  const describedBy = denied ? descriptionId : props["aria-describedby"];
  return (
    <span className="group/permission relative inline-flex" title={denied ? tooltip : undefined} tabIndex={denied ? 0 : undefined} aria-describedby={denied ? descriptionId : undefined}>
      <Button {...props} disabled={Boolean(disabled) || denied} aria-describedby={describedBy}>
        {children}
      </Button>
      {denied && <span id={descriptionId} role="tooltip" className="pointer-events-none absolute left-1/2 top-full z-50 mt-2 w-max max-w-64 -translate-x-1/2 rounded-md bg-foreground px-2.5 py-1.5 text-xs font-normal text-background opacity-0 shadow-lg transition-opacity group-hover/permission:opacity-100 group-focus-visible/permission:opacity-100">{tooltip}</span>}
    </span>
  );
}
